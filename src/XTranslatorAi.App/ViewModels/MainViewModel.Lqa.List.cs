using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels;

/// <summary>What the quality check's list shows, and going through it from the keyboard.</summary>
public partial class MainViewModel
{
    private const string LqaKindAll = "모든 종류";

    /// <summary>The results counted by severity, each a filter. One marked "확인함" counts there and nowhere else.</summary>
    public IReadOnlyList<Tally> LqaStates { get; } = StateTones.CreateIssueTallies();

    private Tally? _lqaStateFilter;

    [AllowNull]
    public Tally LqaStateFilter
    {
        get => _lqaStateFilter ?? LqaStates[0];
        set
        {
            var picked = value ?? LqaStates[0];
            var changed = !ReferenceEquals(picked, LqaStateFilter);
            _lqaStateFilter = picked;
            OnPropertyChanged();
            if (!changed) return;
            RecountLqaStates();
            LqaIssuesView.Refresh();
        }
    }

    /// <summary>The kinds of results in the list ("용어 누락", "조사 오류"), to work through one at a time.</summary>
    public ObservableRangeCollection<string> LqaKinds { get; } = new() { LqaKindAll };

    [ObservableProperty] private string _lqaKindFilter = LqaKindAll;

    partial void OnLqaKindFilterChanged(string value) => LqaIssuesView.Refresh();

    public bool HasLqaIssues => LqaIssues.Count > 0;

    /// <summary>On the rail: what is left to look at, or that checking comes next.</summary>
    public string LqaBadge
        => LqaIssues.Count(issue => issue.Tone is StateTone.Error or StateTone.Working) is > 0 and var count ? count.ToString("N0") : IsCheckNext ? "다음" : "";

    private SortMenu<LqaIssueViewModel>? _lqaSort;

    /// <summary>The orders the grid had by its column headings.</summary>
    public SortMenu<LqaIssueViewModel> LqaSort => _lqaSort ??= new SortMenu<LqaIssueViewModel>("심각도",
        (a, b) => (LqaSeverityWeight(a.Severity), a.OrderIndex).CompareTo((LqaSeverityWeight(b.Severity), b.OrderIndex)) is not 0 and var order
            ? order : string.Compare(a.Code, b.Code, StringComparison.OrdinalIgnoreCase),
        order => ((ListCollectionView)LqaIssuesView).CustomSort = order,
        ("행 번호", (a, b) => a.OrderIndex.CompareTo(b.OrderIndex)),
        ("종류", (a, b) => RowOrder.Text(a.CodeDisplay, b.CodeDisplay)),
        ("EDID", (a, b) => RowOrder.Text(a.Edid, b.Edid)),
        ("REC", (a, b) => RowOrder.Text(a.Rec, b.Rec)),
        ("내용", (a, b) => RowOrder.Text(a.Detail, b.Detail)),
        ("원문", (a, b) => RowOrder.Text(a.SourcePreview, b.SourcePreview)),
        ("번역문", (a, b) => RowOrder.Text(a.DestPreview, b.DestPreview)),
        ("확인함 표시", (a, b) => RowOrder.Text(a.ReviewedDisplay, b.ReviewedDisplay)));

    /// <summary>What the page shows while its list has nothing in it; null while it has.</summary>
    public EmptyState? LqaEmpty
        => !IsProjectLoaded ? new EmptyState("검사할 파일이 없습니다", "파일을 열어 번역하면 여기에서 태그·용어·말투·조사를 검사할 수 있습니다.", "파일 열기", OpenFileCommand)
            : !((CollectionView)LqaIssuesView).IsEmpty ? null
            : IsLqaScanning ? new EmptyState("검사하고 있습니다", "끝나면 찾은 문제를 여기에 보여 줍니다. 그동안 다른 화면을 봐도 됩니다.")
            : LqaIssues.Count > 0 ? new EmptyState("보여 줄 문제가 없습니다", "찾은 문제가 모두 확인함이거나, 고른 조건에 맞지 않습니다.", "모두 보기", ShowAllLqaCommand)
            : HasFullLqaScan ? new EmptyState("문제를 찾지 못했습니다", "번역을 더 하거나 고쳤으면 다시 검사하세요.", "다시 검사", ScanLqaCommand)
            : new EmptyState("번역에서 잘못된 곳을 찾습니다",
                "빠진 태그, 용어집과 다른 말, 남은 영어, 어긋난 조사와 말투를 찾아 보여 줍니다. API를 쓰지 않아 비용이 들지 않습니다.", "검사 시작", ScanLqaCommand);

    /// <summary>The list is narrowed to a severity, a kind or what is searched for.</summary>
    public bool IsLqaFilterOn => !ReferenceEquals(LqaStateFilter, LqaStates[0]) || LqaKindFilter != LqaKindAll || !string.IsNullOrWhiteSpace(LqaFilterText);

    [RelayCommand]
    private void ShowAllLqa()
    {
        LqaFilterText = "";
        LqaKindFilter = LqaKindAll;
        LqaStateFilter = LqaStates[0];
        // What "보기" hides stays hidden, unless there is nothing else to show.
        if (!((CollectionView)LqaIssuesView).IsEmpty) return;
        LqaHideInfo = false;
        LqaHideReviewed = false;
    }

    private void NotifyVisibleIssuesChanged()
    {
        OnPropertyChanged(nameof(LqaVisibleSummary));
        OnPropertyChanged(nameof(IsLqaFilterOn));
        OnPropertyChanged(nameof(LqaEmpty));
    }

    private void RecountLqaStates()
    {
        Tally.Recount(LqaStates, LqaIssues.Select(issue => issue.Tone), LqaStateFilter, total: LqaIssues.Count(issue => !IsHiddenLqaIssue(issue)));
        var kinds = LqaIssues.Select(issue => issue.CodeDisplay).Distinct().Order(StringComparer.CurrentCulture).Prepend(LqaKindAll).ToList();
        if (!kinds.SequenceEqual(LqaKinds))
        {
            // The box lets go of its pick when its list is replaced.
            var picked = LqaKindFilter;
            LqaKinds.ReplaceAll(kinds);
            LqaKindFilter = kinds.Contains(picked) ? picked : LqaKindAll;
        }

        OnPropertyChanged(nameof(LqaBadge));
        OnPropertyChanged(nameof(IsSaveNext));
        OnPropertyChanged(nameof(HasLqaIssues));
        OnPropertyChanged(nameof(LqaEmpty));
        SaveAndNextIssueCommand.NotifyCanExecuteChanged();
    }

    private bool IsHiddenLqaIssue(LqaIssueViewModel issue)
        => (LqaHideInfo && issue.Tone == StateTone.Edited) || (LqaHideReviewed && issue.IsReviewed);

    [RelayCommand(CanExecute = nameof(CanStepThroughEntries))]
    private void NextIssue() => StepToIssue(forward: true);

    [RelayCommand(CanExecute = nameof(CanStepThroughEntries))]
    private void PreviousIssue() => StepToIssue(forward: false);

    private void StepToIssue(bool forward)
    {
        var shown = LqaIssuesView.Cast<LqaIssueViewModel>().ToList();
        var from = SelectedLqaIssue is { } selected ? shown.IndexOf(selected) : -1;
        var to = forward ? from + 1 : (from < 0 ? shown.Count : from) - 1;
        if (to >= 0 && to < shown.Count)
        {
            SelectedLqaIssue = shown[to];
            return;
        }

        StatusMessage = forward ? "아래쪽에 다른 문제가 없습니다." : "위쪽에 다른 문제가 없습니다.";
    }

    /// <summary>
    /// Saves the row's translation and goes to the next result. Saving checks the row again, which takes the results it
    /// fixed out of the list, so the next one is the first that is still there after the one worked on.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveAndNextIssue))]
    private async Task SaveAndNextIssueAsync()
    {
        var shown = LqaIssuesView.Cast<LqaIssueViewModel>().ToList();
        var from = SelectedLqaIssue is { } selected ? shown.IndexOf(selected) : -1;
        var following = shown.Skip(from + 1).Select(issue => (issue.Id, issue.Code)).ToList();
        var saves = SelectedEntry is { HasUnsavedDestEdit: true };
        if (saves && !await SaveOpenRowAsync()) return;

        var left = LqaIssuesView.Cast<LqaIssueViewModel>().GroupBy(issue => (issue.Id, issue.Code)).ToDictionary(group => group.Key, group => group.First());
        if (following.Where(left.ContainsKey).Select(key => left[key]).FirstOrDefault() is { } next)
        {
            SelectedLqaIssue = next;
            return;
        }

        StatusMessage = (saves ? "저장했습니다. " : "")
                        + (LqaIssues.Count == 0 ? "남은 문제가 없습니다."
                            : left.Count == 0 ? $"보이는 문제가 더 없습니다. 확인함이거나 고른 조건에 맞지 않아 숨긴 것이 {LqaIssues.Count:N0}건 있습니다."
                            : "아래쪽에 다른 문제가 없습니다.");
    }

    // Without a result the page has no editor: the row open on the translation page would be saved unseen.
    private bool CanSaveAndNextIssue() => CanNavigateEntries() && HasLqaIssues;
}
