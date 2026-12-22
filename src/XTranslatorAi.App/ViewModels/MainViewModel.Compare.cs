using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Diagnostics;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Text;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    public string CompareSelectedEntrySummary => BuildCompareSelectedEntrySummary();

    [ObservableProperty] private bool _compareIncludeProjectGlossary = true;
    [ObservableProperty] private bool _compareIncludeGlobalGlossary = true;
    [ObservableProperty] private bool _compareIncludeFranchiseTranslationMemory = true;

    [ObservableProperty] private string _compare1Model = GeminiModelCatalog.DefaultModel;
    [ObservableProperty] private bool _compare1ThinkingOff;
    [ObservableProperty] private string _compare1Status = "";
    [ObservableProperty] private string _compare1Output = "";
    [ObservableProperty] private bool _compare1IsRunning;

    [ObservableProperty] private string _compare2Model = GeminiModelCatalog.LowCostModel;
    [ObservableProperty] private bool _compare2ThinkingOff = true;
    [ObservableProperty] private string _compare2Status = "";
    [ObservableProperty] private string _compare2Output = "";
    [ObservableProperty] private bool _compare2IsRunning;

    [ObservableProperty] private string _compare3Model = "gemini-3.5-flash-lite";
    [ObservableProperty] private bool _compare3ThinkingOff;
    [ObservableProperty] private string _compare3Status = "";
    [ObservableProperty] private string _compare3Output = "";
    [ObservableProperty] private bool _compare3IsRunning;

    public IReadOnlyList<string> CompareGeminiModelCandidates => GeminiModelCatalog.PreferredModels;

    public System.Collections.IEnumerable Compare1AvailableModels => GetCompareGeminiModels();
    public System.Collections.IEnumerable Compare2AvailableModels => GetCompareGeminiModels();
    public System.Collections.IEnumerable Compare3AvailableModels => GetCompareGeminiModels();

    private System.Collections.IEnumerable GetCompareGeminiModels()
    {
        if (_modelInfoByName.Count > 0)
        {
            return _modelInfoByName.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();
        }

        return CompareGeminiModelCandidates;
    }

    // The row the compare outputs were made for. A refresh that clears the selection for a moment keeps them.
    private long? _compareEntryId;

    partial void OnSelectedEntryChanged(StringEntryViewModel? value)
    {
        OnPropertyChanged(nameof(CompareSelectedEntrySummary));
        if (value == null)
        {
            return;
        }

        // The slots kept one row's translations under the next row's summary.
        if (_compareEntryId is { } earlier && earlier != value.Id)
        {
            ClearIdleCompareSlots();
        }

        _compareEntryId = value.Id;
    }

    private void ClearIdleCompareSlots()
    {
        for (var slot = 1; slot <= 3; slot++)
        {
            if (!IsCompareSlotRunning(slot))
            {
                SetCompareStatus(slot, "");
                SetCompareOutput(slot, "");
            }
        }
    }

    private static string BuildCompareSelectedEntrySummary(StringEntryViewModel? entry)
    {
        if (entry == null)
        {
            return "비교할 행이 없습니다. 번역 화면에서 행을 고르세요.";
        }

        var rec = string.IsNullOrWhiteSpace(entry.Rec) ? "(REC 없음)" : entry.Rec.Trim();
        var edid = string.IsNullOrWhiteSpace(entry.Edid) ? "(EDID 없음)" : entry.Edid.Trim();
        return $"#{entry.OrderIndex} · {rec} · {edid}";
    }

    private string BuildCompareSelectedEntrySummary() => BuildCompareSelectedEntrySummary(SelectedEntry);

    [RelayCommand(CanExecute = nameof(CanStartProjectOperation))]
    private Task RunCompare1Async() => RunProjectOperationAsync("Compare", token => RunCompareSlotAsync(1, token));

    [RelayCommand(CanExecute = nameof(CanStartProjectOperation))]
    private Task RunCompare2Async() => RunProjectOperationAsync("Compare", token => RunCompareSlotAsync(2, token));

    [RelayCommand(CanExecute = nameof(CanStartProjectOperation))]
    private Task RunCompare3Async() => RunProjectOperationAsync("Compare", token => RunCompareSlotAsync(3, token));

    [RelayCommand(CanExecute = nameof(CanStartProjectOperation))]
    private Task RunCompareAllAsync() => RunProjectOperationAsync("Compare", async token =>
    {
        for (var slot = 1; slot <= 3; slot++)
        {
            token.ThrowIfCancellationRequested();
            await RunCompareSlotAsync(slot, token);
        }
    });

    [RelayCommand]
    private void ClearCompareOutputs()
    {
        Compare1Status = "";
        Compare1Output = "";
        Compare2Status = "";
        Compare2Output = "";
        Compare3Status = "";
        Compare3Output = "";
        _compareEntryId = SelectedEntry?.Id;
    }

    private async Task RunCompareSlotAsync(int slot, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsCompareSlotRunning(slot))
        {
            return;
        }

        if (!TryCreateCompareExecutionContext(slot, out var context))
        {
            return;
        }

        SetCompareIsRunning(slot, true);
        SetCompareStatus(slot, "실행 중...");
        try
        {
            var globalGlossary = CompareIncludeGlobalGlossary ? await TryLoadGlobalGlossaryAsync(cancellationToken) : null;
            var franchiseTranslationMemory = CompareIncludeFranchiseTranslationMemory ? await TryLoadFranchiseTranslationMemoryAsync(cancellationToken) : null;
            var referenceNames = CompareIncludeFranchiseTranslationMemory ? await TryLoadReferenceNameMemoryAsync(cancellationToken) : null;
            cancellationToken.ThrowIfCancellationRequested();
            var speaker = await TryLoadCompareSpeakerAsync(context.Entry.Id, cancellationToken);
            var request = BuildCompareRequest(context, globalGlossary, franchiseTranslationMemory, referenceNames) with { SpeakerName = speaker };

            var result = await _compareTranslationService.RunAsync(request, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!ReferenceEquals(SelectedEntry, context.Entry))
            {
                SetCompareOutput(slot, "");
                SetCompareStatus(slot, $"#{context.Entry.OrderIndex} 행의 결과는 다른 행을 선택해 표시하지 않았습니다. 다시 실행하세요.");
                return;
            }

            ApplyCompareResult(slot, result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetCompareStatus(slot, "중지됨");
            throw;
        }
        catch (Exception ex)
        {
            var user = UserFacingErrorClassifier.Classify(ex);
            SetCompareOutput(slot, ex.ToString());
            SetCompareStatus(slot, $"{user.Code}: {user.Message}");
            if (user.Code == UserFacingErrorClassifier.InvalidApiKeyCode) AskForApiKeyInsteadOfRefused(translating: false);
        }
        finally
        {
            SetCompareIsRunning(slot, false);
        }
    }

    /// <summary>
    /// The compared line's speaker as a real run names it, with the game translation's Korean name ("Elenwen
    /// (엘렌웬)"): the comparison sent none, so it previewed a different prompt from the run's.
    /// </summary>
    private async Task<string?> TryLoadCompareSpeakerAsync(long rowId, CancellationToken cancellationToken)
    {
        if (_projectState.Db is not { } db)
        {
            return null;
        }

        var gameStrings = _gameStringService == null ? null : await _gameStringService.TryLoadAsync(cancellationToken);
        var names = await XTranslatorAi.Core.Translation.DialogueSpeakerNames.LoadAsync(db, gameStrings, cancellationToken);
        return names.GetValueOrDefault(rowId);
    }

    private CompareTranslationService.Request BuildCompareRequest(
        CompareExecutionContext context,
        IReadOnlyList<GlossaryEntry>? globalGlossary,
        IReadOnlyDictionary<string, string>? franchiseTranslationMemory,
        IReadOnlyList<(string Source, string Target)>? referenceNames
    )
    {
        var maxOut = ComputeMaxOutputTokens(context.ModelName);

        return new CompareTranslationService.Request(
            GeminiClient: _geminiClient,
            ProjectDb: _projectState.Db,
            ApiKey: context.ApiKey,
            ModelName: context.ModelName,
            ThinkingOff: context.ThinkingOff,
            SourceLang: SourceLang.Trim(),
            TargetLang: TargetLang.Trim(),
            SystemPrompt: BuildSystemPrompt(),
            SourceText: context.SourceText,
            Edid: context.Entry.Edid,
            Rec: context.Entry.Rec,
            BatchSize: BatchSize,
            MaxChars: MaxCharsPerBatch,
            Parallel: MaxParallelRequests,
            MaxOutputTokens: maxOut,
            UseRecStyleHints: UseRecStyleHints,
            EnableRepairPass: EnableRepairPass,
            EnableSessionTermMemory: EnableSessionTermMemory,
            SemanticRepairMode: SemanticRepairMode,
            EnableTemplateFixer: EnableTemplateFixer,
            KeepSkyrimTagsRaw: KeepSkyrimTagsRaw,
            EnableDialogueContextWindow: EnableDialogueContextWindow,
            EnablePromptCache: EnablePromptCache,
            EnableRiskyCandidateRerank: EnableRiskyCandidateRerank,
            RiskyCandidateCount: RiskyCandidateCount,
            IncludeProjectGlossary: CompareIncludeProjectGlossary,
            GlobalGlossary: globalGlossary,
            GlobalTranslationMemory: franchiseTranslationMemory,
            IsDirectPluginSource: context.Entry.PluginLocation != null,
            // A real run also uses the official-name index and the project TM; without them the comparison
            // translated differently from the run it is meant to preview.
            ReferenceNameMemory: referenceNames,
            IncludeProjectTranslationMemory: CompareIncludeFranchiseTranslationMemory
        );
    }

    private void ApplyCompareResult(int slot, CompareTranslationService.Result result)
    {
        if (!result.HasRow)
        {
            SetCompareStatus(slot, "결과를 읽지 못했습니다.");
            return;
        }

        if (result.Status == StringEntryStatus.Done)
        {
            SetCompareOutput(slot, result.DestText);
            SetCompareStatus(slot, result.TranslationMemoryHit ? "완료(TM)" : "완료");
            return;
        }

        if (result.Status == StringEntryStatus.Error)
        {
            var raw = result.ErrorMessage ?? "Unknown error";
            var classified = UserFacingErrorClassifier.ClassifyErrorMessage(raw);
            var statusText = classified.Code == "E000" ? "Error" : $"{classified.Code}: {classified.Message}";
            SetCompareOutput(slot, raw);
            SetCompareStatus(slot, statusText);
            return;
        }

        SetCompareOutput(slot, result.DestText);
        SetCompareStatus(slot, result.Status.ToString());
    }

    private bool IsCompareSlotRunning(int slot)
    {
        return (slot == 1 && Compare1IsRunning) || (slot == 2 && Compare2IsRunning) || (slot == 3 && Compare3IsRunning);
    }

    private bool TryCreateCompareExecutionContext(int slot, out CompareExecutionContext context)
    {
        context = default!;

        if (IsTranslating || !IsWorkspaceInteractive)
        {
            SetCompareStatus(slot, "번역 중에는 Compare 실행을 잠시 멈춰주세요.");
            return false;
        }

        var entry = SelectedEntry;
        if (entry == null)
        {
            SetCompareStatus(slot, "번역 화면에서 비교할 행을 먼저 고르세요.");
            return false;
        }

        if (!TryGetApiKey("모델을 비교하려면", out var apiKey))
        {
            SetCompareStatus(slot, "Gemini API 키를 넣은 뒤 다시 실행하세요.");
            return false;
        }

        var sourceText = entry.SourceText ?? "";
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            SetCompareStatus(slot, "원문(Source)이 비어있습니다.");
            return false;
        }

        var modelName = slot switch
        {
            1 => Compare1Model,
            2 => Compare2Model,
            3 => Compare3Model,
            _ => "",
        };
        var thinkingOff = slot switch
        {
            1 => Compare1ThinkingOff,
            2 => Compare2ThinkingOff,
            3 => Compare3ThinkingOff,
            _ => false,
        };

        var trimmedModel = (modelName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(trimmedModel))
        {
            SetCompareStatus(slot, "모델명을 선택/입력하세요.");
            return false;
        }

        context = new CompareExecutionContext(entry, apiKey, sourceText, trimmedModel, thinkingOff);
        return true;
    }

    private sealed record CompareExecutionContext(
        StringEntryViewModel Entry,
        string ApiKey,
        string SourceText,
        string ModelName,
        bool ThinkingOff
    );

    private void SetCompareIsRunning(int slot, bool isRunning)
    {
        switch (slot)
        {
            case 1:
                Compare1IsRunning = isRunning;
                break;
            case 2:
                Compare2IsRunning = isRunning;
                break;
            case 3:
                Compare3IsRunning = isRunning;
                break;
        }
    }

    private void SetCompareStatus(int slot, string status)
    {
        switch (slot)
        {
            case 1:
                Compare1Status = status ?? "";
                break;
            case 2:
                Compare2Status = status ?? "";
                break;
            case 3:
                Compare3Status = status ?? "";
                break;
        }
    }

    private void SetCompareOutput(int slot, string output)
    {
        switch (slot)
        {
            case 1:
                Compare1Output = output ?? "";
                break;
            case 2:
                Compare2Output = output ?? "";
                break;
            case 3:
                Compare3Output = output ?? "";
                break;
        }
    }
}
