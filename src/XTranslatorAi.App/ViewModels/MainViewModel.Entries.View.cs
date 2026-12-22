using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.Core.Text;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    // The grid filters live on the translation text and status. Typing a fix into the editor under a search or
    // "보호 요소 불일치만" used to remove the row mid-edit, which cleared the selection and blanked the editor. The
    // selected row therefore stays visible until the selection moves (IsOpenInEditor turns false and
    // OnEntryPropertyChanged checks the row again), or until the user changes the filter itself.
    private bool _isApplyingEntryFilterChange;
    private bool _isClearingEntryFilters;

    /// <summary>The rows counted by state: the legend over the list, each entry a filter.</summary>
    public IReadOnlyList<Tally> EntryStates { get; } = StateTones.CreateRowTallies();

    private Tally? _entryStateFilter;

    /// <summary>The state the list shows; "전체" when nothing else is picked.</summary>
    [AllowNull]
    public Tally EntryStateFilter
    {
        get => _entryStateFilter ?? EntryStates[0];
        set
        {
            var picked = value ?? EntryStates[0];
            var changed = !ReferenceEquals(picked, EntryStateFilter);
            _entryStateFilter = picked;
            // Told also when nothing changed: Ctrl+click takes the legend's mark off without picking another.
            OnPropertyChanged();
            if (!changed) return;
            RecountEntryStates();
            ApplyEntryFilterChange();
        }
    }

    public bool IsEntryFilterOn => !ReferenceEquals(EntryStateFilter, EntryStates[0]) || EntryFilterTagsOnly || EntryFilterTagMismatchOnly
                                   || !string.IsNullOrWhiteSpace(EntryFilterText);

    public IReadOnlyList<EntrySort> EntrySorts => EntrySort.All;

    partial void OnSelectedEntrySortChanged(EntrySort value) => ApplyEntrySort();

    partial void OnEntrySortDescendingChanged(bool value) => ApplyEntrySort();

    private void ApplyEntrySort() => ((ListCollectionView)EntriesView).CustomSort = SelectedEntrySort.ToComparer(EntrySortDescending);

    [RelayCommand]
    private void ClearEntryFilters()
    {
        _isClearingEntryFilters = true;
        try
        {
            EntryFilterTagsOnly = false;
            EntryFilterText = "";
            EntryStateFilter = EntryStates[0];
        }
        finally
        {
            _isClearingEntryFilters = false;
        }

        ApplyEntryFilterChange();
    }

    partial void OnEntryFilterTextChanged(string value) => ApplyEntryFilterChange();

    partial void OnEntryFilterTagsOnlyChanged(bool value)
    {
        if (!value && EntryFilterTagMismatchOnly)
        {
            EntryFilterTagMismatchOnly = false;
            return;
        }

        ApplyEntryFilterChange();
    }

    partial void OnEntryFilterTagMismatchOnlyChanged(bool value)
    {
        if (value && !EntryFilterTagsOnly)
        {
            EntryFilterTagsOnly = true;
            return;
        }

        ApplyEntryFilterChange();
    }

    private void ApplyEntryFilterChange()
    {
        // Each filter taken off on the way would go over every row again.
        if (_isClearingEntryFilters) return;
        OnPropertyChanged(nameof(IsEntryFilterOn));
        _isApplyingEntryFilterChange = true;
        try
        {
            EntriesView.Refresh();
        }
        finally
        {
            _isApplyingEntryFilterChange = false;
        }

        // The new filter hides the open row, so it is no longer kept for the editor (leaving it saves its edit).
        if (SelectedEntry is { } selected && !MatchesEntryFilter(selected))
        {
            SelectedEntry = null;
        }
    }

    private static void KeepSelectedEntryInView(StringEntryViewModel? oldValue, StringEntryViewModel? newValue)
    {
        if (oldValue != null)
        {
            oldValue.IsOpenInEditor = false;
        }

        if (newValue != null)
        {
            newValue.IsOpenInEditor = true;
        }
    }

    // Row properties the filter reads. A change can move the row into or out of the filtered grid.
    private static readonly HashSet<string> EntryFilterProperties = new(StringComparer.Ordinal)
    {
        nameof(StringEntryViewModel.Edid),
        nameof(StringEntryViewModel.Rec),
        nameof(StringEntryViewModel.SourceText),
        nameof(StringEntryViewModel.DestText),
        nameof(StringEntryViewModel.Tone),
        nameof(StringEntryViewModel.ErrorMessage),
        nameof(StringEntryViewModel.AgentHoldReason),
        nameof(StringEntryViewModel.IsOpenInEditor),
    };

    private readonly HashSet<StringEntryViewModel> _watchedEntries = new();
    private bool _entriesRefreshQueued;

    /// <summary>How many rows the search and status filter leave, next to the search box; it was never shown.</summary>
    public string VisibleEntrySummary
    {
        get
        {
            if (Entries.Count == 0)
            {
                return "";
            }

            var visible = EntriesView is System.Windows.Data.CollectionView view ? view.Count : TotalCount;
            return visible == Entries.Count ? $"전체 {Entries.Count}행" : $"표시 {visible} / 전체 {Entries.Count}행";
        }
    }

    /// <summary>What the list shows when it has no row to show; null while it has any.</summary>
    public EmptyState? EntriesEmpty
        => !IsProjectLoaded || !((CollectionView)EntriesView).IsEmpty ? null
            : Entries.Count == 0 ? new EmptyState("번역할 글이 없습니다", "이 파일에는 화면에 나오는 글이 없습니다.")
            : new EmptyState("조건에 맞는 행이 없습니다", "찾는 말이나 고른 상태를 바꿔 보세요.", "모두 보기", ClearEntryFiltersCommand);

    private void NotifyVisibleEntriesChanged()
    {
        OnPropertyChanged(nameof(VisibleEntrySummary));
        OnPropertyChanged(nameof(EntriesEmpty));
    }

    private bool _entryRecountQueued;

    private void RecountEntryStates() => Tally.Recount(EntryStates, Entries.Select(entry => entry.Tone), EntryStateFilter);

    // Once for the rows a run changes together: 300 of them come in at a time.
    private void QueueEntryRecount()
    {
        if (_entryRecountQueued) return;
        _entryRecountQueued = true;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _entryRecountQueued = false;
            RecountEntryStates();
        }));
    }

    private bool RecordEntryFilter(object obj)
    {
        var shown = EntryFilter(obj);
        if (obj is StringEntryViewModel entry)
        {
            entry.IsShownInEntriesView = shown;
        }

        return shown;
    }

    private void OnEntriesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var entry in _watchedEntries)
            {
                entry.PropertyChanged -= OnEntryPropertyChanged;
            }

            _watchedEntries.Clear();
            foreach (var entry in Entries)
            {
                Watch(entry);
            }

            RecountEntryStates();
            return;
        }

        foreach (var entry in e.OldItems?.OfType<StringEntryViewModel>() ?? Enumerable.Empty<StringEntryViewModel>())
        {
            entry.PropertyChanged -= OnEntryPropertyChanged;
            _watchedEntries.Remove(entry);
        }

        foreach (var entry in e.NewItems?.OfType<StringEntryViewModel>() ?? Enumerable.Empty<StringEntryViewModel>())
        {
            Watch(entry);
        }

        QueueEntryRecount();
    }

    private void Watch(StringEntryViewModel entry)
    {
        if (_watchedEntries.Add(entry))
        {
            entry.PropertyChanged += OnEntryPropertyChanged;
        }
    }

    /// <summary>
    /// A row that stops matching (translated under a "대기" filter, or left after an edit) is taken out of the view
    /// on its own. A hidden row that starts matching needs a refresh, queued once for many such changes: without
    /// live filtering a refresh of 67,390 rows takes milliseconds.
    /// </summary>
    private void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Typed, rewritten by a tool or cleared for another translation: the file just saved is behind the rows now.
        if (e.PropertyName == nameof(StringEntryViewModel.DestText)) SavedFilePath = null;
        if (e.PropertyName == nameof(StringEntryViewModel.Tone)) QueueEntryRecount();

        if (sender is not StringEntryViewModel entry || e.PropertyName == null || !EntryFilterProperties.Contains(e.PropertyName))
        {
            return;
        }

        var shouldShow = EntryFilter(entry);
        if (shouldShow == entry.IsShownInEntriesView)
        {
            return;
        }

        if (!shouldShow && EntriesView is IEditableCollectionView editable && editable.CurrentEditItem == null && !editable.IsAddingNew)
        {
            // Committing an edit filters that item again; it leaves the view and records its new filter result.
            editable.EditItem(entry);
            editable.CommitEdit();
            return;
        }

        QueueEntriesRefresh();
    }

    private void QueueEntriesRefresh()
    {
        if (_entriesRefreshQueued)
        {
            return;
        }

        _entriesRefreshQueued = true;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _entriesRefreshQueued = false;
            EntriesView.Refresh();
        }));
    }

    private bool EntryFilter(object obj)
    {
        if (obj is not StringEntryViewModel entry)
        {
            return true;
        }

        if (entry.IsOpenInEditor && !_isApplyingEntryFilterChange)
        {
            return true;
        }

        return MatchesEntryFilter(entry);
    }

    private bool MatchesEntryFilter(StringEntryViewModel entry)
    {
        if (!EntryStateFilter.Includes(entry.Tone))
        {
            return false;
        }

        var q = (EntryFilterText ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(q) && !MatchesEntryQuery(entry, q))
        {
            return false;
        }

        if (EntryFilterTagMismatchOnly)
        {
            return HasTokenMismatch(entry.SourceText, entry.DestText);
        }

        if (EntryFilterTagsOnly)
        {
            return HasAnyUiTags(entry.SourceText);
        }

        return true;
    }

    private static bool MatchesEntryQuery(StringEntryViewModel entry, string q)
    {
        if (entry.TryMatchLocationQuery(q, out var locationMatch)) return locationMatch;
        // A number finds that row number or Id exactly; "50" used to bring #150 and #500-#509 along.
        return string.Equals(entry.OrderIndex.ToString(), q, StringComparison.Ordinal)
               || string.Equals(entry.Id.ToString(), q, StringComparison.Ordinal)
               || ContainsIgnoreCase(entry.Edid ?? "", q)
               || ContainsIgnoreCase(entry.Rec ?? "", q)
               || ContainsIgnoreCase(entry.SourceText, q)
               || ContainsIgnoreCase(entry.DestText, q)
               || ContainsIgnoreCase(entry.ErrorMessage ?? "", q)
               || ContainsIgnoreCase(entry.AgentHoldDisplayText, q);
    }

    private static bool ContainsIgnoreCase(string haystack, string needle)
        => haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool HasAnyUiTags(string text) => LqaScanner.HasProtectedText(text);

    private static bool HasTokenMismatch(string sourceText, string destText)
        => LqaScanner.HasTokenMismatch(sourceText, destText);
}
