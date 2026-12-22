using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.Core.Text;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    [RelayCommand(CanExecute = nameof(CanScanLqa))]
    private async Task ScanLqaAsync()
    {
        if (!IsProjectLoaded)
        {
            return;
        }

        // The check reads the rows' text; save a typed edit first so it judges what export will write.
        if (!await TryCommitPendingDestEditsAsync())
        {
            return;
        }

        IsLqaScanning = true;
        _lqaRowsChangedDuringScan.Clear();
        var db = _projectState.Db;
        try
        {
            StatusMessage = "품질 검사 중...";
            var issues = await BuildLqaIssuesAsync();
            var marks = db == null
                ? new Dictionary<(long StringId, string Code), string>()
                : await db.GetLqaReviewedMarksAsync(CancellationToken.None);

            // The scan runs off the UI thread, so the window stays usable; row Ids restart at 1 in every
            // project, so results of a project the user has since left must not be shown over the new one.
            if (!ReferenceEquals(db, _projectState.Db))
            {
                return;
            }

            _lqaReviewedMarks = new Dictionary<(long StringId, string Code), string>(marks);
            ApplyLqaReviewedMarks(issues);
            HasFullLqaScan = true;
            LqaIssues.ReplaceAll(issues);
            LqaIssuesView.Refresh();
            await RecheckLqaRowsChangedDuringScanAsync();

            // The first result the list shows: with "참고 숨기기" the first result may be hidden.
            if (SelectedLqaIssue == null && LqaIssuesView.Cast<LqaIssueViewModel>().FirstOrDefault() is { } first)
            {
                SelectedLqaIssue = first;
            }

            var reviewed = LqaIssues.Count(i => i.IsReviewed);
            StatusMessage = LqaIssues.Count == 0
                ? "품질 검사: 문제를 찾지 못했습니다."
                : LqaIssues.Count == reviewed
                    ? $"품질 검사: 새 문제를 찾지 못했습니다(확인함 {reviewed}건)."
                    : $"품질 검사: 오류 {CountSeverity("Error")}건, 경고 {CountSeverity("Warn")}건, 참고 {CountSeverity("Info")}건"
                      + (reviewed > 0 ? $", 확인함 {reviewed}건" : "");
        }
        catch (Exception ex) when (ReferenceEquals(db, _projectState.Db))
        {
            SetUserFacingError("품질 검사", ex);
        }
        catch (Exception)
        {
            // The user opened another project during the scan and its DB was closed under it; the results were for the
            // project left, and the error would have shown over the new one.
        }
        finally
        {
            IsLqaScanning = false;
            ScanLqaCommand.NotifyCanExecuteChanged();
            ClearLqaCommand.NotifyCanExecuteChanged();
        }
    }

    // Results marked "확인함" are counted apart.
    private int CountSeverity(string severity)
        => LqaIssues.Count(i => !i.IsReviewed && string.Equals(i.Severity, severity, StringComparison.OrdinalIgnoreCase));

    private bool CanScanLqa() => IsProjectLoaded && !IsTranslating && !IsLqaScanning;

    [RelayCommand(CanExecute = nameof(CanClearLqa))]
    private void ClearLqa()
    {
        HasFullLqaScan = false;
        LqaIssues.Clear();
        SelectedLqaIssue = null;
        StatusMessage = "품질 검사 결과를 지웠습니다.";
        ClearLqaCommand.NotifyCanExecuteChanged();
    }

    private bool CanClearLqa() => IsProjectLoaded && !IsLqaScanning && LqaIssues.Count > 0;

    // The list holds a whole check of this project (it may be empty): a row checked again adds to it. Without one, a
    // row's results alone would read as the project's.
    private bool _hasFullLqaScan;

    public bool HasFullLqaScan
    {
        get => _hasFullLqaScan;
        private set => SetProperty(ref _hasFullLqaScan, value);
    }

    /// <summary>
    /// Quality-check issues and compare outputs describe rows of the project they came from. Row Ids restart at 1
    /// in every project, so after a switch a leftover issue selected an unrelated row of the new project with the
    /// same Id, and the compare slots showed the old row's translations under the new selection. The cost estimate
    /// line was for the earlier project's rows too.
    /// </summary>
    private void ClearProjectResults()
    {
        SelectedLqaIssue = null;
        HasFullLqaScan = false;
        LqaIssues.Clear();
        LqaFilterText = "";
        LqaStateFilter = LqaStates[0];
        LqaIssuesView.Refresh();
        _lqaReviewedMarks = new Dictionary<(long StringId, string Code), string>();
        // The earlier project's TM name index checked the new project's rows until its first full scan.
        _lqaReferenceNames = null;
        ClearLqaCommand.NotifyCanExecuteChanged();
        ClearCompareOutputs();
        LastCostEstimateSummary = "";
    }

    partial void OnLqaFilterTextChanged(string value) => LqaIssuesView.Refresh();

    partial void OnLqaHideInfoChanged(bool value) => ShowHiddenLqaChoice();

    partial void OnLqaHideReviewedChanged(bool value) => ShowHiddenLqaChoice();

    private void ShowHiddenLqaChoice()
    {
        RecountLqaStates();
        LqaIssuesView.Refresh();
    }

    /// <summary>
    /// How many results the search and "참고 숨기기" leave. Information-only results can outnumber the warnings
    /// many times over (442 on the pre-review Serana project), so they can be hidden.
    /// </summary>
    public string LqaVisibleSummary
    {
        get
        {
            if (LqaIssues.Count == 0)
            {
                return "";
            }

            var visible = LqaIssuesView is System.Windows.Data.CollectionView view ? view.Count : LqaIssues.Count;
            var reviewed = LqaIssues.Count(i => i.IsReviewed);
            return (visible == LqaIssues.Count ? $"전체 {LqaIssues.Count}건" : $"표시 {visible} / 전체 {LqaIssues.Count}건")
                   + (reviewed > 0 ? $" (확인함 {reviewed}건)" : "");
        }
    }

    private bool LqaIssueFilter(object obj)
    {
        if (obj is not LqaIssueViewModel issue)
        {
            return true;
        }

        // Picking 참고 or 확인함 shows them, hidden among the others or not.
        if (ReferenceEquals(LqaStateFilter, LqaStates[0]) ? IsHiddenLqaIssue(issue) : !LqaStateFilter.Includes(issue.Tone))
        {
            return false;
        }

        if (LqaKindFilter != LqaKindAll && issue.CodeDisplay != LqaKindFilter)
        {
            return false;
        }

        var q = (LqaFilterText ?? "").Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            return true;
        }

        return issue.MatchesQuery(q);
    }

    /// <summary>
    /// Choosing another row kept the issue list's selection on the earlier row's issue: the tab showed that issue
    /// above the other row's text, and clicking it again did nothing because it was already selected. The list now
    /// selects the chosen row's first shown issue, or nothing.
    /// </summary>
    private void FollowSelectedEntryInLqaIssues(StringEntryViewModel? entry)
    {
        if (SelectedLqaIssue == null || (entry != null && SelectedLqaIssue.Id == entry.Id))
        {
            return;
        }

        SelectedLqaIssue = entry == null
            ? null
            : LqaIssuesView.Cast<LqaIssueViewModel>().FirstOrDefault(issue => issue.Id == entry.Id);
    }

    partial void OnSelectedLqaIssueChanged(LqaIssueViewModel? value)
    {
        if (value == null)
        {
            return;
        }

        if (_projectState.TryGetById(value.Id, out var entry))
        {
            SelectedEntry = entry;
        }
    }
}
