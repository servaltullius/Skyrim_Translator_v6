using XTranslatorAi.App.Services;

namespace XTranslatorAi.Tests;

public sealed class WindowPlacementTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "window-placement-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // Work areas in WPF units: 2560×1440 and 1920×1080 at 125%, 1920×1080 at 150%, 1366×768, and 1366×768 at 125%.
    [Theory]
    [InlineData(2048, 1104)]
    [InlineData(1536, 816)]
    [InlineData(1280, 672)]
    [InlineData(1366, 728)]
    [InlineData(1093, 582)]
    [InlineData(800, 500)]
    public void FirstStart_OpensWhollyInsideTheScreen_InItsMiddle(double width, double height)
    {
        var area = new WindowBounds(0, 0, width, height);

        var placed = WindowPlacer.Fit(null, area);

        AssertInside(placed, area);
        Assert.Equal(Math.Min(1400, width), placed.Width);
        Assert.Equal(Math.Min(900, height), placed.Height);
        Assert.Equal(width - placed.Width - placed.Left, placed.Left, 3);
        Assert.Equal(height - placed.Height - placed.Top, placed.Top, 3);
    }

    // A taskbar at the top, or a screen beside another at 125% or 150%, starts at a fraction. The room left for a window
    // as large as the screen then came out a rounding error below nothing, and the start ended in an error.
    [Theory]
    [InlineData(0, 38.4, 1536, 825.6)]
    [InlineData(1366 / 1.5, 0, 1920 / 1.5, 1032 / 1.5)]
    [InlineData(-1920 / 1.25, 48 / 1.25, 1920 / 1.25, 1032 / 1.25)]
    public void AScreenStartingAtAFraction_IsFilledWithoutAnError(double left, double top, double width, double height)
    {
        var area = new WindowBounds(left, top, width, height);
        foreach (var kept in new WindowBounds?[] { null, new WindowBounds(5000, 3000, 3840, 2000), new WindowBounds(-9000, -9000, width, height) })
        {
            var placed = WindowPlacer.Fit(kept, area);
            Assert.InRange(placed.Left, left - 0.001, left + width - placed.Width + 0.001);
            Assert.InRange(placed.Top, top - 0.001, top + height - placed.Height + 0.001);
        }
    }

    [Fact]
    public void KeptPlace_ComesBackAsItWas_WhereItStillFits()
    {
        var kept = new WindowBounds(-1500, 40, 1200, 800);

        Assert.Equal(kept, WindowPlacer.Fit(kept, new WindowBounds(-1920, 0, 1920, 1040)));
    }

    [Theory]
    [InlineData(-1500, 40, 1200, 800)] // on a screen that is gone
    [InlineData(1700, 900, 1200, 800)] // partly past the right and lower edge
    [InlineData(100, -300, 1200, 800)] // the title bar above the screen
    [InlineData(0, 0, 3840, 2000)] // from a larger screen
    public void KeptPlace_IsMovedInside_WhereItNoLongerFits(double left, double top, double width, double height)
    {
        var area = new WindowBounds(0, 0, 1536, 816);

        AssertInside(WindowPlacer.Fit(new WindowBounds(left, top, width, height), area), area);
    }

    [Fact]
    public void Store_KeepsThePlace_AndTakesAnUnusableFileAsNone()
    {
        var path = Path.Combine(_root, "deep", "window.json");
        var store = new WindowPlacementStore(path);
        Assert.Null(store.Load());

        var placement = new WindowPlacement(12.5, -8, 1300, 760, Maximized: true);
        store.Save(placement);
        Assert.Equal(placement, new WindowPlacementStore(path).Load());

        // A window closed before it was shown has no size; the place kept before stays.
        store.Save(new WindowPlacement(double.NaN, double.NaN, 0, 0, false));
        Assert.Equal(placement, store.Load());

        foreach (var broken in new[] { "", "{", "null", "[]", "{\"Width\":0,\"Height\":0}" })
        {
            File.WriteAllText(path, broken);
            Assert.Null(store.Load());
        }
    }

    private static void AssertInside(WindowBounds window, WindowBounds area)
    {
        Assert.True(window.Left >= area.Left && window.Top >= area.Top, window.ToString());
        Assert.True(window.Left + window.Width <= area.Left + area.Width, window.ToString());
        Assert.True(window.Top + window.Height <= area.Top + area.Height, window.ToString());
    }
}
