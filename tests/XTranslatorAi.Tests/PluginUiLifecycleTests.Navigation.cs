using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Models;

namespace XTranslatorAi.Tests;

/// <summary>Keyboard review: Ctrl+Enter saves and moves on, F8/Shift+F8 jump between pending and failed rows.</summary>
public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task NextAndPreviousUnfinished_SkipFinishedRows_AndSaveAndNextMovesOn()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Sword", "Glass Sword");
            rows[1].Status = StringEntryStatus.Done;
            rows[2].Status = StringEntryStatus.Edited;
            rows[3].Status = StringEntryStatus.Error;
            fixture.Vm.SelectedEntry = rows[0];

            fixture.Vm.NextUnfinishedCommand.Execute(null);
            Assert.Same(rows[3], fixture.Vm.SelectedEntry);

            fixture.Vm.NextUnfinishedCommand.Execute(null);
            Assert.Same(rows[3], fixture.Vm.SelectedEntry);
            Assert.StartsWith("아래쪽에", fixture.Vm.StatusMessage);

            fixture.Vm.PreviousUnfinishedCommand.Execute(null);
            Assert.Same(rows[0], fixture.Vm.SelectedEntry);

            rows[0].EditableDestText = "철검";
            await fixture.Vm.SaveAndNextCommand.ExecuteAsync(null);
            Assert.Same(rows[1], fixture.Vm.SelectedEntry);
            await LeftRowCommits(fixture.Vm);
            var saved = await fixture.State.Db!.GetStringsAsync(10, 0, CancellationToken.None);
            Assert.Equal("철검", saved[0].DestText);
        });

    [Fact]
    public Task SaveAndNext_StaysOnARowThatWasNotSaved_AndLeavesOneThatWas()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadTranslatedRowsAsync(fixture, ("Iron Sword", "철검"), ("Iron Axe", "철도끼"), ("Iron Bow", "철활"));
            vm.SelectedEntry = rows[0];
            rows[0].EditableDestText = "";
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Cancel);

            await vm.SaveAndNextCommand.ExecuteAsync(null);
            Assert.Same(rows[0], vm.SelectedEntry);
            Assert.True(rows[0].HasUnsavedDestEdit);

            // The save takes the row out of a list of such rows; the one after it is next all the same.
            vm.EntryStateFilter = State(vm, "완료");
            rows[0].EditableDestText = "강철검";
            await vm.SaveAndNextCommand.ExecuteAsync(null);
            Assert.Same(rows[1], vm.SelectedEntry);
            Assert.Equal(new[] { rows[1], rows[2] }, VisibleRows(vm));
            Assert.Equal("강철검", (await fixture.State.Db!.GetStringsAsync(10, 0, CancellationToken.None))[0].DestText);
        });
}

public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task SearchShowsHowManyRowsAreVisible()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Bow");
            fixture.Vm.SelectedEntry = null;
            Assert.Equal("전체 3행", fixture.Vm.VisibleEntrySummary);

            fixture.Vm.EntryFilterText = "Sword";
            Assert.Equal("표시 2 / 전체 3행", fixture.Vm.VisibleEntrySummary);
        });

    // The strings tab binds on its own view model, which did not have these: the count beside the search box and the
    // editor's tooltip were never shown in the window.
    [Fact]
    public Task StringsTab_ShowsTheRowCountAndTheEditorTooltip()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Bow");
            var count = new System.Windows.Controls.TextBlock { DataContext = fixture.Vm.StringsTab };
            count.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new System.Windows.Data.Binding("VisibleEntrySummary") { Mode = System.Windows.Data.BindingMode.OneWay });
            var editor = new System.Windows.Controls.TextBox { DataContext = fixture.Vm.StringsTab.Editor };
            editor.SetBinding(System.Windows.FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("DestEditorToolTip"));

            fixture.Vm.EntryFilterText = "Sword";

            Assert.Equal("표시 2 / 전체 3행", count.Text);
            Assert.Contains("Ctrl+S", (string)editor.ToolTip);
            fixture.Vm.IsTranslating = true;
            Assert.Contains("번역 중에는", (string)editor.ToolTip);
            fixture.Vm.IsTranslating = false;
        });
}

public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task SearchingANumber_FindsThatRowAndTextsWithTheNumber_NotLongerRowNumbers()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var sources = Enumerable.Range(0, 16).Select(i => i == 3 ? "Deals 15 damage" : $"Item {(char)('A' + i)}").ToArray();
            var rows = await LoadXmlWorkspaceAsync(fixture, sources);
            fixture.Vm.SelectedEntry = null;

            fixture.Vm.EntryFilterText = "15";

            // The text containing 15, row #15 and the row whose Id is 15 (#14); not #1, #10-#13 by digits alone.
            Assert.Equal(new[] { rows[3], rows[14], rows[15] }, VisibleRows(fixture.Vm));
        });
}
