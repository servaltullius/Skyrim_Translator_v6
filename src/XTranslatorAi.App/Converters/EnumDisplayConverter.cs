using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;
using XTranslatorAi.Core.Text;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.Converters;

/// <summary>Shows Korean names for enum values and the languages of a plugin's Strings files; the bound value stays as it is.</summary>
public sealed class EnumDisplayConverter : IValueConverter
{
    private static readonly Dictionary<Enum, string> Names = new()
    {
        [GlossaryMatchMode.WordBoundary] = "단어 단위",
        [GlossaryMatchMode.Substring] = "부분 일치",
        [GlossaryMatchMode.Regex] = "정규식",
        [GlossaryForceMode.ForceToken] = "강제 적용",
        [GlossaryForceMode.PromptOnly] = "참고 힌트",
        [PlaceholderSemanticRepairMode.Off] = "하지 않음",
        [PlaceholderSemanticRepairMode.Soft] = "확실한 오류만",
        [PlaceholderSemanticRepairMode.Strict] = "조사·어순까지",
    };

    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["english"] = "영어", ["korean"] = "한국어", ["japanese"] = "일본어", ["german"] = "독일어", ["french"] = "프랑스어",
        ["spanish"] = "스페인어", ["italian"] = "이탈리아어", ["russian"] = "러시아어", ["chinese"] = "중국어",
    };

    public static string ToDisplay(object? value)
        => value switch
        {
            Enum e when Names.TryGetValue(e, out var name) => name,
            string language when Languages.TryGetValue(language, out var name) => name,
            _ => value?.ToString() ?? "",
        };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => ToDisplay(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("Display names are not converted back; bind SelectedItem to the enum.");
}
