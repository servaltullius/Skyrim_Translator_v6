using System.ComponentModel;
using System.Windows.Input;
using XTranslatorAi.App;
using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.Tests;

/// <summary>
/// The review shortcuts reach the window even while a file is read or saved and the tabs are off. F8 then moved the
/// selection and Ctrl+S wrote over the progress line. An XML's save did not turn the tabs off at all: it reads the rows
/// 500 at a time, so an edit made meanwhile was in the file or not depending on the row.
/// </summary>
public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task ShortcutsDoNothing_WhileAnXmlIsSaved()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword");
            rows[0].EditableDestText = "철검";
            var output = Path.Combine(fixture.Root, "out.xml");
            fixture.Ui.SavePath = output;

            var pressed = PressShortcutsAt(fixture.Vm, "XML을 저장하는 중", typed: "늦은 수정");
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(new[] { "잠김" }, pressed);
            Assert.Same(rows[0], fixture.Vm.SelectedEntry);
            Assert.StartsWith("저장했습니다", fixture.Vm.StatusMessage);
            Assert.Contains("철검", await File.ReadAllTextAsync(output));
            await AssertShortcutsWorkAgainAsync(fixture);
        });

    [Fact]
    public Task AnXmlThatCannotBeSaved_LeavesTheWindowUsable()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword");
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "no such folder", "out.xml");

            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.StartsWith("XML 저장", fixture.Vm.StatusMessage);
            await AssertShortcutsWorkAgainAsync(fixture);
        });

    [Fact]
    public Task ShortcutsDoNothing_WhileAPluginIsSaved()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.SelectedEntry = null;
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "out");

            var pressed = PressShortcutsAt(fixture.Vm, "플러그인을 새 폴더에 저장");
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(new[] { "잠김" }, pressed);
            Assert.Null(fixture.Vm.SelectedEntry);
            Assert.StartsWith("플러그인 저장 완료", fixture.Vm.StatusMessage);
            await AssertShortcutsWorkAgainAsync(fixture);
        });

    [Fact]
    public Task ShortcutsDoNothing_WhileAnotherPluginIsRead()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.SelectedEntry = null;
            var other = Path.Combine(fixture.Root, "Other.esp");
            await File.WriteAllBytesAsync(other, PluginProjectIntegrationTests.CreateMinimalPlugin("Steel Sword"));
            fixture.Ui.OpenPath = other;

            var pressed = PressShortcutsAt(fixture.Vm, "플러그인을 읽고");
            await fixture.Vm.OpenFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(20));

            Assert.Equal(new[] { "잠김" }, pressed);
            Assert.Equal("Steel Sword", Assert.Single(fixture.Vm.Entries).SourceText);
            Assert.StartsWith("플러그인 읽기 완료", fixture.Vm.StatusMessage);
        });

    /// <summary>
    /// Presses every review shortcut as the window does (only where the command can run) once the status line starts with
    /// <paramref name="progress"/>, after typing into the selected row where the tabs are on. Tells what they met.
    /// </summary>
    private static List<string> PressShortcutsAt(MainViewModel vm, string progress, string? typed = null)
    {
        var met = new List<string>();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MainViewModel.StatusMessage) || !vm.StatusMessage.StartsWith(progress, StringComparison.Ordinal)) return;
            vm.PropertyChanged -= OnChanged;
            met.Add(vm.IsWorkspaceInteractive ? "열림" : "잠김");
            if (typed != null && vm.IsWorkspaceInteractive) vm.SelectedEntry!.EditableDestText = typed;
            Assert.True(MainWindow.TakeShortcut(vm, onIssues: false, Key.F, ModifierKeys.Control, () => met.Add("Ctrl+F")));
            foreach (var (name, command) in Shortcuts(vm))
            {
                if (!command.CanExecute(null)) continue;
                met.Add(name);
                command.Execute(null);
            }
        }

        vm.PropertyChanged += OnChanged;
        return met;
    }

    private static (string Name, ICommand Command)[] Shortcuts(MainViewModel vm) => new (string, ICommand)[]
    {
        ("Ctrl+S", vm.SaveSelectedDestCommand), ("Ctrl+Enter", vm.SaveAndNextCommand),
        ("F8", vm.NextUnfinishedCommand), ("Shift+F8", vm.PreviousUnfinishedCommand),
    };

    private static async Task AssertShortcutsWorkAgainAsync(Fixture fixture)
    {
        var vm = fixture.Vm;
        Assert.True(vm.IsWorkspaceInteractive);
        var searched = false;
        Assert.True(MainWindow.TakeShortcut(vm, onIssues: false, Key.F, ModifierKeys.Control, () => searched = true));
        Assert.True(searched);
        vm.SelectedEntry = vm.Entries[^1];
        Assert.All(Shortcuts(vm), shortcut => Assert.True(shortcut.Command.CanExecute(null), shortcut.Name));
        vm.SelectedEntry.EditableDestText = "다시 고침";
        await vm.SaveSelectedDestCommand.ExecuteAsync(null);
        Assert.Contains(await fixture.State.Db!.GetStringsAsync(10, 0, CancellationToken.None), row => row.DestText == "다시 고침");
    }
}
