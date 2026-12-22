using System;
using System.Collections;
using System.Windows.Controls;
using System.Windows.Input;
using XTranslatorAi.App.ViewModels.Tabs;

namespace XTranslatorAi.App.Views;

/// <summary>Ctrl+C and the "복사" of a list's menu.</summary>
internal static class RowCopy
{
    /// <param name="rows">What to copy, from the element the command came to.</param>
    public static void Attach(ItemsControl list, Func<object, IList> rows, Func<EntryEditorViewModel?> editor)
        => list.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,
            (_, e) =>
            {
                editor()?.CopyRowsCommand.Execute(rows(e.OriginalSource));
                e.Handled = true;
            },
            (_, e) =>
            {
                e.CanExecute = rows(e.OriginalSource).Count > 0;
                e.Handled = true;
            }));
}
