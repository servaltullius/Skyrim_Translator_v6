using System;
using System.Windows.Input;
using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.App;

public partial class MainWindow
{
    /// <summary>Review shortcuts on the two pages that edit; see MainViewModel.Navigation and MainViewModel.Lqa.List.</summary>
    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var onIssues = ReferenceEquals(MainTabs.SelectedContent, LqaView);
        if (DataContext is not MainViewModel vm || !onIssues && !ReferenceEquals(MainTabs.SelectedContent, StringsView))
        {
            return;
        }

        e.Handled = TakeShortcut(vm, onIssues, ShortcutKey(e.Key, e.SystemKey, e.ImeProcessedKey), Keyboard.Modifiers,
            onIssues ? LqaView.FocusSearch : StringsView.FocusSearch);
    }

    /// <summary>True when the key is a shortcut of the open page, whether or not it could be followed.</summary>
    internal static bool TakeShortcut(MainViewModel vm, bool onIssues, Key key, ModifierKeys modifiers, Action focusSearch)
    {
        // Before the check the page has neither the list nor the editor: the row open on the translation page would be saved unseen.
        if (onIssues && !vm.HasLqaIssues) return false;
        ICommand? command = (key, modifiers) switch
        {
            (Key.S, ModifierKeys.Control) => vm.SaveSelectedDestCommand,
            (Key.Enter, ModifierKeys.Control) => onIssues ? vm.SaveAndNextIssueCommand : vm.SaveAndNextCommand,
            (Key.F8, ModifierKeys.None) => onIssues ? vm.NextIssueCommand : vm.NextUnfinishedCommand,
            (Key.F8, ModifierKeys.Shift) => onIssues ? vm.PreviousIssueCommand : vm.PreviousUnfinishedCommand,
            _ => null,
        };

        if (key == Key.F && modifiers == ModifierKeys.Control)
        {
            // While a file is read or saved the pages are off, and what is selected in the search box stays as it is.
            if (vm.IsWorkspaceInteractive) focusSearch();
            return true;
        }

        if (command == null) return false;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        return true;
    }

    /// <summary>
    /// The key a shortcut is matched on. While a Korean syllable is still being composed, WPF reports the key as
    /// ImeProcessed and keeps the pressed key in ImeProcessedKey, so Ctrl+S or Ctrl+Enter typed right after a
    /// Korean word did nothing.
    /// </summary>
    internal static Key ShortcutKey(Key key, Key systemKey, Key imeProcessedKey)
        => key switch
        {
            Key.System => systemKey,
            Key.ImeProcessed => imeProcessedKey,
            _ => key,
        };
}
