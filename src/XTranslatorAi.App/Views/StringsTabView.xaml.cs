using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using XTranslatorAi.App.ViewModels.Tabs;

namespace XTranslatorAi.App.Views;

public partial class StringsTabView : UserControl
{
    public StringsTabView()
    {
        InitializeComponent();
        EntriesList.SelectionChanged += (_, _) => OnSelectionChanged();
        EntriesList.PreviewKeyDown += OnListKeyDown;
        RowCopy.Attach(EntriesList, _ => EntriesList.SelectedItems, () => (DataContext as StringsTabViewModel)?.Editor);
        // Sorted or filtered anew, the list starts at its top; the open row is brought back into sight.
        ((INotifyCollectionChanged)EntriesList.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ShowOpenRow));
        };
    }

    /// <summary>Ctrl+F from the window: focus the search box and select its text.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnSelectionChanged()
    {
        var count = EntriesList.SelectedItems.Count;
        SelectionBar.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        SelectionText.Text = $"{count:N0}행을 골랐습니다";
        ShowOpenRow();
    }

    // The row the keyboard or the editor's buttons moved to; one clicked on is in sight already.
    private void ShowOpenRow()
    {
        if (EntriesList.SelectedItems.Count == 1) EntriesList.ScrollIntoView(EntriesList.SelectedItem);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || EntriesList.SelectedItem == null) return;
        Editor.FocusTranslation();
        e.Handled = true;
    }
}
