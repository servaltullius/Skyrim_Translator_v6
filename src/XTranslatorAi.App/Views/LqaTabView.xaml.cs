using System;
using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using XTranslatorAi.App.ViewModels.Tabs;

namespace XTranslatorAi.App.Views;

public partial class LqaTabView : UserControl
{
    public LqaTabView()
    {
        InitializeComponent();
        LqaIssuesList.SelectionChanged += (_, _) => ShowOpenIssue();
        LqaIssuesList.PreviewKeyDown += OnListKeyDown;
        RowCopy.Attach(LqaIssuesList, _ => LqaIssuesList.SelectedItems, () => (DataContext as LqaTabViewModel)?.Editor);
        // Sorted or filtered anew, the list starts at its top; the open result is brought back into sight.
        ((INotifyCollectionChanged)LqaIssuesList.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ShowOpenIssue));
        };
    }

    // The result the keyboard moved to; one clicked on is in sight already.
    private void ShowOpenIssue()
    {
        if (LqaIssuesList.SelectedItems.Count == 1) LqaIssuesList.ScrollIntoView(LqaIssuesList.SelectedItem);
    }

    /// <summary>Ctrl+F from the window: focus the search box and select its text.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || LqaIssuesList.SelectedItem == null) return;
        Editor.FocusTranslation();
        e.Handled = true;
    }
}
