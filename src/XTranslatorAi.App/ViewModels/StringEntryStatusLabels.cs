using System.Collections.Generic;
using XTranslatorAi.Core.Models;

namespace XTranslatorAi.App.ViewModels;

/// <summary>Korean display names for row statuses, as the agent's commands print them. The window tells more states apart (StateTones).</summary>
public static class StringEntryStatusLabels
{
    private static readonly IReadOnlyDictionary<StringEntryStatus, string> Labels = new Dictionary<StringEntryStatus, string>
    {
        [StringEntryStatus.Pending] = "대기",
        [StringEntryStatus.InProgress] = "번역 중",
        [StringEntryStatus.Done] = "완료",
        [StringEntryStatus.Skipped] = "건너뜀",
        [StringEntryStatus.Error] = "오류",
        [StringEntryStatus.Edited] = "직접 수정",
    };

    public static string ToLabel(StringEntryStatus status)
        => Labels.TryGetValue(status, out var label) ? label : status.ToString();
}
