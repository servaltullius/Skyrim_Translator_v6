using System;
using System.Text;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    private const double TranslationTemperature = 0.1;

    public string EffectiveGeminiTranslationConfigSummary => BuildGeminiTranslationConfigSummary();

    public string EffectiveGeminiTranslationConfigToolTip => BuildGeminiTranslationConfigToolTip();

    public string SelectedModelCostSummary => BuildSelectedModelCostSummary();

    public bool SelectedModelSupportsMultipleCandidates
        => GeminiTranslationPolicy.SupportsMultipleCandidates(SelectedModel ?? "");

    public bool IsRiskyCandidateCountEnabled
        => SelectedModelSupportsMultipleCandidates && EnableRiskyCandidateRerank;

    public int EffectiveRiskyCandidateCount
        => IsRiskyCandidateCountEnabled ? Math.Clamp(RiskyCandidateCount, 2, 8) : 1;

    public string EffectiveRiskyCandidateSummary
        => SelectedModelSupportsMultipleCandidates
            ? $"기본 모델 적용: {EffectiveRiskyCandidateCount}개 (위험 문장)"
            : $"기본 모델 적용: 1개 · 다중후보 미지원/미확인 (저장값 {RiskyCandidateCount}개)";

    private string BuildGeminiTranslationConfigSummary()
    {
        var model = (SelectedModel ?? "").Trim();
        var maxOut = ComputeMaxOutputTokens(model);

        var temp = GeminiTranslationPolicy.GetTemperatureForTranslation(model, TranslationTemperature);
        var tempText = temp is null ? "모델의 기본값" : temp.Value.ToString("0.###");

        var thinking = GeminiTranslationPolicy.GetThinkingConfigForTranslation(model);
        var thinkingText = DescribeThinkingConfig(thinking);

        var maxOutText = EnableAdaptiveOutputBudget ? $"요청마다 조절(최대 {maxOut:N0}토큰)"
            : MaxOutputTokensOverride > 0 ? $"{maxOut:N0}토큰" : $"자동({maxOut:N0}토큰)";

        return $"지금 모델 {model}: 추론 {thinkingText}, 온도 {tempText}, 출력 상한 {maxOutText}";
    }

    private string BuildGeminiTranslationConfigToolTip()
    {
        var model = (SelectedModel ?? "").Trim();
        var temperature = GeminiTranslationPolicy.GetTemperatureForTranslation(model, TranslationTemperature);
        var sb = new StringBuilder();
        sb.AppendLine("번역을 요청할 때 보내는 설정입니다.");
        sb.AppendLine($"모델: {(model.Length == 0 ? "고르지 않음" : model)}");
        sb.AppendLine($"온도: {(temperature is null ? "모델의 기본값(보내지 않음)" : temperature.Value.ToString("0.###"))}");
        sb.AppendLine($"추론: {DescribeThinkingConfig(GeminiTranslationPolicy.GetThinkingConfigForTranslation(model))}");
        sb.Append($"출력 상한: {ComputeMaxOutputTokens(model):N0}토큰({(MaxOutputTokensOverride > 0 ? "직접 정함" : "자동")})");
        sb.AppendLine(GetModelOutputTokenLimit(model) is { } limit ? $", 모델의 한도 {limit:N0}토큰" : "");
        if (EnableAdaptiveOutputBudget)
            sb.AppendLine("실험 옵션이 켜져 있어, 요청마다 원문 길이와 보호할 태그 수에 맞춰 이보다 작게 보냅니다.");
        sb.AppendLine();
        sb.AppendLine("모델마다 다른 점");
        sb.AppendLine("- Gemini 3: 온도 같은 표본 추출 값을 보내지 않습니다. 새 모델은 이 값을 더는 권하지 않습니다.");
        sb.AppendLine("- 'latest' 별칭과 모르는 모델: 표본 추출 값도, 후보 여러 개도 요청하지 않습니다.");
        sb.AppendLine("- 추론은 Gemini 3.8 Flash가 '낮게', Gemini 3.1 Flash-Lite가 '최소로'입니다. 다른 Gemini 3 Flash는 모델의 기본값, 다른 Flash-Lite는 '높게'입니다.");
        sb.AppendLine("- Gemini 2.5 Flash-Lite: 온도와 추론을 모델의 기본값에 맡깁니다.");
        sb.Append("- Gemini 3.8 Flash의 추론은 낮게·중간·높게만 됩니다. 최소로 하거나 끌 수 없습니다.");
        return sb.ToString();
    }

    private string BuildSelectedModelCostSummary()
    {
        var model = (SelectedModel ?? "").Trim();
        if (string.IsNullOrWhiteSpace(model))
        {
            return "";
        }

        if (!GeminiPricingTable.TryGetPricing(model, out var pricing))
        {
            return "이 모델의 요금은 알 수 없습니다.";
        }

        return $"표준 요금(100만 토큰마다): 입력 ${pricing.InputUsdPer1M}, 출력 ${pricing.OutputUsdPer1M}, 캐시 ${pricing.CacheUsdPer1M}({DateTime.UtcNow:yyyy-MM-dd} 기준)";
    }

    private static string DescribeThinkingConfig(GeminiThinkingConfig? thinking)
        => thinking switch
        {
            null => "모델의 기본값",
            { ThinkingBudget: 0 } => "끔",
            { ThinkingLevel: { } level } when !string.IsNullOrWhiteSpace(level) => level.Trim().ToLowerInvariant() switch
            {
                "minimal" => "최소로",
                "low" => "낮게",
                "medium" => "중간",
                "high" => "높게",
                var other => other,
            },
            { ThinkingBudget: { } budget } => $"{budget:N0}토큰까지",
            _ => "따로 정함",
        };

    private int ComputeMaxOutputTokens(string modelName)
    {
        var selectedModel = (modelName ?? "").Trim();

        var maxOut = GetDefaultMaxOutputTokensForModel(selectedModel);
        if (_modelInfoByName.TryGetValue(selectedModel, out var modelInfo) && modelInfo.OutputTokenLimit is > 0)
        {
            maxOut = Math.Clamp(modelInfo.OutputTokenLimit.Value, 256, 65536);
        }

        if (MaxOutputTokensOverride > 0)
        {
            maxOut = Math.Clamp(MaxOutputTokensOverride, 256, 65536);
            if (_modelInfoByName.TryGetValue(selectedModel, out var limitedModel) && limitedModel.OutputTokenLimit is > 0)
            {
                maxOut = Math.Min(maxOut, limitedModel.OutputTokenLimit.Value);
            }
        }

        return maxOut;
    }

    private int? GetModelOutputTokenLimit(string modelName)
    {
        var selectedModel = (modelName ?? "").Trim();
        if (_modelInfoByName.TryGetValue(selectedModel, out var modelInfo) && modelInfo.OutputTokenLimit is > 0)
        {
            return modelInfo.OutputTokenLimit.Value;
        }

        return null;
    }

    private static int GetDefaultMaxOutputTokensForModel(string modelName)
    {
        if (string.IsNullOrWhiteSpace(modelName))
        {
            return 8192;
        }

        // Default to a larger cap for modern Gemini models to avoid MAX_TOKENS truncation on long book texts.
        // Actual output is still bounded by content + prompt rules; this is just a ceiling.
        if (modelName.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
        {
            return 65536;
        }

        return 8192;
    }

    partial void OnSelectedModelChanged(string value)
    {
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigSummary));
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigToolTip));
        OnPropertyChanged(nameof(SelectedModelCostSummary));
        OnPropertyChanged(nameof(SelectedModelSupportsMultipleCandidates));
        OnPropertyChanged(nameof(IsRiskyCandidateCountEnabled));
        OnPropertyChanged(nameof(EffectiveRiskyCandidateCount));
        OnPropertyChanged(nameof(EffectiveRiskyCandidateSummary));
    }

    /// <summary>The advanced-settings header: 0 means the model's own limit, which "출력 상한 0" did not say.</summary>
    partial void OnMaxOutputTokensOverrideChanged(int value)
    {
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigSummary));
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigToolTip));
    }

    partial void OnEnableAdaptiveOutputBudgetChanged(bool value)
    {
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigSummary));
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigToolTip));
    }
}
