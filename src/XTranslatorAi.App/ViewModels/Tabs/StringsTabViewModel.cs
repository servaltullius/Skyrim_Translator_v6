using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels.Tabs;

public sealed class StringsTabViewModel : ObservableObject, IDisposable
{
    private readonly IStringsTabHost _host;

    public StringsTabViewModel(IStringsTabHost host)
    {
        _host = host;
        _host.PropertyChanged += HostOnPropertyChanged;
        Editor = new EntryEditorViewModel(host, new EditorSteps(host.SaveAndNextCommand, host.PreviousEntryCommand, host.NextEntryCommand,
            "번역문을 저장하고 다음 행으로 갑니다(Ctrl+Enter).", "이전 행", "다음 행(F8은 번역하지 못한 다음 행으로 갑니다)"));
        EntryBand = host.EntryStates.Where(state => state.Tone != null).ToList();
    }

    public EntryEditorViewModel Editor { get; }

    private void HostOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.PropertyName))
        {
            OnPropertyChanged(string.Empty);
            return;
        }

        OnPropertyChanged(e.PropertyName);
    }

    public bool IsProjectLoaded => _host.IsProjectLoaded;

    // The first steps shown until a file is open.
    public bool HasApiKey => _host.HasApiKey;
    public string ApiKeySummary => _host.ApiKeySummary;
    public IAsyncRelayCommand OpenFileCommand => _host.OpenFileCommand;
    public IRelayCommand EnterApiKeyCommand => _host.EnterApiKeyCommand;
    public ObservableRangeCollection<MainViewModel.RecentFile> RecentFiles => _host.RecentFiles;
    public bool HasRecentFiles => _host.HasRecentFiles;
    public IAsyncRelayCommand<MainViewModel.RecentFile?> OpenRecentFileCommand => _host.OpenRecentFileCommand;

    public string PendingBadge => _host.PendingBadge;

    public string EntryFilterText
    {
        get => _host.EntryFilterText;
        set => _host.EntryFilterText = value;
    }

    /// <summary>The legend over the list; <see cref="EntryBand"/> is the part of it the band draws.</summary>
    public IReadOnlyList<Tally> EntryStates => _host.EntryStates;
    public IReadOnlyList<Tally> EntryBand { get; }

    public Tally EntryStateFilter
    {
        get => _host.EntryStateFilter;
        set => _host.EntryStateFilter = value;
    }

    public bool IsEntryFilterOn => _host.IsEntryFilterOn;
    public IRelayCommand ClearEntryFiltersCommand => _host.ClearEntryFiltersCommand;
    public EmptyState? EntriesEmpty => _host.EntriesEmpty;

    public IReadOnlyList<EntrySort> EntrySorts => _host.EntrySorts;

    public EntrySort SelectedEntrySort
    {
        get => _host.SelectedEntrySort;
        set => _host.SelectedEntrySort = value;
    }

    public bool EntrySortDescending
    {
        get => _host.EntrySortDescending;
        set => _host.EntrySortDescending = value;
    }

    public bool EntryFilterTagsOnly
    {
        get => _host.EntryFilterTagsOnly;
        set => _host.EntryFilterTagsOnly = value;
    }

    public bool EntryFilterTagMismatchOnly
    {
        get => _host.EntryFilterTagMismatchOnly;
        set => _host.EntryFilterTagMismatchOnly = value;
    }

    public ICollectionView EntriesView => _host.EntriesView;

    // The view binds this on this tab, not the window's view model: added to MainViewModel only, it was never shown.
    public string VisibleEntrySummary => _host.VisibleEntrySummary;

    public StringEntryViewModel? SelectedEntry
    {
        get => _host.SelectedEntry;
        set => _host.SelectedEntry = value;
    }

    public IAsyncRelayCommand<System.Collections.IList?> RetranslateSelectedCommand => _host.RetranslateSelectedCommand;
    public IAsyncRelayCommand<System.Collections.IList?> ToggleSourceFixCommand => _host.ToggleSourceFixCommand;

    public IAsyncRelayCommand RetranslateVisibleCommand => _host.RetranslateVisibleCommand;

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Editor.Dispose();
        _host.PropertyChanged -= HostOnPropertyChanged;
    }
}
