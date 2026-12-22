using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;

namespace XTranslatorAi.Tests;

/// <summary>
/// The window's own XAML laid out at the widths it can have, without showing a window. The translate buttons wrapped
/// below 1,340 and had no width at all below 1,140, which no test noticed.
/// </summary>
public sealed class MainWindowLayoutTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    // The frame around the client area; Windows 10 and 11 take 14 to 16.
    private const double WindowFrame = 16;

    public static TheoryData<double> Widths => new() { 0, 1024, 1093, 1140, 1240, 1366, 1536, 1920, 2560 };

    [Theory]
    [MemberData(nameof(Widths))]
    public Task Toolbar_ShowsEveryButtonWhole_InOneLine(double windowWidth)
        => RunOnSta(() =>
        {
            var window = Source("MainWindow.xaml");
            var width = CardWidth(window, windowWidth);
            var card = new XElement(Card(window, "0"));
            // The panels under the toolbar are laid out in tests of their own.
            card.Descendants().Where(e => e.Name.NamespaceName.EndsWith(".Views", StringComparison.Ordinal)).Remove();
            var root = Lay(card, width, new ToolbarData());

            var buttons = Find<Button>(root).ToList();
            Assert.Equal(new[] { "파일 열기", "파일 저장", "번역 시작", "일시정지", "중지" }, buttons.Select(b => (string)b.Content));
            var controls = buttons.Cast<FrameworkElement>().Concat(Find<ComboBox>(root)).ToList();
            Assert.Equal(7, controls.Count);
            AssertWholeInside(controls, root, width);
            Assert.All(buttons, b => Assert.Equal(Top(buttons[0], root), Top(b, root), 1));
            // The boxes may be narrower than their text, not unusable.
            Assert.All(controls.OfType<ComboBox>(), c => Assert.True(c.ActualWidth >= 90, $"{windowWidth}: {c.ActualWidth}"));
        });

    // What the smallest window leaves for the strings tab.
    private const double SmallestTabHeight = 350;

    [Fact]
    public Task StringsTab_KeepsRoomToTypeAndToRead_InTheSmallestWindow()
        => RunOnSta(() =>
        {
            var width = CardWidth(Source("MainWindow.xaml"), 0) - 30;
            var root = Lay(new XElement(Source(Path.Combine("Views", "StringsTabView.xaml"))), width, new object(), SmallestTabHeight);

            var editor = Find<TextBox>(root).Single(box => BindingPath(box, TextBox.TextProperty) == "SelectedEntry.EditableDestText");
            Assert.True(editor.ActualHeight >= 34, $"번역문 칸 높이 {editor.ActualHeight:0}");
            AssertWholeInside(Find<Button>(root).Where(b => (string)b.Content == "번역문 저장"), root, width);
            var grid = Find<DataGrid>(root).First();
            Assert.True(grid.ActualHeight >= 90, $"표 높이 {grid.ActualHeight:0}");
            var texts = grid.Columns.Where(c => (string)c.Header is "원문" or "번역문").ToList();
            Assert.Equal(2, texts.Count);
            Assert.All(texts, c => Assert.True(c.ActualWidth >= 140, $"{c.Header} {c.ActualWidth:0}"));
        });

    // What the saved file's panel takes from the tabs at its tallest, its margin included.
    private const double SavedFilePanelHeight = 56;

    [Theory]
    [InlineData("StringsTabView.xaml")]
    [InlineData("LqaTabView.xaml")]
    public Task Editor_KeepsRoomToType_UnderTheSavedFilePanel_InTheSmallestWindow(string view)
        => RunOnSta(() =>
        {
            var width = CardWidth(Source("MainWindow.xaml"), 0) - 30;
            var root = Lay(new XElement(Source(Path.Combine("Views", view))), width, new object(), SmallestTabHeight - SavedFilePanelHeight);

            var editor = Find<TextBox>(root).Single(box => BindingPath(box, TextBox.TextProperty) == "SelectedEntry.EditableDestText");
            Assert.True(editor.ActualHeight >= 34, $"번역문 칸 높이 {editor.ActualHeight:0}");
            Assert.True(Find<DataGrid>(root).First().ActualHeight >= 50, $"표 높이 {Find<DataGrid>(root).First().ActualHeight:0}");
        });

    private static string? BindingPath(DependencyObject target, DependencyProperty property)
        => System.Windows.Data.BindingOperations.GetBinding(target, property)?.Path.Path;

    [Fact]
    public Task Tabs_FitInOneLine_AtTheSmallestWidth()
        => RunOnSta(() =>
        {
            var window = Source("MainWindow.xaml");
            var width = CardWidth(window, 0);
            var tabs = new XElement(window.Descendants(Wpf + "TabControl").Single());
            foreach (var tab in tabs.Elements(Wpf + "TabItem")) tab.Elements().Remove();
            var root = Lay(tabs, width - 22, new { IsWorkspaceInteractive = true });

            var items = Find<TabItem>(root).ToList();
            Assert.Equal("설정·도구", items[^1].Header);
            AssertWholeInside(items, root, width - 22);
            // The selected tab may stand a pixel or two higher than the others.
            Assert.All(items, item => Assert.True(Math.Abs(Top(items[0], root) - Top(item, root)) < 5, (string)item.Header));
        });

    [Theory]
    [InlineData("확인하고 저장")]
    [InlineData("확인하고 이어서 번역")]
    public Task ApiKeyPanel_ShowsEveryButtonWhole_AtTheSmallestWidth(string confirm)
        => RunOnSta(() =>
        {
            var width = CardWidth(Source("MainWindow.xaml"), 0) - 22;
            var root = Lay(new XElement(Source(Path.Combine("Views", "ApiKeyPanel.xaml"))), width, new
            {
                IsOpen = true, CanSaveUnchecked = true, CanType = true, ConfirmText = confirm, Reason = new string('가', 200), Problem = new string('나', 200),
            });

            var controls = Find<Button>(root).Cast<FrameworkElement>().Concat(Find<PasswordBox>(root)).ToList();
            Assert.Equal(5, controls.Count);
            AssertWholeInside(controls, root, width);
            Assert.True(controls.OfType<PasswordBox>().Single().ActualWidth >= 130);
        });

    [Fact]
    public Task SavedFilePanel_ShowsBothButtonsAndLeavesTheListItsRoom_AtTheSmallestWidth()
        => RunOnSta(() =>
        {
            var width = CardWidth(Source("MainWindow.xaml"), 0) - 22;
            UserControl Panel(string? path, bool keyAsked = false) => Lay(new XElement(Source(Path.Combine("Views", "SavedFilePanel.xaml"))), width,
                new { SavedFilePath = path, ApiKeyEntry = new { IsOpen = keyAsked } });
            double TextHeight(UserControl panel) => Find<DockPanel>(panel).Single().Children.OfType<TextBlock>().Single().ActualHeight;

            var usual = Panel(@"D:\번역\Test.esp");
            var longest = @"C:\" + new string('가', 230) + @"\Test.esp";
            var root = Panel(longest);
            AssertWholeInside(Find<Button>(root), root, width);
            Assert.Equal(new[] { "닫기", "폴더 열기" }, Find<Button>(root).Select(button => (string)button.Content).Order());
            // A long path takes a second line and no more; the tooltip has all of it.
            Assert.InRange(TextHeight(root), TextHeight(usual) * 1.8, TextHeight(usual) * 2.2);
            Assert.True(root.ActualHeight <= 46, $"{root.ActualHeight:0}");
            Assert.Equal(longest, Find<DockPanel>(root).Single().Children.OfType<TextBlock>().Single().ToolTip);

            Assert.DoesNotContain(Find<Button>(Panel(null)), button => button.ActualWidth > 0);
            Assert.DoesNotContain(Find<Button>(Panel(longest, keyAsked: true)), button => button.ActualWidth > 0);
        });

    // The boxes write their choice back, which an anonymous type does not take.
    private sealed class ToolbarData
    {
        public string PauseButtonText => "일시정지";
        public bool IsWorkspaceInteractive => true;
        public string[] AvailableModels { get; } = { "gemini-3.8-flash-lite-preview-09-2026" };
        public string? SelectedModel { get; set; } = "gemini-3.8-flash-lite-preview-09-2026";
        public object? SelectedFranchise { get; set; }
    }

    private static XElement Source(string file) => XDocument.Load(Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XTranslatorAi.App", file))).Root!;

    private static XElement Card(XElement window, string row)
        => window.Elements(Wpf + "Grid").Elements(Wpf + "Border").Single(e => (string?)e.Attribute("Grid.Row") == row);

    /// <summary>The width a row of the window gets; 0 asks for the smallest window.</summary>
    private static double CardWidth(XElement window, double windowWidth)
    {
        var smallest = (double)window.Attribute("MinWidth")!;
        var margin = (double)window.Element(Wpf + "Grid")!.Attribute("Margin")!;
        return Math.Max(windowWidth, smallest) - WindowFrame - 2 * margin;
    }

    private static UserControl Lay(XElement content, double width, object data, double? height = null)
    {
        // Loaded without the class behind it: no names to generate and no handlers to connect.
        content.DescendantsAndSelf().Attributes(X + "Class").Remove();
        content.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "PasswordChanged" or "PreviewKeyDown" or "SelectionChanged").Remove();

        var app = Source("App.xaml");
        var host = new XElement(Wpf + "UserControl",
            app.Attributes().Where(a => a.IsNamespaceDeclaration),
            content.DescendantsAndSelf().Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.LocalName is not ("xmlns" or "x" or "local" or "conv")),
            new XElement(Wpf + "UserControl.Resources", app.Element(Wpf + "Application.Resources")!.Elements()),
            content);
        // The markup is compiled into the app's own assembly, which a reader outside it has to be told.
        var markup = Regex.Replace(host.ToString(SaveOptions.DisableFormatting), "\"(clr-namespace:XTranslatorAi\\.App[^\";]*)\"", "\"$1;assembly=TulliusTranslator\"");
        var root = (UserControl)XamlReader.Parse(markup);
        foreach (var setter in ((Style)root.Resources["XT.Window"]).Setters.OfType<Setter>()
                     .Where(s => s.Property.Name is "FontFamily" or "FontSize"))
        {
            root.SetValue(setter.Property == Control.FontSizeProperty ? Control.FontSizeProperty : Control.FontFamilyProperty, setter.Value);
        }

        root.DataContext = data;
        LayOut();
        // Bindings are applied by the dispatcher; the texts they bring change the widths.
        root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        LayOut();
        return root;

        void LayOut()
        {
            root.Measure(new Size(width, height ?? double.PositiveInfinity));
            root.Arrange(new Rect(0, 0, width, height ?? root.DesiredSize.Height));
            root.UpdateLayout();
        }
    }

    private static void AssertWholeInside(IEnumerable<FrameworkElement> controls, Visual root, double width)
    {
        foreach (var control in controls)
        {
            var name = (control as ContentControl)?.Content as string ?? (control as HeaderedContentControl)?.Header as string ?? control.GetType().Name;
            var left = control.TransformToAncestor(root).Transform(new Point()).X;
            var needed = control.DesiredSize.Width - control.Margin.Left - control.Margin.Right;
            Assert.True(control.ActualWidth > 0 && control.ActualWidth + 0.5 >= needed, $"{name}: 너비 {control.ActualWidth:0}, 필요 {needed:0} (전체 {width:0})");
            Assert.True(left >= 0 && left + control.ActualWidth <= width, $"{name}: {left:0}~{left + control.ActualWidth:0} (전체 {width:0})");
        }
    }

    private static double Top(FrameworkElement control, Visual root) => control.TransformToAncestor(root).Transform(new Point()).Y;

    private static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var below in Find<T>(child)) yield return below;
        }
    }

    private static Task RunOnSta(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { action(); completion.SetResult(); }
            catch (Exception ex) { completion.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return completion.Task.WaitAsync(TestEnvironment.UiTestLimit);
    }
}
