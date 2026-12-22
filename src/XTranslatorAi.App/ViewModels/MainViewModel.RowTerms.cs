using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using XTranslatorAi.App.Collections;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Text;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The glossary's terms in the open row, beside its translation. The lookup found only what was typed into it: which of the
/// row's words the glossary fixes had to be guessed, or read from the quality check afterwards.
/// </summary>
public partial class MainViewModel
{
    /// <summary>The terms the editor lists: those in the open row, or what the lookup found once something is typed there.</summary>
    public ObservableRangeCollection<GlossaryLookupResultViewModel> RowTerms { get; } = new();

    [ObservableProperty] private bool _isFindingRowTerms;

    internal Task RowTermsWork { get; set; } = Task.CompletedTask;
    private long _rowTermsRequest;

    // Compiling the glossary takes a pattern for each entry; it is kept until the glossary changes.
    private (int Signature, GlossaryApplier Terms)? _rowTermsGlossary;

    private bool _termsRefreshQueued;

    /// <summary>
    /// The glossary changed; opening a file replaces both lists, one after the other. What was looked up goes with it: its
    /// entries are put into the translation by a click, and an entry just corrected put the old word in.
    /// </summary>
    private void QueueTermsRefresh()
    {
        if (_termsRefreshQueued) return;
        _termsRefreshQueued = true;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _termsRefreshQueued = false;
            RefreshRowTerms();
            RebuildGlossaryLookupResults();
        }));
    }

    private void RefreshRowTerms()
    {
        var request = ++_rowTermsRequest;
        if (SelectedEntry is not { SourceText.Length: > 0 } entry || Glossary.Count + GlobalGlossary.Count == 0)
        {
            ShowRowTerms(Array.Empty<GlossaryLookupResultViewModel>());
            return;
        }

        var project = Glossary.Select(ToCoreGlossaryEntry).ToList();
        var global = GlobalGlossary.Select(ToCoreGlossaryEntry).ToList();
        RowTermsWork = FindRowTermsAsync(RowTermsWork, request, entry.SourceText, project, global);
        _ = PutAwayEarlierTermsAsync(RowTermsWork, request);
    }

    /// <summary>The first search through a large glossary takes a while. The terms of the row left before are not this one's.</summary>
    private async Task PutAwayEarlierTermsAsync(Task search, long request)
    {
        // Usually it is done before this: emptied at once, the list would blink at every row.
        await Task.WhenAny(search, Task.Delay(150));
        if (search.IsCompleted || request != _rowTermsRequest) return;
        ShowRowTerms(Array.Empty<GlossaryLookupResultViewModel>(), isFinding: true);
    }

    private void ShowRowTerms(IReadOnlyList<GlossaryLookupResultViewModel> terms, bool isFinding = false)
    {
        IsFindingRowTerms = isFinding;
        RowTerms.ReplaceAll(terms);
    }

    private async Task FindRowTermsAsync(Task earlier, long request, string source, List<GlossaryEntry> project, List<GlossaryEntry> global)
    {
        await earlier;
        // Moving on quickly leaves only the last row's terms to find.
        if (request != _rowTermsRequest) return;
        try
        {
            var kept = _rowTermsGlossary;
            var (glossary, found) = await Task.Run(() =>
            {
                // As a run merges them: the project's entry for a word goes before the shared one.
                var merged = GlossaryMerger.Merge(project, global).Where(term => !string.IsNullOrWhiteSpace(term.TargetTerm)).ToList();
                var signature = new HashCode();
                foreach (var term in merged) signature.Add(term);
                var current = signature.ToHashCode();
                var compiled = kept is { } earlierGlossary && earlierGlossary.Signature == current ? earlierGlossary.Terms : new GlossaryApplier(merged);
                return ((current, compiled), FindTerms(compiled, merged, project, source));
            });
            _rowTermsGlossary = glossary;
            if (request == _rowTermsRequest) ShowRowTerms(found);
        }
        catch (Exception ex)
        {
            AppLog.Write($"WARN 행의 용어를 찾지 못했습니다: {ex.Message}");
            if (request == _rowTermsRequest) ShowRowTerms(Array.Empty<GlossaryLookupResultViewModel>());
        }
    }

    private static List<GlossaryLookupResultViewModel> FindTerms(GlossaryApplier compiled, List<GlossaryEntry> merged, List<GlossaryEntry> project, string source)
    {
        var fromProject = project.Select(term => (term.SourceTerm, term.TargetTerm)).ToHashSet();
        var suggested = compiled.Apply(source).PromptOnlyPairs
            .Select(pair => merged.FirstOrDefault(term => term.SourceTerm == pair.Source && term.TargetTerm == pair.Target))
            .OfType<GlossaryEntry>();
        return compiled.ForcedEntries(source).Concat(suggested)
            .DistinctBy(term => (term.SourceTerm, term.TargetTerm))
            .Select(term => ToLookupResult(fromProject.Contains((term.SourceTerm, term.TargetTerm)), term))
            .ToList();
    }

    private static GlossaryLookupResultViewModel ToLookupResult(bool isProject, GlossaryEntry term)
        => new(isProject ? ProjectScope : GlobalScope, term.Category ?? "", term.SourceTerm, term.TargetTerm, term.Enabled, term.MatchMode,
            term.ForceMode, term.Priority, term.Note ?? "");
}
