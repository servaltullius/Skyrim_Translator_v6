using System;
using System.Collections;
using System.Collections.Generic;

namespace XTranslatorAi.App.ViewModels;

/// <summary>An order for the rows. The strings grid sorted by its column headings; the list has these instead.</summary>
public sealed record EntrySort(string Label, Comparison<StringEntryViewModel>? Compare)
{
    public static IReadOnlyList<EntrySort> All { get; } = new[]
    {
        new EntrySort("파일 순서", null),
        new EntrySort("상태", (a, b) => StateTones.ReviewRank(a.Tone).CompareTo(StateTones.ReviewRank(b.Tone))),
        new EntrySort("REC", (a, b) => RowOrder.Text(a.Rec, b.Rec)),
        new EntrySort("EDID", (a, b) => RowOrder.Text(a.Edid, b.Edid)),
        new EntrySort("원문", (a, b) => RowOrder.Text(a.SourceText, b.SourceText)),
        new EntrySort("번역문", (a, b) => RowOrder.Text(a.DestText, b.DestText)),
        new EntrySort("오류·보류 내용", (a, b) => RowOrder.Text(a.UserFacingErrorMessage, b.UserFacingErrorMessage)),
    };

    /// <summary>The comparer for the list; null for the file's own order, which needs no sorting.</summary>
    public IComparer? ToComparer(bool descending) => RowOrder.By(Compare, descending, static (a, b) => a.OrderIndex.CompareTo(b.OrderIndex));
}
