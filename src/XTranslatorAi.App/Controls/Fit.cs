using System.Windows;

namespace XTranslatorAi.App.Controls;

/// <summary>
/// Tells everything inside an element whether the element is narrower or lower than it says it needs, so styles can put
/// the less important parts away: <c>c:Fit.NarrowBelow="420"</c> on the list, a trigger on <c>c:Fit.IsNarrow</c> in its rows.
/// </summary>
public static class Fit
{
    public static readonly DependencyProperty NarrowBelowProperty = DependencyProperty.RegisterAttached(
        "NarrowBelow", typeof(double), typeof(Fit), new PropertyMetadata(0d, OnLimitChanged));

    public static readonly DependencyProperty ShortBelowProperty = DependencyProperty.RegisterAttached(
        "ShortBelow", typeof(double), typeof(Fit), new PropertyMetadata(0d, OnLimitChanged));

    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.RegisterAttached(
        "IsNarrow", typeof(bool), typeof(Fit), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty IsShortProperty = DependencyProperty.RegisterAttached(
        "IsShort", typeof(bool), typeof(Fit), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static double GetNarrowBelow(DependencyObject element) => (double)element.GetValue(NarrowBelowProperty);

    public static void SetNarrowBelow(DependencyObject element, double value) => element.SetValue(NarrowBelowProperty, value);

    public static double GetShortBelow(DependencyObject element) => (double)element.GetValue(ShortBelowProperty);

    public static void SetShortBelow(DependencyObject element, double value) => element.SetValue(ShortBelowProperty, value);

    public static bool GetIsNarrow(DependencyObject element) => (bool)element.GetValue(IsNarrowProperty);

    public static void SetIsNarrow(DependencyObject element, bool value) => element.SetValue(IsNarrowProperty, value);

    public static bool GetIsShort(DependencyObject element) => (bool)element.GetValue(IsShortProperty);

    public static void SetIsShort(DependencyObject element, bool value) => element.SetValue(IsShortProperty, value);

    private static void OnLimitChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement watched) return;
        watched.SizeChanged -= OnSizeChanged;
        watched.SizeChanged += OnSizeChanged;
        Apply(watched);
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => Apply((FrameworkElement)sender);

    private static void Apply(FrameworkElement element)
    {
        // Not laid out yet: nothing is known about its size.
        if (element.ActualWidth <= 0) return;
        if (GetNarrowBelow(element) is > 0 and var width) SetIsNarrow(element, element.ActualWidth < width);
        if (GetShortBelow(element) is > 0 and var height) SetIsShort(element, element.ActualHeight < height);
    }
}
