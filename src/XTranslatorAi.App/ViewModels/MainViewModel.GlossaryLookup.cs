using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Data;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    private const string ProjectScope = "프로젝트";
    private const string GlobalScope = "전체";

    partial void OnGlossaryLookupTextChanged(string value) => RebuildGlossaryLookupResults();
    partial void OnGlossaryLookupIncludeProjectChanged(bool value) => RebuildGlossaryLookupResults();
    partial void OnGlossaryLookupIncludeGlobalChanged(bool value) => RebuildGlossaryLookupResults();

    private SortMenu<GlossaryLookupResultViewModel>? _glossaryLookupSort;

    /// <summary>The orders the lookup's grid had by its column headings.</summary>
    public SortMenu<GlossaryLookupResultViewModel> GlossaryLookupSort => _glossaryLookupSort ??= new SortMenu<GlossaryLookupResultViewModel>("쓰는 순서", CompareLookupResults,
        order => ((ListCollectionView)GlossaryLookupResultsView).CustomSort = order,
        ("원문", (a, b) => RowOrder.Text(a.SourceTerm, b.SourceTerm)),
        ("번역어", (a, b) => RowOrder.Text(a.TargetTerm, b.TargetTerm)),
        ("분류", (a, b) => RowOrder.Text(a.Category, b.Category)),
        ("용어집", (a, b) => RowOrder.Text(a.Scope, b.Scope)),
        ("우선순위", (a, b) => b.Priority.CompareTo(a.Priority)),
        ("메모", (a, b) => RowOrder.Text(a.Note, b.Note)));

    /// <summary>What a run goes by first: the entries in use, then the higher priority.</summary>
    private static int CompareLookupResults(GlossaryLookupResultViewModel a, GlossaryLookupResultViewModel b)
        => (b.Enabled, b.Priority).CompareTo((a.Enabled, a.Priority)) is not 0 and var byUse ? byUse
            : StringComparer.OrdinalIgnoreCase.Compare(a.SourceTerm, b.SourceTerm) is not 0 and var bySource ? bySource
            : StringComparer.OrdinalIgnoreCase.Compare(a.TargetTerm, b.TargetTerm);

    private void RebuildGlossaryLookupResults()
    {
        var q = (GlossaryLookupText ?? "").Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            GlossaryLookupResults.Clear();
            GlossaryLookupResultsView.Refresh();
            return;
        }

        var results = new List<GlossaryLookupResultViewModel>();

        if (GlossaryLookupIncludeProject)
        {
            foreach (var entry in Glossary)
            {
                if (entry == null || !MatchesGlossaryQuery(entry, q))
                {
                    continue;
                }

                results.Add(CreateGlossaryLookupResult(ProjectScope, entry));
            }
        }

        if (GlossaryLookupIncludeGlobal)
        {
            foreach (var entry in GlobalGlossary)
            {
                if (entry == null || !MatchesGlossaryQuery(entry, q))
                {
                    continue;
                }

                results.Add(CreateGlossaryLookupResult(GlobalScope, entry));
            }
        }

        GlossaryLookupResults.ReplaceAll(results.Order(Comparer<GlossaryLookupResultViewModel>.Create(CompareLookupResults)).ToList());
        GlossaryLookupResultsView.Refresh();
    }

    private static bool MatchesGlossaryQuery(GlossaryEntryViewModel entry, string q)
    {
        return ContainsIgnoreCase(entry.Category ?? "", q)
               || ContainsIgnoreCase(entry.SourceTerm ?? "", q)
               || ContainsIgnoreCase(entry.TargetTerm ?? "", q)
               || ContainsIgnoreCase(entry.Note ?? "", q);
    }

    private static GlossaryLookupResultViewModel CreateGlossaryLookupResult(string scope, GlossaryEntryViewModel entry)
    {
        return new GlossaryLookupResultViewModel(
            Scope: scope,
            Category: entry.Category ?? "",
            SourceTerm: entry.SourceTerm ?? "",
            TargetTerm: entry.TargetTerm ?? "",
            Enabled: entry.Enabled,
            MatchMode: entry.MatchMode,
            ForceMode: entry.ForceMode,
            Priority: entry.Priority,
            Note: entry.Note ?? ""
        );
    }
}
