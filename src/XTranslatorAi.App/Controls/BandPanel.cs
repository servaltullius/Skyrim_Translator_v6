using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace XTranslatorAi.App.Controls;

/// <summary>
/// Shares its width among its children by their weights: the state band over the rows. A child without weight takes no room,
/// and one with any is wide enough to be seen: six failed rows of 67,390 are what the user has to find.
/// </summary>
public sealed class BandPanel : Panel
{
    private const double Gap = 2;
    private const double SmallestPart = 5;

    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached(
        "Weight", typeof(double), typeof(BandPanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public static double GetWeight(DependencyObject element) => (double)element.GetValue(WeightProperty);

    public static void SetWeight(DependencyObject element, double value) => element.SetValue(WeightProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(availableSize);
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(0, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        var widths = Share(children.Select(GetWeight).ToArray(), finalSize.Width);
        var left = 0d;
        for (var i = 0; i < children.Count; i++)
        {
            children[i].Arrange(new Rect(left, 0, widths[i], finalSize.Height));
            if (widths[i] > 0) left += widths[i] + Gap;
        }

        return finalSize;
    }

    /// <summary>The width of each part; the parts and the gaps between them fill <paramref name="width"/>.</summary>
    internal static double[] Share(double[] weights, double width)
    {
        var widths = new double[weights.Length];
        var open = Enumerable.Range(0, weights.Length).Where(i => weights[i] > 0).ToList();
        if (open.Count == 0) return widths;

        var room = Math.Max(0, width - Gap * (open.Count - 1));
        // Too narrow for even the smallest parts: they share it evenly.
        var smallest = Math.Min(SmallestPart, room / open.Count);
        while (true)
        {
            var total = open.Sum(i => weights[i]);
            var tooSmall = open.Where(i => room * weights[i] / total < smallest).ToList();
            if (tooSmall.Count == 0)
            {
                foreach (var i in open) widths[i] = room * weights[i] / total;
                return widths;
            }

            // Those get the smallest width and the others share what is left, which may make another one too small.
            foreach (var i in tooSmall) widths[i] = smallest;
            room -= smallest * tooSmall.Count;
            open.RemoveAll(tooSmall.Contains);
            if (open.Count == 0) return widths;
        }
    }
}
