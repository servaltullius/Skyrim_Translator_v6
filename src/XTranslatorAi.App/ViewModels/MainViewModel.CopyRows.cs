using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;

namespace XTranslatorAi.App.ViewModels;

/// <summary>A row Ctrl+C takes along, as a line of its columns with tabs between them.</summary>
public interface ICopiedRow
{
    string CopyText { get; }

    /// <summary>One line to a row: a text's own line breaks and tabs would tear it apart where it is pasted.</summary>
    static string Line(params object?[] cells)
        => string.Join('\t', cells.Select(cell => (cell?.ToString() ?? "").Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ')));
}

public partial class MainViewModel
{
    /// <summary>Copies the picked rows of a list in the order they are shown. The grids before the lists did it by themselves.</summary>
    [RelayCommand]
    private void CopyRows(IList? picked)
    {
        var rows = picked?.OfType<ICopiedRow>().ToHashSet<ICopiedRow>(ReferenceEqualityComparer.Instance);
        if (rows is not { Count: > 0 }) return;
        IEnumerable shown = rows.First() switch
        {
            StringEntryViewModel => EntriesView,
            LqaIssueViewModel => LqaIssuesView,
            _ => rows,
        };
        var text = string.Join("\r\n", shown.OfType<ICopiedRow>().Where(rows.Contains).Select(row => row.CopyText));
        StatusMessage = _uiInteractionService.TryCopyText(text)
            ? $"{rows.Count:N0}행을 복사했습니다."
            : "복사하지 못했습니다. 다른 프로그램이 클립보드를 쓰고 있습니다. 잠시 뒤에 다시 하세요.";
    }
}
