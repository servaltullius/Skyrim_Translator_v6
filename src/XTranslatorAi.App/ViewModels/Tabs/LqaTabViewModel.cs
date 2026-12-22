using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;

namespace XTranslatorAi.App.ViewModels.Tabs;

public sealed class LqaTabViewModel : ObservableObject, IDisposable
{
    private readonly ILqaTabHost _host;

    public LqaTabViewModel(ILqaTabHost host)
    {
        _host = host;
        _host.PropertyChanged += HostOnPropertyChanged;
        Editor = new EntryEditorViewModel(host, new EditorSteps(host.SaveAndNextIssueCommand, host.PreviousIssueCommand, host.NextIssueCommand,
            "번역문을 저장하고 다음 문제로 갑니다(Ctrl+Enter).", "이전 문제(Shift+F8)", "다음 문제(F8)"));
        LqaBand = host.LqaStates.Where(state => state.Tone != null).ToList();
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

    public IAsyncRelayCommand ScanLqaCommand => _host.ScanLqaCommand;
    public IRelayCommand ClearLqaCommand => _host.ClearLqaCommand;
    public IRelayCommand ShowAllLqaCommand => _host.ShowAllLqaCommand;

    public string LqaFilterText
    {
        get => _host.LqaFilterText;
        set => _host.LqaFilterText = value;
    }

    public bool LqaHideInfo
    {
        get => _host.LqaHideInfo;
        set => _host.LqaHideInfo = value;
    }

    public bool LqaHideReviewed
    {
        get => _host.LqaHideReviewed;
        set => _host.LqaHideReviewed = value;
    }

    public string LqaVisibleSummary => _host.LqaVisibleSummary;
    public bool IsLqaFilterOn => _host.IsLqaFilterOn;
    public string LqaBadge => _host.LqaBadge;
    public bool HasLqaIssues => _host.HasLqaIssues;

    public SortMenu<LqaIssueViewModel> LqaSort => _host.LqaSort;

    public IReadOnlyList<Tally> LqaStates => _host.LqaStates;
    public IReadOnlyList<Tally> LqaBand { get; }

    public Tally LqaStateFilter
    {
        get => _host.LqaStateFilter;
        set => _host.LqaStateFilter = value;
    }

    public ObservableRangeCollection<string> LqaKinds => _host.LqaKinds;

    // Null while the box's list is replaced; the host picks what it shows after that.
    public string? LqaKindFilter
    {
        get => _host.LqaKindFilter;
        set
        {
            if (value != null) _host.LqaKindFilter = value;
        }
    }

    public EmptyState? LqaEmpty => _host.LqaEmpty;
    public bool IsLqaScanning => _host.IsLqaScanning;

    public ICollectionView LqaIssuesView => _host.LqaIssuesView;

    public LqaIssueViewModel? SelectedLqaIssue
    {
        get => _host.SelectedLqaIssue;
        set => _host.SelectedLqaIssue = value;
    }

    public IAsyncRelayCommand<System.Collections.IList?> ToggleLqaReviewedCommand => _host.ToggleLqaReviewedCommand;

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Editor.Dispose();
        _host.PropertyChanged -= HostOnPropertyChanged;
    }
}
