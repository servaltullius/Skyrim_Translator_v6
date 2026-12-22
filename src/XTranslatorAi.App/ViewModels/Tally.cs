using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace XTranslatorAi.App.ViewModels;

/// <summary>One part of a state band and its entry in the legend, which filters the list to what it counts.</summary>
public sealed partial class Tally : ObservableObject
{
    private readonly StateTone[] _counted;
    private readonly string _unit;

    /// <param name="tone">Its colour in the band; null for an entry that is no part of it ("전체").</param>
    /// <param name="counted">What it counts; everything when none is given.</param>
    public Tally(string label, StateTone? tone, string unit, params StateTone[] counted)
    {
        Label = label;
        Tone = tone;
        _unit = unit;
        _counted = counted;
    }

    public string Label { get; }

    public StateTone? Tone { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    [NotifyPropertyChangedFor(nameof(Weight))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private int _count;

    /// <summary>An entry of nothing takes no room, unless it is the filter in use.</summary>
    [ObservableProperty] private bool _isShown = true;

    public string CountText => Count.ToString("N0");

    public double Weight => Count;

    public string Summary => $"{Label} {CountText}{_unit}";

    public bool Includes(StateTone tone) => _counted.Length == 0 || _counted.Contains(tone);

    /// <summary>Counts <paramref name="tones"/> into <paramref name="tallies"/>.</summary>
    /// <param name="total">What an entry that counts everything shows, when it is not the number of tones.</param>
    public static void Recount(IReadOnlyList<Tally> tallies, IEnumerable<StateTone> tones, Tally? filter, int? total = null)
    {
        var counts = new int[StateTones.BandOrder.Count];
        foreach (var tone in tones) counts[(int)tone]++;
        foreach (var tally in tallies)
        {
            var everything = tally._counted.Length == 0;
            tally.Count = everything ? total ?? counts.Sum() : tally._counted.Sum(tone => counts[(int)tone]);
            tally.IsShown = everything || tally.Count > 0 || ReferenceEquals(tally, filter);
        }
    }
}
