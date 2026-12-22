using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels.Tabs;

public interface ILqaTabHost : IEntryEditorHost
{
    IAsyncRelayCommand ScanLqaCommand { get; }
    IRelayCommand ClearLqaCommand { get; }
    IRelayCommand ShowAllLqaCommand { get; }

    string LqaFilterText { get; set; }
    bool LqaHideInfo { get; set; }
    bool LqaHideReviewed { get; set; }
    string LqaVisibleSummary { get; }
    bool IsLqaFilterOn { get; }
    string LqaBadge { get; }
    bool HasLqaIssues { get; }
    IReadOnlyList<Tally> LqaStates { get; }
    Tally LqaStateFilter { get; set; }
    ObservableRangeCollection<string> LqaKinds { get; }
    string LqaKindFilter { get; set; }
    SortMenu<LqaIssueViewModel> LqaSort { get; }
    EmptyState? LqaEmpty { get; }
    bool IsLqaScanning { get; }
    ICollectionView LqaIssuesView { get; }

    LqaIssueViewModel? SelectedLqaIssue { get; set; }

    IAsyncRelayCommand SaveAndNextIssueCommand { get; }
    IRelayCommand PreviousIssueCommand { get; }
    IRelayCommand NextIssueCommand { get; }
    IAsyncRelayCommand<System.Collections.IList?> ToggleLqaReviewedCommand { get; }
}
