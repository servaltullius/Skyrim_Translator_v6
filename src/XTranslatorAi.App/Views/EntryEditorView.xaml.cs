using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using XTranslatorAi.App.Controls;
using XTranslatorAi.App.ViewModels;
using XTranslatorAi.App.ViewModels.Tabs;

namespace XTranslatorAi.App.Views;

public partial class EntryEditorView : UserControl
{
    private bool _isShort;
    private bool _fittingTerms;

    // As the user left them where there is room.
    private bool _termsOpen = true;

    public EntryEditorView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => FitTo(e.NewSize.Height);
        Terms.Expanded += (_, _) => KeepTermsChoice();
        Terms.Collapsed += (_, _) => KeepTermsChoice();
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
        RowCopy.Attach(TermList, from => from is FrameworkElement { DataContext: GlossaryLookupResultViewModel term } ? new[] { term } : Array.Empty<object>(),
            () => DataContext as EntryEditorViewModel);
    }

    public void FocusTranslation() => DestBox.Focus();

    /// <summary>
    /// Shares the height out among the parts; the translation takes what they leave. <paramref name="part"/> finds one by its
    /// name in the markup.
    /// </summary>
    internal static void Share(double height, bool isShort, Func<string, object> part)
    {
        var source = (FrameworkElement)part(nameof(SourceArea));
        var termsOpen = ((Expander)part(nameof(Terms))).IsExpanded;
        // A smaller part of a low window: what the buttons and headings take does not shrink with it.
        source.MaxHeight = height * Math.Clamp((height - 120) / 1000, 0.16, 0.34);
        // There, opened terms get what the buttons and a line of the translation leave: one term at the least.
        ((FrameworkElement)part(nameof(TermList))).MaxHeight = isShort ? Math.Clamp(height - WithoutTerms, OneTerm, 96) : height * 0.26;
        // The key asked for over the smallest window leaves no room for the two headings.
        var isTight = height < (termsOpen ? WithoutTerms + OneTerm : WithSource);
        Show(source, !(isShort && termsOpen));
        Show((FrameworkElement)part(nameof(SourceLabel)), !(isShort && termsOpen) && !isTight);
        Show((FrameworkElement)part(nameof(DestLabel)), !isTight);
    }

    // What a low editor takes with one line of the translation: beside opened terms, and with the original over it.
    private const double WithoutTerms = 182;
    private const double WithSource = 250;
    private const double OneTerm = 32;

    private static void Show(UIElement part, bool isShown) => part.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;

    private void ShareHeight() => Share(ActualHeight, _isShort, FindName);

    private void FitTo(double height)
    {
        var isShort = height < Fit.GetShortBelow(this);
        if (isShort != _isShort)
        {
            _isShort = isShort;
            _fittingTerms = true;
            Terms.IsExpanded = !isShort && _termsOpen;
            _fittingTerms = false;
        }

        ShareHeight();
    }

    private void KeepTermsChoice()
    {
        if (_fittingTerms) return;
        if (!_isShort) _termsOpen = Terms.IsExpanded;
        ShareHeight();
    }

    // A term goes in where the caret is, or over what is selected.
    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { DataContext: GlossaryLookupResultViewModel term } || DestBox.IsReadOnly) return;
        DestBox.SelectedText = term.TargetTerm;
        DestBox.Select(DestBox.SelectionStart + DestBox.SelectionLength, 0);
        DestBox.Focus();
    }
}
