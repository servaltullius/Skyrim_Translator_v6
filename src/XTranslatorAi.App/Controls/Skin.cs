using System.Windows;
using System.Windows.Media;

namespace XTranslatorAi.App.Controls;

/// <summary>What the styles of Themes/Controls.xaml take besides the controls' own properties.</summary>
public static class Skin
{
    public static readonly DependencyProperty HoverProperty = Register<Brush?>("Hover", null);
    public static readonly DependencyProperty PressedProperty = Register<Brush?>("Pressed", null);

    /// <summary>Shown in an empty text box: what to type there.</summary>
    public static readonly DependencyProperty PlaceholderProperty = Register("Placeholder", "");

    /// <summary>The name of the group a rail item starts.</summary>
    public static readonly DependencyProperty HeadingProperty = Register("Heading", "");

    /// <summary>At the end of a rail item: a count, or a word on what waits there.</summary>
    public static readonly DependencyProperty BadgeProperty = Register("Badge", "");

    /// <summary>The button is the next thing to do, and is drawn so.</summary>
    public static readonly DependencyProperty IsNextProperty = Register("IsNext", false);

    public static Brush? GetHover(DependencyObject element) => (Brush?)element.GetValue(HoverProperty);

    public static void SetHover(DependencyObject element, Brush? value) => element.SetValue(HoverProperty, value);

    public static Brush? GetPressed(DependencyObject element) => (Brush?)element.GetValue(PressedProperty);

    public static void SetPressed(DependencyObject element, Brush? value) => element.SetValue(PressedProperty, value);

    public static string GetPlaceholder(DependencyObject element) => (string)element.GetValue(PlaceholderProperty);

    public static void SetPlaceholder(DependencyObject element, string value) => element.SetValue(PlaceholderProperty, value);

    public static string GetHeading(DependencyObject element) => (string)element.GetValue(HeadingProperty);

    public static void SetHeading(DependencyObject element, string value) => element.SetValue(HeadingProperty, value);

    public static string GetBadge(DependencyObject element) => (string)element.GetValue(BadgeProperty);

    public static void SetBadge(DependencyObject element, string value) => element.SetValue(BadgeProperty, value);

    public static bool GetIsNext(DependencyObject element) => (bool)element.GetValue(IsNextProperty);

    public static void SetIsNext(DependencyObject element, bool value) => element.SetValue(IsNextProperty, value);

    private static DependencyProperty Register<T>(string name, T unset)
        => DependencyProperty.RegisterAttached(name, typeof(T), typeof(Skin), new FrameworkPropertyMetadata(unset));
}
