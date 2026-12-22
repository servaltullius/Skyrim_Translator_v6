using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels.Tabs;

public interface IStringsTabHost : IEntryEditorHost
{
    bool IsProjectLoaded { get; }
    bool HasApiKey { get; }
    string ApiKeySummary { get; }
    IAsyncRelayCommand OpenFileCommand { get; }
    IAsyncRelayCommand<MainViewModel.RecentFile?> OpenRecentFileCommand { get; }
    ObservableRangeCollection<MainViewModel.RecentFile> RecentFiles { get; }
    bool HasRecentFiles { get; }
    IRelayCommand EnterApiKeyCommand { get; }
    string EntryFilterText { get; set; }
    IReadOnlyList<Tally> EntryStates { get; }
    Tally EntryStateFilter { get; set; }
    bool IsEntryFilterOn { get; }
    IRelayCommand ClearEntryFiltersCommand { get; }
    IReadOnlyList<EntrySort> EntrySorts { get; }
    EntrySort SelectedEntrySort { get; set; }
    bool EntrySortDescending { get; set; }
    EmptyState? EntriesEmpty { get; }
    string PendingBadge { get; }
    bool EntryFilterTagsOnly { get; set; }
    bool EntryFilterTagMismatchOnly { get; set; }
    ICollectionView EntriesView { get; }
    string VisibleEntrySummary { get; }
    new StringEntryViewModel? SelectedEntry { get; set; }
    IAsyncRelayCommand<System.Collections.IList?> RetranslateSelectedCommand { get; }
    IAsyncRelayCommand RetranslateVisibleCommand { get; }
    IAsyncRelayCommand SaveAndNextCommand { get; }
    IRelayCommand PreviousEntryCommand { get; }
    IRelayCommand NextEntryCommand { get; }
}
