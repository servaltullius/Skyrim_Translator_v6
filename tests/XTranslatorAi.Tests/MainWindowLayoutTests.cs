using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using XTranslatorAi.App.Controls;
using XTranslatorAi.App.ViewModels;
using XTranslatorAi.App.Views;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Text;

namespace XTranslatorAi.Tests;

/// <summary>
/// The window's own XAML laid out at the sizes it can have, without showing a window. The translate buttons wrapped
/// below 1,340 and had no width at all below 1,140, which no test noticed.
/// </summary>
public sealed class MainWindowLayoutTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    // What the frame and the title bar take around the client area on Windows 10 and 11.
    private const double WindowFrame = 16;
    private const double WindowCaption = 40;

    private const string Translation = "번역";
    private const string Quality = "품질 검사";

    public static TheoryData<double, bool> Widths
    {
        get
        {
            var data = new TheoryData<double, bool>();
            foreach (var width in new double[] { 0, 1024, 1093, 1140, 1240, 1366, 1536, 1920, 2560 })
            {
                data.Add(width, false);
                data.Add(width, true);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Widths))]
    public Task Header_ShowsEveryButtonWhole_InOneLine(double windowWidth, bool translating)
        => RunOnSta(() =>
        {
            var root = LayWindow(new WindowData { IsTranslating = translating }, page: null, windowWidth);
            var toolbar = Named<DockPanel>(root, "Toolbar");

            var buttons = Shown<Button>(toolbar).ToList();
            var names = buttons.Select(b => AutomationProperties.GetName(b) is { Length: > 0 } name ? name : (string)b.Content);
            Assert.Equal(translating ? new[] { "파일 열기", "파일 저장", "일시정지", "중지" } : new[] { "파일 열기", "파일 저장", "번역 시작" }, names);
            var model = Assert.Single(Shown<ComboBox>(toolbar));
            AssertWholeInside(buttons.Append<FrameworkElement>(model), root);
            Assert.All(buttons, b => Assert.Equal(Top(buttons[0], root), Top(b, root), 1));
            Assert.True(model.ActualWidth >= 140, $"{windowWidth}: {model.ActualWidth}");
            // The file's name gives way to the buttons, and still says which file it is.
            var title = Shown<TextBlock>(toolbar).Single(text => text.Text == WindowData.FileName);
            Assert.True(title.ActualWidth >= 150, $"{windowWidth}: 파일 이름 {title.ActualWidth:0}");
        });

    [Fact]
    public Task Rail_ShowsEveryPageAndTheGame_InTheSmallestWindow()
        => RunOnSta(() =>
        {
            var root = LayWindow(new WindowData(), page: null);

            var items = Find<TabItem>(root).ToList();
            Assert.Equal(10, items.Count);
            Assert.Equal((Translation, "설정"), ((string)items[0].Header, (string)items[^1].Header));
            AssertWholeInside(items, root);
            Assert.Equal(0, Find<ScrollViewer>(Find<TabControl>(root).Single()).First().ScrollableHeight);
            var game = Find<ComboBox>(root).Single(box => AutomationProperties.GetName(box) == "게임 시리즈");
            Assert.True(Top(game, root) >= Top(items[^1], root) + items[^1].ActualHeight, "게임 선택이 화면 이름을 가립니다.");
            Assert.True(Top(game, root) + game.ActualHeight <= root.ActualHeight);
            // The game's name, not the text of the record it is in; the other text is the arrow.
            Assert.Equal("Elder Scrolls", Assert.Single(Shown<TextBlock>(game), text => text.Text.Length > 1).Text);
            // The page and the header stand beside the rail, not under it.
            Assert.Equal(items[0].TransformToAncestor(root).Transform(new Point(items[0].ActualWidth, 0)).X, Left(Named<Border>(root, "Header"), root), 1);
        });

    /// <summary>The pages' own grid lies over the header, the game and the status line, and must let the mouse through to them.</summary>
    [Theory]
    [InlineData(Translation)]
    [InlineData("설정")]
    public Task EveryPart_TakesTheMouse_WhateverLiesOverIt(string page)
        => RunOnSta(() =>
        {
            var root = LayWindow(new WindowData(), page);
            var parts = Shown<Control>(Named<DockPanel>(root, "Toolbar")).Where(part => part is Button or ComboBox)
                .Append(Find<ComboBox>(root).Single(box => AutomationProperties.GetName(box) == "게임 시리즈"))
                .ToList();
            Assert.Equal(5, parts.Count);
            Assert.All(parts, part =>
            {
                var hit = VisualTreeHelper.HitTest(root, part.TransformToAncestor(root).Transform(new Point(part.ActualWidth / 2, part.ActualHeight / 2)))?.VisualHit;
                Assert.True(hit != null && part.IsAncestorOf(hit), $"{AutomationProperties.GetName(part)} {(part as ContentControl)?.Content}: {hit}");
            });
        });

    [Fact]
    public Task Tab_GoesThroughALineAsItStands_FromLeftToRight()
        => RunOnSta(() =>
        {
            foreach (var page in new[] { Translation, Quality, "프로젝트 용어집", "시리즈 TM", "프로젝트 문맥", "모델 비교", "API 기록" })
            {
                var root = LayWindow(new WindowData(), page, windowWidth: 1400, windowHeight: 900);
                var lines = Find<XTranslatorAi.App.Controls.Bar>(root).Where(line => line.ActualWidth > 0).ToList();
                Assert.NotEmpty(lines);
                Assert.All(lines, line =>
                {
                    var order = line.Children.Cast<FrameworkElement>().Where(part => part.IsArrangeValid && part.ActualWidth > 0)
                        .OrderBy(System.Windows.Input.KeyboardNavigation.GetTabIndex).Select(part => Left(part, root)).ToList();
                    Assert.Equal(order.Order(), order);
                });
            }
        });

    [Theory]
    [InlineData(Translation, "", false, 60)]
    [InlineData(Translation, "저장함", false, 34)]
    [InlineData(Translation, "새 판", false, 60)]
    [InlineData(Translation, "키", false, 34)]
    [InlineData(Translation, "", true, 34)]
    [InlineData(Translation, "저장함", true, 34)]
    [InlineData(Translation, "키", true, 34)]
    [InlineData(Quality, "", false, 40)]
    [InlineData(Quality, "저장함", false, 34)]
    [InlineData(Quality, "새 판", false, 40)]
    [InlineData(Quality, "새 판", true, 34)]
    [InlineData(Quality, "키", false, 34)]
    [InlineData(Quality, "", true, 34)]
    [InlineData(Quality, "키", true, 34)]
    public Task Editor_KeepsRoomToTypeAndToRead_InTheSmallestWindow(string page, string panel, bool termsOpen, double typing)
        => RunOnSta(() =>
        {
            var data = new WindowData
            {
                NewRelease = new ReleaseData(IsNoticeOpen: panel == "새 판"),
                SavedFilePath = panel == "저장함" ? @"C:\" + new string('가', 230) + @"\Test.esp" : null,
                ApiKeyEntry = new { IsOpen = panel == "키", CanSaveUnchecked = false, CanType = true, ConfirmText = "확인하고 저장", Reason = "번역하려면 Google API 키가 필요합니다.", Problem = "" },
            };
            data.SelectedEntry.SourceText = string.Join(" ", Enumerable.Repeat("I used to be an adventurer like you.", 30));
            var root = LayWindow(data, page);
            FitEditor(root, termsOpen);

            var terms = (ItemsControl)root.FindName("TermList");
            var inEditor = $"편집 칸 {Editor(root).ActualHeight:0}, 용어 {terms.ActualHeight:0}";
            Assert.Equal(termsOpen, Shown<Button>(root).Any(button => button.DataContext is GlossaryLookupResultViewModel));
            // The terms end inside the editor, not under its lower edge.
            if (termsOpen)
            {
                var end = Top(Editor(root), root) + Editor(root).ActualHeight;
                Assert.True(terms.ActualHeight >= 30 && Top(terms, root) + terms.ActualHeight <= end + 0.5, $"{inEditor}, 용어 끝 {Top(terms, root) + terms.ActualHeight:0}, 편집 칸 끝 {end:0}");
                var lookup = Find<TextBox>(root).Single(found => BindingPath(found, TextBox.TextProperty) == "GlossaryLookupText");
                Assert.True(lookup.ActualWidth >= 120 && Top(lookup, root) + lookup.ActualHeight <= Top(terms, root) + 0.5, $"찾기 칸 {lookup.ActualWidth:0}");
                var heading = Shown<TextBlock>((Expander)root.FindName("Terms")).First(text => text.Inlines.Count > 1);
                Assert.True(Left(heading, root) + heading.ActualWidth <= Left(lookup, root), $"제목 끝 {Left(heading, root) + heading.ActualWidth:0}, 찾기 칸 {Left(lookup, root):0}");
            }

            var box = Find<TextBox>(root).Single(found => BindingPath(found, TextBox.TextProperty) == "SelectedEntry.EditableDestText");
            var source = Shown<ScrollViewer>(root).SingleOrDefault(found => found.Name == "SourceArea");
            Assert.Equal(termsOpen, source == null);
            if (source != null) Assert.True(source.ActualHeight >= 28, $"원문 {source.ActualHeight:0}, {inEditor}");
            Assert.True(box.ActualHeight >= typing, $"번역문 칸 높이 {box.ActualHeight:0}, {inEditor}");
            var buttons = Shown<Button>(root).Where(b => b.Content is "저장하고 다음" or "저장" or "다시 번역").ToList();
            Assert.Equal(3, buttons.Count);
            AssertWholeInside(buttons, root);
            Assert.All(buttons, b => Assert.True(Top(b, root) + b.ActualHeight <= root.ActualHeight - 30, $"{b.Content} {Top(b, root):0}"));
            var list = Find<ListBox>(root).Single(found => found.Name is "EntriesList" or "LqaIssuesList");
            Assert.True(list.ActualHeight >= (panel == "키" ? 120 : 190) && list.ActualWidth >= 320, $"목록 {list.ActualWidth:0}x{list.ActualHeight:0}");
        });

    private static UserControl Editor(DependencyObject root) => Find<UserControl>(root).Single(view => Fit.GetShortBelow(view) > 0 && view.FindName("DestBox") != null);

    /// <summary>What EntryEditorView does as its height changes; its markup is laid out here without it.</summary>
    private static void FitEditor(UserControl root, bool termsOpen)
    {
        ((Expander)root.FindName("Terms")).IsExpanded = termsOpen;
        var height = Editor(root).ActualHeight;
        EntryEditorView.Share(height, height < Fit.GetShortBelow(Editor(root)), root.FindName);
        root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        root.UpdateLayout();
    }

    /// <summary>What an issue says is told in the list only; a column of 240 cut it for four issues in five.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1400)]
    public Task QualityList_ShowsWhatAnIssueSaysToItsEnd(double windowWidth)
        => RunOnSta(() =>
        {
            var messages = new[]
            {
                "용어 누락: Vampire => 흡혈귀",
                "이 플러그인 대사 대부분과 말투가 다릅니다(다른 화자일 수 있음): 대부분 반말, 이 대사 합니다체",
                "룬 문자 글꼴($DaedricFont 등) 안의 글이 원문과 다릅니다. 이 글꼴은 영어 글자를 데이드릭 문자처럼 보여 주고 한글이 없어 네모·빈 칸으로 보입니다. 원문 그대로 두세요(후처리 재적용·내보내기가 되돌립니다).",
                "번역되지 않은 영문이 남아 있습니다: '" + new string('W', 200) + "'",
            };
            var data = new WindowData
            {
                LqaIssuesView = messages.Select((message, i) => new LqaIssueViewModel(i, 305650 + i, "DialogueTopicInfoExample01", "INFO:NAM1",
                    "Warn", i == 0 ? "glossary_missing" : "player_choice_tone_varies", message, "Iron Sword", "철검")).ToArray(),
            };
            var root = LayWindow(data, Quality, windowWidth, windowHeight: 1040);

            var list = Find<ListBox>(root).Single(found => found.Name == "LqaIssuesList");
            var rows = Find<ListBoxItem>(list).ToList();
            Assert.Equal(messages.Length, rows.Count);
            Assert.All(rows.Zip(messages), pair =>
            {
                // The kind's name is over it, and is not said twice.
                var text = Find<TextBlock>(pair.First).Single(found => found.Text == pair.Second.Replace("용어 누락: ", ""));
                var end = text.TransformToAncestor(pair.First).Transform(new Point(text.ActualWidth, text.ActualHeight));
                Assert.Equal((TextWrapping.Wrap, TextTrimming.None), (text.TextWrapping, text.TextTrimming));
                Assert.True(end.X <= list.ActualWidth && end.Y <= pair.First.ActualHeight, $"글 끝 {end.X:0},{end.Y:0}, 행 {list.ActualWidth:0}x{pair.First.ActualHeight:0}: {text.Text}");
            });
            Assert.Equal(0, Find<ScrollViewer>(list).First().ScrollableWidth);
        });

    /// <summary>No control of a page is cut off or reached by nothing at the smallest width.</summary>
    [Theory]
    [InlineData("프로젝트 용어집")]
    [InlineData("전체 용어집")]
    [InlineData("시리즈 TM")]
    [InlineData("프로젝트 문맥")]
    [InlineData("프롬프트")]
    [InlineData("모델 비교")]
    [InlineData("API 기록")]
    [InlineData("설정")]
    public Task Page_KeepsItsControlsInside_InTheSmallestWindow(string page)
        => RunOnSta(() =>
        {
            var root = LayWindow(new WindowData(), page);
            var content = Find<UserControl>(root).Single(found => Equals(found.Tag, page));

            // Its own words, not the rail's white ones: a page inherits from the TabItem it is in.
            Assert.Equal((Brushes.Black.Color, FontWeights.Normal), (((SolidColorBrush)content.Foreground).Color, content.FontWeight));
            // A table wider than the page scrolls; it does not squeeze its narrow columns to a sliver.
            Assert.All(Find<DataGrid>(content).SelectMany(grid => grid.Columns), column => Assert.True(column.ActualWidth >= 54, $"{column.Header} {column.ActualWidth:0}"));
            var controls = Shown<Control>(content).Where(c => c is ButtonBase or ComboBox or TextBox && c.TemplatedParent == null && !InsideTable(c)).ToList();
            Assert.True(controls.Count >= 2, $"{controls.Count}");
            AssertWholeInside(controls, root);
            Assert.All(Find<DataGrid>(content), table => Assert.True(table.ActualHeight >= 130, $"표 높이 {table.ActualHeight:0}"));
        });

    private static bool InsideTable(DependencyObject element)
    {
        for (var above = VisualTreeHelper.GetParent(element); above != null; above = VisualTreeHelper.GetParent(above))
        {
            if (above is DataGrid) return true;
        }

        return false;
    }

    private static string? BindingPath(DependencyObject target, DependencyProperty property)
        => System.Windows.Data.BindingOperations.GetBinding(target, property)?.Path.Path;

    // What the header's panels get in the smallest window: the rail and the margins off.
    private static double PanelWidth => SmallestWindow.Width - WindowFrame - 176 - 40;

    [Theory]
    [InlineData("확인하고 저장")]
    [InlineData("확인하고 이어서 번역")]
    public Task ApiKeyPanel_ShowsEveryButtonWhole_AtTheSmallestWidth(string confirm)
        => RunOnSta(() =>
        {
            var root = Lay(Source(Path.Combine("Views", "ApiKeyPanel.xaml")), PanelWidth, new
            {
                IsOpen = true, CanSaveUnchecked = true, CanType = true, ConfirmText = confirm, Reason = new string('가', 200), Problem = new string('나', 200),
            });

            var controls = Find<Button>(root).Cast<FrameworkElement>().Concat(Find<PasswordBox>(root)).ToList();
            Assert.Equal(5, controls.Count);
            AssertWholeInside(controls, root);
            Assert.True(controls.OfType<PasswordBox>().Single().ActualWidth >= 130);
        });

    [Fact]
    public Task SavedFilePanel_ShowsBothButtonsAndLeavesTheListItsRoom_AtTheSmallestWidth()
        => RunOnSta(() =>
        {
            UserControl Panel(string? path, bool keyAsked = false) => Lay(Source(Path.Combine("Views", "SavedFilePanel.xaml")), PanelWidth,
                new { SavedFilePath = path, ApiKeyEntry = new { IsOpen = keyAsked } });
            double TextHeight(UserControl panel) => Find<DockPanel>(panel).Single().Children.OfType<TextBlock>().Single().ActualHeight;

            var usual = Panel(@"D:\번역\Test.esp");
            var longest = @"C:\" + new string('가', 230) + @"\Test.esp";
            var root = Panel(longest);
            var buttons = Find<Button>(root).ToList();
            AssertWholeInside(buttons, root);
            Assert.Equal(new[] { "닫기", "폴더 열기" }, buttons.Select(b => AutomationProperties.GetName(b) is { Length: > 0 } name ? name : (string)b.Content).Order());
            // A long path takes a second line and no more; the tooltip has all of it.
            Assert.InRange(TextHeight(root), TextHeight(usual) * 1.8, TextHeight(usual) * 2.2);
            Assert.True(root.ActualHeight <= 46, $"{root.ActualHeight:0}");
            Assert.Equal(longest, Find<DockPanel>(root).Single().Children.OfType<TextBlock>().Single().ToolTip);

            Assert.DoesNotContain(Find<Button>(Panel(null)), button => button.ActualWidth > 0);
            Assert.DoesNotContain(Find<Button>(Panel(longest, keyAsked: true)), button => button.ActualWidth > 0);
        });

    private sealed record ReleaseData(bool IsNoticeOpen)
    {
        public bool HasFound => IsNoticeOpen;
        public string Badge => IsNoticeOpen ? "새 판" : "";
        public string Notice => "10.100.1000 판이 나왔습니다.";
        public string InstalledText => "지금은 10.100.999 판입니다.";
        public string Summary => Notice;
        public string KeepProblem => "";
        public bool ChecksAtStart { get; set; } = true;
    }

    [Fact]
    public Task NewReleasePanel_ShowsBothButtonsOnOneLine_AndWaitsForTheOtherPanels()
        => RunOnSta(() =>
        {
            UserControl Panel(bool isOpen = true, string? saved = null, bool keyAsked = false) => Lay(Source(Path.Combine("Views", "NewReleasePanel.xaml")), PanelWidth,
                new { NewRelease = new ReleaseData(isOpen), SavedFilePath = saved, ApiKeyEntry = new { IsOpen = keyAsked } });

            var root = Panel();
            var buttons = Shown<Button>(root).ToList();
            Assert.Equal(2, buttons.Count);
            AssertWholeInside(buttons, root);
            Assert.True(root.ActualHeight <= 40, $"{root.ActualHeight:0}");

            Assert.All(new[] { Panel(isOpen: false), Panel(saved: @"D:\Test.esp"), Panel(keyAsked: true) }, hidden => Assert.Empty(Shown<Button>(hidden)));
        });

    /// <summary>A line over the page takes its height from the list and the editor, which a low window has none to spare of.</summary>
    [Theory]
    [InlineData(true, 560, false)]
    [InlineData(true, 900, true)]
    [InlineData(false, 560, true)]
    public Task NewReleaseNotice_TakesNoHeightFromAnOpenFile_InALowWindow(bool isFileOpen, double windowHeight, bool isShown)
        => RunOnSta(() =>
        {
            UserControl Window(bool isNoticeOpen) => LayWindow(
                new WindowData { IsProjectLoaded = isFileOpen, NewRelease = new ReleaseData(isNoticeOpen) }, Translation, windowHeight: windowHeight);
            double HeaderHeight(UserControl root) => Named<Border>(root, "Header").ActualHeight;

            var root = Window(isNoticeOpen: true);
            Assert.Equal(isShown, Shown<Button>(root).Any(button => button.Content is "받으러 가기"));
            Assert.Equal(isShown, HeaderHeight(root) > HeaderHeight(Window(isNoticeOpen: false)));
            Assert.Contains(Shown<TextBlock>(root), text => text.Text == "새 판");
        });

    /// <summary>The rail's "새 판" leads to the settings page: the button is there without scrolling.</summary>
    [Fact]
    public Task SettingsPage_ShowsWhereToGetANewRelease_WithoutScrolling()
        => RunOnSta(() =>
        {
            var root = LayWindow(new WindowData { NewRelease = new ReleaseData(IsNoticeOpen: true) }, "설정");
            var settings = Find<UserControl>(root).Single(found => Equals(found.Tag, "설정"));
            var button = Shown<Button>(settings).Single(found => found.Content is "받으러 가기");
            Assert.True(Top(button, root) + button.ActualHeight <= root.ActualHeight - 30, $"{Top(button, root):0}");
            Assert.Contains(Shown<TextBlock>(root), text => text.Text == "새 판");
        });

    /// <summary>What the window and its pages bind to, as far as their layout depends on it.</summary>
    private sealed class WindowData
    {
        public const string FileName = "Unofficial Skyrim Special Edition Patch - Korean.esp";

        public WindowData()
        {
            SelectedEntry = new StringEntryViewModel(1, 12345) { Edid = "DialogueGuardGenericTopicInfo01", Rec = "INFO:NAM1", SourceText = "Iron Sword", DestText = "철검" };
            EntryStates = Counted(StateTones.CreateRowTallies(), 8421);
            LqaStates = Counted(StateTones.CreateIssueTallies(), 1438);
        }

        private static IReadOnlyList<Tally> Counted(IReadOnlyList<Tally> tallies, int each)
        {
            foreach (var tally in tallies) tally.Count = each;
            return tallies;
        }

        public string WorkTitle => FileName;
        public string WorkSummary => "67,390행 가운데 21,004행 완료(31%)";
        public string PendingText => "46,386행";
        public string PauseButtonText => "일시정지";
        public string StatusMessage => new('가', 300);
        public string LastCostEstimateSummary => new('나', 80);
        public bool IsTranslating { get; init; }
        public bool IsWorkspaceInteractive => true;
        public bool CanChangeFranchise => true;
        public bool IsProjectLoaded { get; init; } = true;
        public bool HasLqaIssues => true;
        public bool IsEntryFilterOn => false;
        public bool IsLqaFilterOn => false;
        public bool IsLookingUp => false;
        public bool IsFindingRowTerms => false;
        public GlossaryLookupResultViewModel[] RowTerms { get; } = Enumerable.Range(1, 9).Select(i => new GlossaryLookupResultViewModel(
            "전체", "지명", $"Whiterun {i}", $"화이트런 {i}", true, GlossaryMatchMode.WordBoundary, GlossaryForceMode.ForceToken, 10, "")).ToArray();
        public string? SavedFilePath { get; init; }
        public object ApiKeyEntry { get; init; } = new { IsOpen = false };
        public ReleaseData NewRelease { get; init; } = new(IsNoticeOpen: false);
        public string[] AvailableModels { get; } = { "gemini-3.8-flash-lite-preview-09-2026" };
        public string? SelectedModel { get; set; } = "gemini-3.8-flash-lite-preview-09-2026";
        public object[] FranchiseOptions { get; } = { new { DisplayName = "Elder Scrolls", Value = "TES" } };
        public object? SelectedFranchise { get; set; } = "TES";

        public IReadOnlyList<Tally> EntryStates { get; }
        public Tally? EntryStateFilter { get; set; }
        public StringEntryViewModel SelectedEntry { get; set; }
        public StringEntryViewModel[] EntriesView => [SelectedEntry];
        public IReadOnlyList<Tally> LqaStates { get; }
        public Tally? LqaStateFilter { get; set; }
        public LqaIssueViewModel[] LqaIssuesView { get; init; } = [];
        public LqaIssueViewModel? SelectedLqaIssue { get; set; } = new(1, 12345, "DialogueGuard", "INFO:NAM1", "Warn", "player_choice_tone_varies", new string('다', 200), "Iron Sword", "철검");

        // Every page and the editor bind to this same object.
        public WindowData StringsTab => this;
        public WindowData LqaTab => this;
        public WindowData Editor => this;
        public WindowData ProjectGlossaryTab => this;
        public WindowData GlobalGlossaryTab => this;
        public WindowData FranchiseTranslationMemoryTab => this;
        public WindowData ProjectContextTab => this;
        public WindowData PromptTab => this;
        public WindowData CompareTab => this;
        public WindowData ApiLogsTab => this;
    }

    private static XElement Source(string file) => XDocument.Load(Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XTranslatorAi.App", file))).Root!;

    private static Size SmallestWindow
    {
        get
        {
            var window = Source("MainWindow.xaml");
            return new Size((double)window.Attribute("MinWidth")!, (double)window.Attribute("MinHeight")!);
        }
    }

    /// <summary>All of the window with one page open (none: the pages' names alone). A width or height of 0 is the smallest it can have.</summary>
    private static UserControl LayWindow(WindowData data, string? page, double windowWidth = 0, double windowHeight = 0)
    {
        var window = Source("MainWindow.xaml");
        foreach (var tab in window.Descendants(Wpf + "TabItem").ToList())
        {
            var name = (string?)tab.Attribute("Header");
            if (name != page) tab.Elements().Remove();
            else tab.SetAttributeValue("IsSelected", "True");
            foreach (var view in tab.Elements().ToList()) view.SetAttributeValue("Tag", name);
        }

        Inline(window);
        var smallest = SmallestWindow;
        return Lay(window, Math.Max(windowWidth, smallest.Width) - WindowFrame, data, Math.Max(windowHeight, smallest.Height) - WindowCaption);
    }

    // The views are compiled into the app and look for its resources there; their markup in their place looks in this tree.
    private static void Inline(XElement element)
    {
        foreach (var use in element.Descendants().Where(e => e.Name.NamespaceName.EndsWith(".Views", StringComparison.Ordinal)).ToList())
        {
            var view = Source(Path.Combine("Views", use.Name.LocalName + ".xaml"));
            Inline(view);
            view.Attributes(X + "Class").Remove();
            view.Add(use.Attributes().Where(a => !a.IsNamespaceDeclaration && view.Attribute(a.Name) == null));
            use.ReplaceWith(view);
        }
    }

    /// <summary>Lays out what is in <paramref name="source"/>, a view or the window.</summary>
    private static UserControl Lay(XElement source, double width, object data, double? height = null)
    {
        var isWindow = source.Name == Wpf + "Window";
        var content = isWindow ? source.Element(Wpf + "Grid")! : source;
        // Loaded without the class behind it: no names to generate and no handlers to connect.
        content.DescendantsAndSelf().Attributes(X + "Class").Remove();
        content.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "PasswordChanged" or "DragOver" or "DragLeave" or "Drop" or "FileDrop.IsDropZone").Remove();

        var controls = Source(Path.Combine("Themes", "Controls.xaml"));
        var styles = Source(Path.Combine("Themes", "Tokens.xaml")).Elements()
            .Concat(controls.Elements().Where(e => e.Name != Wpf + "ResourceDictionary.MergedDictionaries"));
        var host = new XElement(Wpf + "UserControl",
            controls.Attributes().Concat(source.DescendantsAndSelf().Attributes()).Where(a => a.IsNamespaceDeclaration).DistinctBy(a => a.Name),
            new XElement(Wpf + "UserControl.Resources", styles),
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

    private static void AssertWholeInside(IEnumerable<FrameworkElement> controls, FrameworkElement root)
    {
        foreach (var control in controls)
        {
            var name = AutomationProperties.GetName(control) is { Length: > 0 } told ? told
                : (control as ContentControl)?.Content as string ?? (control as HeaderedContentControl)?.Header as string ?? control.GetType().Name;
            var left = Left(control, root);
            var needed = control.DesiredSize.Width - control.Margin.Left - control.Margin.Right;
            Assert.True(control.ActualWidth > 0 && control.ActualWidth + 0.5 >= needed, $"{name}: 너비 {control.ActualWidth:0}, 필요 {needed:0} (전체 {root.ActualWidth:0})");
            Assert.True(left >= 0 && left + control.ActualWidth <= root.ActualWidth + 0.5, $"{name}: {left:0}~{left + control.ActualWidth:0} (전체 {root.ActualWidth:0})");
        }
    }

    private static double Top(FrameworkElement control, Visual root) => control.TransformToAncestor(root).Transform(new Point()).Y;

    private static double Left(FrameworkElement control, Visual root) => control.TransformToAncestor(root).Transform(new Point()).X;

    private static T Named<T>(DependencyObject parent, string name) where T : FrameworkElement => Find<T>(parent).Single(found => found.Name == name);

    /// <summary>Without what is collapsed. An element outside a shown window is never "visible", so its own settings are asked.</summary>
    private static IEnumerable<T> Shown<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: not Visibility.Visible }) continue;
            if (child is T found) yield return found;
            foreach (var below in Shown<T>(child)) yield return below;
        }
    }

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
