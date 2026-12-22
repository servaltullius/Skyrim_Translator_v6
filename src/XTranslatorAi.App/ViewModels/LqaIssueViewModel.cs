using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace XTranslatorAi.App.ViewModels;

public sealed partial class LqaIssueViewModel : ObservableObject, ICopiedRow
{
    public long Id { get; }
    public int OrderIndex { get; }
    public string? Edid { get; }
    public string? Rec { get; }

    public string Severity { get; }
    public string Code { get; }
    public string Message { get; }

    public string SeverityDisplay => LqaIssueLabels.Severity(Severity);
    public string CodeDisplay => LqaIssueLabels.Code(Code);

    /// <summary>The message under the kind's name, which some messages start with themselves ("용어 누락: Vampire => 흡혈귀").</summary>
    public string Detail => Message.StartsWith(CodeDisplay + ": ", StringComparison.Ordinal) ? Message[(CodeDisplay.Length + 2)..] : Message;

    /// <summary>Marked "확인함": looked at and left as it is (MainViewModel.ToggleLqaReviewedAsync).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReviewedDisplay))]
    [NotifyPropertyChangedFor(nameof(Tone))]
    private bool _isReviewed;

    public string ReviewedDisplay => IsReviewed ? "확인함" : "";

    /// <summary>The colour and the filter it is counted under (StateTones.CreateIssueTallies): one looked at counts there alone.</summary>
    public StateTone Tone => IsReviewed ? StateTone.Done
        : string.Equals(Severity, "Error", StringComparison.OrdinalIgnoreCase) ? StateTone.Error
        : string.Equals(Severity, "Warn", StringComparison.OrdinalIgnoreCase) ? StateTone.Working
        : StateTone.Edited;

    public string SourcePreview { get; }
    public string DestPreview { get; }

    public string CopyText => ICopiedRow.Line(SeverityDisplay, ReviewedDisplay, CodeDisplay, OrderIndex, Edid, Rec, Message, SourcePreview, DestPreview);

    public LqaIssueViewModel(
        long id,
        int orderIndex,
        string? edid,
        string? rec,
        string severity,
        string code,
        string message,
        string sourceText,
        string destText
    )
    {
        Id = id;
        OrderIndex = orderIndex;
        Edid = edid;
        Rec = rec;
        Severity = severity ?? "";
        Code = code ?? "";
        Message = message ?? "";
        SourcePreview = Preview(sourceText);
        DestPreview = Preview(destText);
    }

    public bool MatchesQuery(string q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return true;
        }

        return ContainsIgnoreCase(OrderIndex.ToString(), q)
               || ContainsIgnoreCase(Id.ToString(), q)
               || ContainsIgnoreCase(Edid ?? "", q)
               || ContainsIgnoreCase(Rec ?? "", q)
               || ContainsIgnoreCase(Severity, q)
               || ContainsIgnoreCase(SeverityDisplay, q)
               || ContainsIgnoreCase(Code, q)
               || ContainsIgnoreCase(CodeDisplay, q)
               || ContainsIgnoreCase(ReviewedDisplay, q)
               || ContainsIgnoreCase(Message, q)
               || ContainsIgnoreCase(SourcePreview, q)
               || ContainsIgnoreCase(DestPreview, q);
    }

    private static bool ContainsIgnoreCase(string haystack, string needle)
        => haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

    private static string Preview(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var s = text.Replace("\r", "").Replace("\n", " ");
        return s.Length <= 120 ? s : s[..120] + "…";
    }
}

