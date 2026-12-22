using System;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels.Tabs;

public interface IEntryEditorHost : INotifyPropertyChanged
{
    bool IsTranslating { get; }
    string DestEditorToolTip { get; }
    StringEntryViewModel? SelectedEntry { get; }
    IAsyncRelayCommand SaveSelectedDestCommand { get; }
    IAsyncRelayCommand RetranslateOpenRowCommand { get; }
    IAsyncRelayCommand<System.Collections.IList?> ToggleSourceFixCommand { get; }
    IRelayCommand<System.Collections.IList?> CopyRowsCommand { get; }

    ObservableRangeCollection<GlossaryLookupResultViewModel> RowTerms { get; }
    bool IsFindingRowTerms { get; }
    string GlossaryLookupText { get; set; }
    bool GlossaryLookupIncludeProject { get; set; }
    bool GlossaryLookupIncludeGlobal { get; set; }
    ICollectionView GlossaryLookupResultsView { get; }
    SortMenu<GlossaryLookupResultViewModel> GlossaryLookupSort { get; }
}

/// <summary>Where the editor goes from a row: through the rows on the translation page, through the results on the quality check's.</summary>
public sealed record EditorSteps(
    IAsyncRelayCommand SaveAndNext, IRelayCommand Previous, IRelayCommand Next,
    string SaveAndNextToolTip, string PreviousToolTip, string NextToolTip);

/// <summary>The open row's original and translation, its terms, and what is done with it. The two pages that edit share it.</summary>
public sealed class EntryEditorViewModel : ObservableObject, IDisposable
{
    private readonly IEntryEditorHost _host;
    private readonly EditorSteps _steps;

    public EntryEditorViewModel(IEntryEditorHost host, EditorSteps steps)
    {
        _host = host;
        _steps = steps;
        _host.PropertyChanged += HostOnPropertyChanged;
    }

    private void HostOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName ?? "");
        if (e.PropertyName == nameof(GlossaryLookupText)) OnPropertyChanged(nameof(IsLookingUp));
    }

    public StringEntryViewModel? SelectedEntry => _host.SelectedEntry;

    // Read-only during a run: a row the run finishes would replace the typed text.
    public bool IsTranslating => _host.IsTranslating;

    public string DestEditorToolTip => _host.DestEditorToolTip;

    public IAsyncRelayCommand SaveSelectedDestCommand => _host.SaveSelectedDestCommand;
    public IAsyncRelayCommand RetranslateOpenRowCommand => _host.RetranslateOpenRowCommand;
    public IAsyncRelayCommand<System.Collections.IList?> ToggleSourceFixCommand => _host.ToggleSourceFixCommand;
    public IRelayCommand<System.Collections.IList?> CopyRowsCommand => _host.CopyRowsCommand;

    public IAsyncRelayCommand SaveAndNextCommand => _steps.SaveAndNext;
    public IRelayCommand PreviousCommand => _steps.Previous;
    public IRelayCommand NextCommand => _steps.Next;
    public string SaveAndNextToolTip => _steps.SaveAndNextToolTip;
    public string PreviousToolTip => _steps.PreviousToolTip;
    public string NextToolTip => _steps.NextToolTip;

    public ObservableRangeCollection<GlossaryLookupResultViewModel> RowTerms => _host.RowTerms;
    public bool IsFindingRowTerms => _host.IsFindingRowTerms;

    /// <summary>Something is typed in the lookup: its results take the place of the row's terms.</summary>
    public bool IsLookingUp => !string.IsNullOrWhiteSpace(GlossaryLookupText);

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
    public SortMenu<GlossaryLookupResultViewModel> GlossaryLookupSort => _host.GlossaryLookupSort;

    public void Dispose() => _host.PropertyChanged -= HostOnPropertyChanged;
}
