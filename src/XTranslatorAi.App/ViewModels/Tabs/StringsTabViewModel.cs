using System;
using System.ComponentModel;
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
    }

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

    // The editor is read-only during a run: a row the run finishes would replace the typed text.
    public bool IsTranslating => _host.IsTranslating;

    // The first steps shown until a file is open.
    public bool HasApiKey => _host.HasApiKey;
    public string ApiKeySummary => _host.ApiKeySummary;
    public IAsyncRelayCommand OpenFileCommand => _host.OpenFileCommand;
    public IRelayCommand EnterApiKeyCommand => _host.EnterApiKeyCommand;

    public string EntryFilterText
    {
        get => _host.EntryFilterText;
        set => _host.EntryFilterText = value;
    }

    public ObservableRangeCollection<string> EntryStatusFilterValues => _host.EntryStatusFilterValues;

    public string EntryFilterStatus
    {
        get => _host.EntryFilterStatus;
        set => _host.EntryFilterStatus = value;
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

    // The view binds these on this tab, not the window's view model: added to MainViewModel only, "표시 M / 전체 N행" beside
    // the search box and the editor's tooltip during a run were never shown.
    public string VisibleEntrySummary => _host.VisibleEntrySummary;

    public string DestEditorToolTip => _host.DestEditorToolTip;

    public StringEntryViewModel? SelectedEntry
    {
        get => _host.SelectedEntry;
        set => _host.SelectedEntry = value;
    }

    public IAsyncRelayCommand SaveSelectedDestCommand => _host.SaveSelectedDestCommand;

    public IAsyncRelayCommand<System.Collections.IList?> RetranslateSelectedCommand => _host.RetranslateSelectedCommand;
    public IAsyncRelayCommand<System.Collections.IList?> ToggleSourceFixCommand => _host.ToggleSourceFixCommand;

    public IAsyncRelayCommand RetranslateVisibleCommand => _host.RetranslateVisibleCommand;

    public string GlossaryLookupText
    {
        get => _host.GlossaryLookupText;
        set => _host.GlossaryLookupText = value;
    }

    public bool GlossaryLookupIncludeProject
    {
        get => _host.GlossaryLookupIncludeProject;
        set => _host.GlossaryLookupIncludeProject = value;
    }

    public bool GlossaryLookupIncludeGlobal
    {
        get => _host.GlossaryLookupIncludeGlobal;
        set => _host.GlossaryLookupIncludeGlobal = value;
    }

    public ICollectionView GlossaryLookupResultsView => _host.GlossaryLookupResultsView;

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _host.PropertyChanged -= HostOnPropertyChanged;
    }
}
