using System;
using CommunityToolkit.Mvvm.ComponentModel;
using XTranslatorAi.Core.Diagnostics;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Text;

namespace XTranslatorAi.App.ViewModels;

public partial class StringEntryViewModel : ObservableObject, ICopiedRow
{
    public long Id { get; }
    public int OrderIndex { get; }

    [ObservableProperty] private string? _edid;
    [ObservableProperty] private string? _rec;
    [ObservableProperty] private string _sourceText = "";
    [ObservableProperty] private string _destText = "";
    [ObservableProperty] private StringEntryStatus _status;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Tone))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isTranslationMemoryApplied;

    /// <summary>Marked "원문 오류 수정": translated against a wrong English on purpose, so the quality check leaves it out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowToolTip))]
    [NotifyPropertyChangedFor(nameof(SourceFixText))]
    private bool _isSourceFix;

    /// <summary>
    /// Marked "원문 오류 수정", but an XML import replaced its translation since: the quality check reads it in full (and
    /// <see cref="IsSourceFix"/> is false) until the user marks it again.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowToolTip))]
    [NotifyPropertyChangedFor(nameof(SourceFixText))]
    private bool _sourceFixNeedsCheck;

    /// <summary>
    /// Reason agent mode held this row (<c>agent_hold</c> note while <see cref="StringEntryStatus.Skipped"/>); null when
    /// not held. Empty string means held without a note.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAgentHeld))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(UserFacingErrorMessage))]
    [NotifyPropertyChangedFor(nameof(AgentHoldDisplayText))]
    [NotifyPropertyChangedFor(nameof(RowToolTip))]
    [NotifyPropertyChangedFor(nameof(LineText))]
    private string? _agentHoldReason;

    public bool IsAgentHeld => Status == StringEntryStatus.Skipped && AgentHoldReason != null;

    public string AgentHoldDisplayText => !IsAgentHeld ? ""
        : string.IsNullOrWhiteSpace(AgentHoldReason) ? "에이전트 보류"
        : $"에이전트 보류: {AgentHoldReason.Trim()}";

    /// <summary>
    /// True while this is the selected row, whose text the editor shows. The strings grid keeps it visible even when
    /// its text or status stops matching the filter, and filters it again when this turns false.
    /// </summary>
    [ObservableProperty] private bool _isOpenInEditor;

    /// <summary>The strings grid filter's last answer for this row: whether the row is in the filtered view.</summary>
    internal bool IsShownInEntriesView { get; set; } = true;

    public StringEntryViewModel(long id, int orderIndex)
    {
        Id = id;
        OrderIndex = orderIndex;
    }

    public string StatusText => IsAgentHeld ? "건너뜀(보류)" : StateTones.ToLabel(Tone);

    /// <summary>The state the row is counted and coloured as: its status, with a translation taken from the TM and one the XML came with apart.</summary>
    public StateTone Tone => Status switch
    {
        StringEntryStatus.Done => IsTranslationMemoryApplied ? StateTone.Memory : StateTone.Done,
        StringEntryStatus.Edited => StateTone.Edited,
        StringEntryStatus.InProgress => StateTone.Working,
        StringEntryStatus.Error => StateTone.Error,
        StringEntryStatus.Skipped => ProjectLqaScan.CheckStatus(Status, SourceText, DestText) == StringEntryStatus.Done ? StateTone.Existing : StateTone.Skipped,
        _ => StateTone.Waiting,
    };

    public string CopyText => ICopiedRow.Line(OrderIndex, StatusText, Edid, Rec, UserFacingErrorMessage, SourceText, DestText);

    /// <summary>The list's second line: the translation, or why there is none to read.</summary>
    public string LineText => IsAgentHeld ? AgentHoldDisplayText
        : Status == StringEntryStatus.Error ? UserFacingErrorMessage is { Length: > 0 } error ? error : "번역하지 못했습니다."
        : DestPreview is { Length: > 0 } translation ? translation
        : Status switch
        {
            StringEntryStatus.InProgress => "번역하고 있습니다.",
            StringEntryStatus.Edited => "번역문을 비워 두었습니다.",
            StringEntryStatus.Skipped => "번역하지 않는 행입니다.",
            StringEntryStatus.Pending => "아직 번역하지 않았습니다.",
            _ => "번역문이 없습니다.",
        };

    /// <summary>What went wrong, whole, for the editor.</summary>
    public string ErrorNote => Status == StringEntryStatus.Error ? LineText : "";

    /// <summary>The second line tells about the row; it is not its translation.</summary>
    public bool IsLineANote => IsAgentHeld || Status == StringEntryStatus.Error || DestText.Length == 0;

    private void NotifyLineChanged()
    {
        OnPropertyChanged(nameof(LineText));
        OnPropertyChanged(nameof(ErrorNote));
        OnPropertyChanged(nameof(IsLineANote));
    }

    partial void OnStatusChanged(StringEntryStatus value)
    {
        // A hold lasts while the row is 건너뜀: the project drops the note on any other status (StringNotePolicy).
        if (value != StringEntryStatus.Skipped)
        {
            AgentHoldReason = null;
        }

        OnPropertyChanged(nameof(IsAgentHeld));
        OnPropertyChanged(nameof(Tone));
        OnPropertyChanged(nameof(StatusText));
        NotifyLineChanged();
        OnPropertyChanged(nameof(UserFacingErrorMessage));
        OnPropertyChanged(nameof(AgentHoldDisplayText));
        OnPropertyChanged(nameof(RowToolTip));
    }

    public string UserFacingErrorMessage
    {
        get
        {
            if (IsAgentHeld)
            {
                return AgentHoldDisplayText;
            }

            if (Status != StringEntryStatus.Error)
            {
                return "";
            }

            var error = UserFacingErrorClassifier.ClassifyErrorMessage(ErrorMessage);
            if (error.Code == "E000")
            {
                return "";
            }

            var suffix = error.DetailsInApiLogs ? " (API 기록 화면 참고)" : "";
            return $"{error.Code}: {error.Message}{suffix}";
        }
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(UserFacingErrorMessage));
        OnPropertyChanged(nameof(RowToolTip));
        NotifyLineChanged();
    }

    public string SourcePreview => Preview(SourceText);
    public string DestPreview => Preview(DestText);

    // Loading, translation results, retranslate and the fix-up tools set DestText to what they write to the
    // project DB; only the editor types text the DB has not received. Without this distinction an edit stayed
    // in the grid while XML/ESP export, reopening and the next run read the old DB text.
    private string _savedDestText = "";
    private bool _isEditorChange;

    /// <summary>The translation as the editor shows it. Text typed here is unsaved until committed.</summary>
    public string EditableDestText
    {
        get => DestText;
        set
        {
            _isEditorChange = true;
            try
            {
                DestText = value ?? "";
            }
            finally
            {
                _isEditorChange = false;
            }
        }
    }

    /// <summary>True when the editor changed the translation away from the text last read from or saved to the DB.</summary>
    public bool HasUnsavedDestEdit => !string.Equals(DestText, _savedDestText, StringComparison.Ordinal);

    /// <summary>Records that the project DB now holds <paramref name="savedText"/> for this row.</summary>
    public void MarkDestTextSaved(string savedText)
    {
        _savedDestText = savedText;
        OnPropertyChanged(nameof(HasUnsavedDestEdit));
    }

    partial void OnSourceTextChanged(string value)
    {
        OnPropertyChanged(nameof(SourcePreview));
        NotifyExistingTranslationChanged();
    }

    // Whether a skipped row came with a translation is read from its two texts.
    private void NotifyExistingTranslationChanged()
    {
        if (Status != StringEntryStatus.Skipped) return;
        OnPropertyChanged(nameof(Tone));
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnDestTextChanged(string value)
    {
        if (!_isEditorChange)
        {
            _savedDestText = value;
        }

        OnPropertyChanged(nameof(DestPreview));
        OnPropertyChanged(nameof(EditableDestText));
        OnPropertyChanged(nameof(HasUnsavedDestEdit));
        NotifyLineChanged();
        NotifyExistingTranslationChanged();
    }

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
