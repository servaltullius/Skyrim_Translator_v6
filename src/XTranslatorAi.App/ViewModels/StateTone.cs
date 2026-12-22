using System;
using System.Collections.Generic;
using System.Linq;

namespace XTranslatorAi.App.ViewModels;

/// <summary>What a row looks like in the band, its legend and the list (Themes/Tokens.xaml has a colour for each).</summary>
public enum StateTone
{
    Done,

    /// <summary>Translated from the translation memory, not by the model.</summary>
    Memory,

    /// <summary>Came with its translation in the opened XML.</summary>
    Existing,
    Edited,
    Working,
    Waiting,
    Error,
    Skipped,
}

public static class StateTones
{
    private static readonly IReadOnlyDictionary<StateTone, string> Labels = new Dictionary<StateTone, string>
    {
        [StateTone.Done] = "완료",
        [StateTone.Memory] = "TM 적용",
        [StateTone.Existing] = "기존 번역",
        [StateTone.Edited] = "직접 수정",
        [StateTone.Working] = "번역 중",
        [StateTone.Waiting] = "대기",
        [StateTone.Error] = "오류",
        [StateTone.Skipped] = "건너뜀",
    };

    /// <summary>The order in the band: what is translated from the left, what is left to do after it.</summary>
    public static IReadOnlyList<StateTone> BandOrder { get; } = new[]
    {
        StateTone.Done, StateTone.Memory, StateTone.Existing, StateTone.Edited,
        StateTone.Working, StateTone.Waiting, StateTone.Error, StateTone.Skipped,
    };

    /// <summary>The order when the rows are sorted by state: what needs a person first.</summary>
    private static readonly StateTone[] ReviewOrder =
    {
        StateTone.Error, StateTone.Waiting, StateTone.Working, StateTone.Edited,
        StateTone.Skipped, StateTone.Done, StateTone.Memory, StateTone.Existing,
    };

    public static string ToLabel(StateTone tone) => Labels[tone];

    public static int ReviewRank(StateTone tone) => Array.IndexOf(ReviewOrder, tone);

    /// <summary>The filters of the translation page: everything, what a person has to look at, and each state.</summary>
    public static IReadOnlyList<Tally> CreateRowTallies()
        => new[]
            {
                new Tally("전체", null, "행"),
                new Tally("검토 필요", null, "행", StateTone.Waiting, StateTone.Error, StateTone.Edited),
            }
            .Concat(BandOrder.Select(tone => new Tally(ToLabel(tone), tone, "행", tone)))
            .ToList();

    /// <summary>The filters of the quality check, in the colours its results take (LqaIssueViewModel.Tone).</summary>
    public static IReadOnlyList<Tally> CreateIssueTallies()
        => new[]
        {
            new Tally("전체", null, "건"),
            new Tally("오류", StateTone.Error, "건", StateTone.Error),
            new Tally("경고", StateTone.Working, "건", StateTone.Working),
            new Tally("참고", StateTone.Edited, "건", StateTone.Edited),
            new Tally("확인함", StateTone.Done, "건", StateTone.Done),
        };
}
