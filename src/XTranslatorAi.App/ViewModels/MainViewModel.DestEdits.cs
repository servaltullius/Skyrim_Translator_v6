using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using XTranslatorAi.Core.Data;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The translation editor writes typed text into the selected row, but XML/ESP export, reopening, the next run
/// and the quality check work from the project DB. Before this, an edit was saved only by "번역문 저장": moving to
/// another row, exporting, opening another file or closing kept the edited text in the grid while the DB (and the
/// exported file) still had the old translation. Edits are now saved, exactly as that button saves them, when the
/// user leaves the row and before anything that reads the DB or replaces the project.
/// </summary>
public partial class MainViewModel
{
    // Saves started by leaving a row run without the user waiting. Everything that reads the DB or disposes it
    // awaits them first, so a save neither lands after an export read the row nor runs against a disposed DB.
    private Task _leftRowCommits = Task.CompletedTask;

    // The bulk rewrite at work (후처리 재적용, 태그 교정), waited for in the same places: a file saved meanwhile was
    // written without its changes. It reports its own failure (false) and never throws.
    private Task<bool> _rowRewrite = Task.FromResult(true);

    partial void OnSelectedEntryChanged(StringEntryViewModel? oldValue, StringEntryViewModel? newValue)
    {
        KeepSelectedEntryInView(oldValue, newValue);
        FollowSelectedEntryInLqaIssues(newValue);
        RefreshRowTerms();

        // Resolve the DB now: when the project is being replaced, the row no longer belongs to the open
        // project and its edit must not be written into the new project's row with the same Id.
        if (oldValue is not { HasUnsavedDestEdit: true } || !TryGetOwningDb(oldValue, out var db))
        {
            return;
        }

        _leftRowCommits = CommitLeftRowAsync(_leftRowCommits, db, oldValue);
    }

    private async Task CommitLeftRowAsync(Task earlierCommits, ProjectDb db, StringEntryViewModel entry)
    {
        // Earlier saves never throw (failures are reported below), so the chain keeps the user's order.
        await earlierCommits;
        if (!entry.HasUnsavedDestEdit || !ReferenceEquals(db, _projectState.Db))
        {
            return;
        }

        // Saving an emptied translation asks first; asked inside the selection change, the dialog came up while the
        // grid was still moving its selection.
        if (IsEmptiedTranslation(entry, entry.DestText))
        {
            await Task.Yield();
            if (!entry.HasUnsavedDestEdit || !ReferenceEquals(db, _projectState.Db))
            {
                return;
            }
        }

        try
        {
            StatusMessage = await CommitDestEditAsync(db, entry, entry.DestText) switch
            {
                DestEditOutcome.Saved => $"#{entry.OrderIndex} 행의 번역문 수정을 저장했습니다.",
                DestEditOutcome.BackToPending => $"#{entry.OrderIndex} 행을 대기로 돌렸습니다. '번역 시작'을 누르면 번역합니다.",
                // Kept as an unsaved edit: the next export, open or close asks again.
                _ => $"#{entry.OrderIndex} 행의 비운 번역문은 저장하지 않았습니다.",
            };
        }
        catch (Exception ex)
        {
            // The row keeps its unsaved edit, so the next export, open or close tries to save it again.
            SetUserFacingError("번역문 저장", ex);
        }
    }

    /// <summary>
    /// Saves every edit of the open project that is still only in the editor. False when one could not be
    /// saved; the caller then stops instead of exporting, replacing or closing without it.
    /// </summary>
    private async Task<bool> TryCommitPendingDestEditsAsync()
        => (await CommitPendingDestEditsAsync()).IsComplete;

    /// <summary>
    /// How the edits and the bulk rewrite waited for came out. Saved is false when an edit could not be saved;
    /// KeptEmptied counts the emptied translations the user chose not to save (취소), which stop the caller too.
    /// SavedEmpty are the rows the user just chose to keep empty (예), which an XML's save confirmation need not ask of
    /// again. RewriteFailed stops the caller as well: a file saved after it went out without the rewrite's changes, and
    /// the save's own message covered the failure.
    /// </summary>
    private readonly record struct PendingEdits(bool Saved, int KeptEmptied, IReadOnlySet<long> SavedEmpty, bool RewriteFailed)
    {
        public bool IsComplete => Saved && KeptEmptied == 0 && !RewriteFailed;
    }

    /// <summary>
    /// Saves every edit still only in the editor and the context box. The other rows are saved all the same when one is
    /// not: stopping at the first one dropped the edits after it when the window closed.
    /// </summary>
    private async Task<PendingEdits> CommitPendingDestEditsAsync()
    {
        // One that had failed before was told of then, and does not stop what the user asks for after it.
        var rewrite = _rowRewrite;
        var rewriteFailed = !rewrite.IsCompleted && !await rewrite;
        await _leftRowCommits;
        var savedEmpty = new HashSet<long>();
        var db = _projectState.Db;
        if (db == null)
        {
            return new PendingEdits(true, 0, savedEmpty, rewriteFailed);
        }

        var keptEmptied = new List<StringEntryViewModel>();
        foreach (var entry in Entries.Where(row => row.HasUnsavedDestEdit).ToList())
        {
            try
            {
                var emptied = IsEmptiedTranslation(entry, entry.DestText);
                var outcome = await CommitDestEditAsync(db, entry, entry.DestText);
                if (outcome == DestEditOutcome.NotSaved)
                {
                    keptEmptied.Add(entry);
                }
                else if (outcome == DestEditOutcome.Saved && emptied)
                {
                    savedEmpty.Add(entry.Id);
                }
            }
            catch (Exception ex)
            {
                SetUserFacingError("번역문 저장", ex);
                return new PendingEdits(false, keptEmptied.Count, savedEmpty, rewriteFailed);
            }
        }

        // The prompt uses the context box as typed, but only its button saved it: closing or opening another file
        // dropped the edit and the next run went back to the old context. An emptied box is left to the clear button.
        var context = (ProjectContextPreview ?? "").Trim();
        if (context.Length > 0)
        {
            try
            {
                var saved = await db.TryGetProjectContextAsync(CancellationToken.None);
                if (!string.Equals(saved?.ContextText?.Trim(), context, StringComparison.Ordinal))
                {
                    await db.UpsertProjectContextAsync(context, CancellationToken.None);
                }
            }
            catch (Exception ex)
            {
                SetUserFacingError("프로젝트 문맥 저장", ex);
                return new PendingEdits(false, keptEmptied.Count, savedEmpty, rewriteFailed);
            }
        }

        if (keptEmptied.Count > 0)
        {
            StatusMessage = $"비운 번역문을 저장하지 않아 멈췄습니다({string.Join(", ", keptEmptied.Select(row => "#" + row.OrderIndex))}). "
                            + "번역문을 채우거나 다시 저장하세요.";
        }

        return new PendingEdits(true, keptEmptied.Count, savedEmpty, rewriteFailed);
    }

    private bool TryGetOwningDb(StringEntryViewModel entry, out ProjectDb db)
    {
        if (_projectState.Db is { } current && _projectState.TryGetById(entry.Id, out var owned) && ReferenceEquals(owned, entry))
        {
            db = current;
            return true;
        }

        db = null!;
        return false;
    }
}
