using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The orders of a list without column headings, as the items of its "정렬" menu. One is picked; "거꾸로 정렬" turns it round.
/// </summary>
public sealed class SortMenu<T> : ObservableObject where T : class
{
    private readonly Comparison<T> _usual;
    private readonly Action<IComparer?> _apply;
    private readonly Dictionary<SortChoice, Comparison<T>?> _comparisons = new();
    private SortChoice _picked;
    private bool _isDescending;

    /// <param name="usualLabel">The name of the order the rows come in.</param>
    /// <param name="usual">That order, which rows that compare equal keep.</param>
    /// <param name="apply">Puts the list in order; null leaves the rows as they come.</param>
    public SortMenu(string usualLabel, Comparison<T> usual, Action<IComparer?> apply, params (string Label, Comparison<T> Compare)[] others)
    {
        _usual = usual;
        _apply = apply;
        _picked = Add(usualLabel, null);
        foreach (var (label, compare) in others) Add(label, compare);
        Choices = _comparisons.Keys.ToList();
        _picked.IsPicked = true;
    }

    public IReadOnlyList<SortChoice> Choices { get; }

    public bool IsDescending
    {
        get => _isDescending;
        set
        {
            if (SetProperty(ref _isDescending, value)) Apply();
        }
    }

    private SortChoice Add(string label, Comparison<T>? compare)
    {
        var choice = new SortChoice(label, Pick);
        _comparisons.Add(choice, compare);
        return choice;
    }

    private void Pick(SortChoice choice)
    {
        if (ReferenceEquals(choice, _picked)) return;
        _picked.IsPicked = false;
        _picked = choice;
        _picked.IsPicked = true;
        Apply();
    }

    private void Apply() => _apply(RowOrder.By(_comparisons[_picked], IsDescending, _usual));
}

public sealed class SortChoice : ObservableObject
{
    private bool _isPicked;

    public SortChoice(string label, Action<SortChoice> pick)
    {
        Label = label;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public string Label { get; }

    public IRelayCommand PickCommand { get; }

    public bool IsPicked
    {
        get => _isPicked;
        set => SetProperty(ref _isPicked, value);
    }
}

/// <summary>Rows compared by what one of their columns would show.</summary>
internal static class RowOrder
{
    private const int BlankLast = 1000;

    /// <summary>An empty text goes after the others whichever way they are sorted: sorting by the error is for reading the errors.</summary>
    public static int Text(string? a, string? b)
        => (string.IsNullOrWhiteSpace(a), string.IsNullOrWhiteSpace(b)) switch
        {
            (true, true) => 0,
            (true, false) => BlankLast,
            (false, true) => -BlankLast,
            _ => Math.Sign(string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase)),
        };

    /// <summary>The comparer for a list; null for the order its rows come in, which needs no sorting.</summary>
    public static IComparer? By<T>(Comparison<T>? compare, bool descending, Comparison<T> usual) where T : class
        => compare == null && !descending ? null : new Comparer<T>(compare, descending, usual);

    private sealed class Comparer<T>(Comparison<T>? compare, bool descending, Comparison<T> usual) : IComparer where T : class
    {
        public int Compare(object? x, object? y)
        {
            if (x is not T a || y is not T b) return 0;
            if (compare == null) return descending ? usual(b, a) : usual(a, b);
            var order = compare(a, b);
            // Rows that compare equal keep the usual order, in both directions.
            if (order == 0) return usual(a, b);
            return descending && Math.Abs(order) != BlankLast ? -order : order;
        }
    }
}
