using System.Collections.Generic;
using System.Linq;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The window's header: which file is open, how far it is in a sentence, and which of the three buttons comes next. A bar
/// of numbers in the status line ("완료 817 · 대기 431 · 전체 1248 · 65%") was all that told it before.
/// </summary>
public partial class MainViewModel
{
    public string WorkTitle => IsProjectLoaded ? CurrentXmlFileName : "번역할 파일을 여세요";

    public string WorkSummary
    {
        get
        {
            if (_isClosing) return "작업을 마치고 닫는 중입니다.";
            if (_isSwitchingProject) return "파일을 읽고 있습니다.";
            if (_isSavingXml || IsPluginIoBusy) return "파일을 저장하고 있습니다.";
            if (!IsProjectLoaded) return "스카이림 플러그인(ESP·ESM·ESL)이나 xTranslator XML을 엽니다.";
            var progress = $"{TotalCount:N0}행 가운데 {DoneCount:N0}행 완료({ProgressRatio:P0})";
            if (IsTranslating) return IsPaused ? $"일시정지했습니다. {progress}" : $"번역하고 있습니다. {progress}";
            if (PendingCount > 0) return progress;
            return (DoneCount == TotalCount ? $"{TotalCount:N0}행을 모두 번역했습니다." : $"{progress}, 나머지는 건너뛴 행입니다.")
                   + (IsCheckNext ? " 다음은 품질 검사입니다." : "");
        }
    }

    /// <summary>What 번역 시작 would translate, beside its button and on the rail.</summary>
    public string PendingText => PendingCount > 0 ? $"{PendingCount:N0}행" : "";

    public string PendingBadge => PendingCount > 0 ? PendingCount.ToString("N0") : "";

    private bool IsAllTranslated => IsProjectLoaded && !IsTranslating && PendingCount == 0;

    /// <summary>Everything is translated and nothing has been checked: told in the header and on the rail.</summary>
    public bool IsCheckNext => IsAllTranslated && !HasFullLqaScan;

    /// <summary>
    /// "파일 저장" is drawn as the next step: checked, and no error left to fix. "번역 시작" is green at all times, as "중지" is red.
    /// </summary>
    public bool IsSaveNext => IsAllTranslated && HasFullLqaScan && !LqaIssues.Any(issue => issue.Tone == StateTone.Error);

    /// <summary>Something is going on: a file is read or saved, a run, a check or another tool.</summary>
    public bool IsBusy => !IsWorkspaceInteractive || IsLqaScanning || _projectOperations.IsRunning || (IsTranslating && !IsPaused);

    private static readonly HashSet<string> OverviewSources = new()
    {
        nameof(TotalCount), nameof(DoneCount), nameof(PendingCount), nameof(IsTranslating), nameof(IsPaused), nameof(IsProjectLoaded),
        nameof(IsWorkspaceInteractive), nameof(IsLqaScanning), nameof(CurrentXmlFileName), nameof(HasFullLqaScan),
    };

    private static readonly string[] OverviewProperties =
    {
        nameof(WorkTitle), nameof(WorkSummary), nameof(PendingText), nameof(PendingBadge), nameof(IsCheckNext),
        nameof(IsSaveNext), nameof(LqaBadge), nameof(IsBusy), nameof(EntriesEmpty), nameof(LqaEmpty),
    };
}
