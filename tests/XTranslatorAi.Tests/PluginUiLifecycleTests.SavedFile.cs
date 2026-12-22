using Microsoft.Data.Sqlite;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Models;

namespace XTranslatorAi.Tests;

/// <summary>After a save the window shows where the file went, with a button that opens the folder.</summary>
public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task ASavedPlugin_IsShownWithItsPlace_AndOpensInItsFolder()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await fixture.LoadPluginWorkspaceAsync();
            var vm = fixture.Vm;
            Assert.Null(vm.SavedFilePath);
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "번역본");

            await vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(Path.Combine(fixture.Root, "번역본", "Test.esp"), vm.SavedFilePath);
            Assert.True(File.Exists(vm.SavedFilePath));
            await vm.OpenSavedFolderCommand.ExecuteAsync(null);
            Assert.Equal(vm.SavedFilePath, Assert.Single(fixture.Ui.ShownFiles));
            // Opened once, it may be wanted again.
            Assert.NotNull(vm.SavedFilePath);

            vm.CloseSavedFileCommand.Execute(null);
            Assert.Null(vm.SavedFilePath);
        });

    [Fact]
    public Task ASavedXml_IsShownWithItsPlace_UntilTheNextSaveFails()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            var output = Path.Combine(fixture.Root, "out.xml");
            fixture.Ui.SavePath = output;
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(output, fixture.Vm.SavedFilePath);

            // A dialog closed without a choice saves nothing, and the file saved before is still there.
            fixture.Ui.SavePath = null;
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(output, fixture.Vm.SavedFilePath);

            fixture.Ui.SavePath = Path.Combine(fixture.Root, "no such folder", "out.xml");
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(fixture.Vm.SavedFilePath);
        });

    [Fact]
    public Task TheSavedFile_IsNoLongerShown_OnceTheWorkGoesOn()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGoogle());
            await fixture.LoadPluginWorkspaceAsync();
            var vm = fixture.Vm;
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "out");
            await vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(vm.SavedFilePath);

            await vm.StartTranslationCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(vm.SavedFilePath);

            await vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(vm.SavedFilePath);
            var other = Path.Combine(fixture.Root, "Other.esp");
            await File.WriteAllBytesAsync(other, PluginProjectIntegrationTests.CreateMinimalPlugin("Steel Sword"));
            fixture.Ui.OpenPath = other;
            await vm.OpenFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Null(vm.SavedFilePath);
        });

    [Theory]
    [InlineData("edit")]
    [InlineData("empty")]
    [InlineData("rewrite")]
    [InlineData("retranslate")]
    public Task TheSavedFile_IsNoLongerShown_OnceATranslationDiffersFromIt(string change)
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword");
            var vm = fixture.Vm;
            vm.SelectedEntry = rows[0];
            rows[0].EditableDestText = "철검";
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "out.xml");
            await vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(vm.SavedFilePath);

            // Looking at another row, or a tool that finds nothing to change, leaves the file as true as it was.
            vm.SelectedEntry = rows[1];
            vm.SelectedEntry = rows[0];
            await LeftRowCommits(vm);
            await vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row => row.Dest);
            Assert.NotNull(vm.SavedFilePath);

            switch (change)
            {
                case "edit":
                    // Typed and not saved yet: the file is already behind what the window shows.
                    rows[0].EditableDestText = "강철검";
                    break;
                case "empty":
                    fixture.Ui.Responses.Enqueue(UiMessageBoxResult.No);
                    rows[0].EditableDestText = "";
                    await vm.SaveSelectedDestCommand.ExecuteAsync(null);
                    Assert.Equal(StringEntryStatus.Pending, rows[0].Status);
                    break;
                case "rewrite":
                    fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
                    await vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row => row.Dest + "!");
                    Assert.Equal("철검!", rows[0].DestText);
                    break;
                default:
                    fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
                    await vm.RetranslateSelectedCommand.ExecuteAsync(new List<object> { rows[0] });
                    Assert.Equal(StringEntryStatus.Pending, rows[0].Status);
                    break;
            }

            Assert.Null(vm.SavedFilePath);
        });

    /// <summary>A bulk tool still at work when 파일 저장 was pressed finished after the file had been written without its changes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ASaveStartedDuringABulkRewrite_WaitsForItsChanges(bool plugin)
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            if (plugin) await fixture.LoadPluginWorkspaceAsync();
            else await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            var vm = fixture.Vm;
            vm.SelectedEntry = vm.Entries[0];
            vm.SelectedEntry.EditableDestText = "철검";
            await vm.SaveSelectedDestCommand.ExecuteAsync(null);
            fixture.Ui.SavePath = Path.Combine(fixture.Root, plugin ? "out" : "out.xml");
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
            using var mayFinish = new ManualResetEventSlim();

            var rewrite = vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row =>
            {
                mayFinish.Wait(TimeSpan.FromSeconds(10));
                return row.Dest + " 교정본";
            });
            var save = vm.SaveFileCommand.ExecuteAsync(null);
            await Task.WhenAny(save, Task.Delay(500));
            mayFinish.Set();
            await Task.WhenAll(rewrite, save).WaitAsync(TimeSpan.FromSeconds(10));

            var output = plugin ? Path.Combine(fixture.Root, "out", "Test.esp") : fixture.Ui.SavePath;
            Assert.Contains("철검 교정본", System.Text.Encoding.UTF8.GetString(await File.ReadAllBytesAsync(output)));
            Assert.Equal(output, vm.SavedFilePath);
        });

    /// <summary>
    /// The project TM was written after the rows: when it refused them, the project had the new text and the list the old.
    /// Nothing changes now, so the file saved before still is the project's.
    /// </summary>
    [Fact]
    public Task ABulkRewriteThatFails_ChangesNothing()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.Entries[0].EditableDestText = "철검";
            fixture.Ui.SavePath = Path.Combine(fixture.Root, "out");
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            var saved = fixture.Vm.SavedFilePath;
            Assert.NotNull(saved);
            await RefuseTranslationMemoryAsync(fixture);

            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
            await fixture.Vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row => row.Dest + "!");

            Assert.StartsWith("교정(", fixture.Vm.StatusMessage);
            Assert.Equal("철검", fixture.Vm.Entries[0].DestText);
            Assert.Equal("철검", Assert.Single(await fixture.State.Db!.GetStringsAsync(10, 0, CancellationToken.None)).DestText);
            Assert.Equal(saved, fixture.Vm.SavedFilePath);
        });

    /// <summary>
    /// The save that waited for a bulk tool went on when the tool failed: the file went out without the changes, and
    /// "저장했습니다" covered the failure. Pressed again, it saves the project as it is.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ASaveWaitingForABulkRewrite_StopsWhenItFails(bool plugin)
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            if (plugin) await fixture.LoadPluginWorkspaceAsync();
            else await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            var vm = fixture.Vm;
            vm.SelectedEntry = vm.Entries[0];
            vm.SelectedEntry.EditableDestText = "철검";
            await vm.SaveSelectedDestCommand.ExecuteAsync(null);
            await RefuseTranslationMemoryAsync(fixture);
            fixture.Ui.SavePath = Path.Combine(fixture.Root, plugin ? "out" : "out.xml");
            var output = plugin ? Path.Combine(fixture.Root, "out", "Test.esp") : fixture.Ui.SavePath;
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
            using var mayFinish = new ManualResetEventSlim();

            var rewrite = vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row =>
            {
                mayFinish.Wait(TimeSpan.FromSeconds(10));
                return row.Dest + " 교정본";
            });
            var save = vm.SaveFileCommand.ExecuteAsync(null);
            await Task.WhenAny(save, Task.Delay(200));
            mayFinish.Set();
            await Task.WhenAll(rewrite, save).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.False(File.Exists(output));
            Assert.StartsWith("교정(", vm.StatusMessage);
            Assert.Null(vm.SavedFilePath);

            await vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains("철검", System.Text.Encoding.UTF8.GetString(await File.ReadAllBytesAsync(output)));
            Assert.Equal(output, vm.SavedFilePath);
        });

    /// <summary>Closing waits for the tool too, and the window was gone before its failure could be read.</summary>
    [Fact]
    public Task ClosingWhileABulkRewriteFails_AsksFirst()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            var vm = fixture.Vm;
            vm.SelectedEntry = vm.Entries[0];
            vm.SelectedEntry.EditableDestText = "철검";
            await vm.SaveSelectedDestCommand.ExecuteAsync(null);
            await RefuseTranslationMemoryAsync(fixture);
            fixture.Ui.Messages.Clear();
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.No);
            using var mayFinish = new ManualResetEventSlim();

            var rewrite = vm.RewriteFinishedRowsAsync(fixture.State.Db!, "교정", "교정 중", "교정 완료", row =>
            {
                mayFinish.Wait(TimeSpan.FromSeconds(10));
                return row.Dest + " 교정본";
            });
            var close = vm.TryCloseWorkspaceAsync();
            mayFinish.Set();
            await Task.WhenAll(rewrite, close).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.False(await close);
            Assert.Contains("교정하기 전 그대로", fixture.Ui.Messages[^1]);
            Assert.True(await vm.TryCloseWorkspaceAsync());
        });

    private static async Task RefuseTranslationMemoryAsync(Fixture fixture)
    {
        // Edits go to the project TM once the project has its languages, which an XML's gets when its translation starts.
        if (fixture.State.XmlInfo != null)
        {
            var now = DateTimeOffset.UtcNow;
            await fixture.State.Db!.UpsertProjectAsync(new ProjectInfo(1, "Test.xml", "Test", null, "english", "korean", "2", false, "",
                "gemini-2.5-flash", "base", null, false, now, now), CancellationToken.None);
        }

        await using var connection = new SqliteConnection($"Data Source={fixture.DbPath};Pooling=False");
        await connection.OpenAsync();
        await using var refuse = connection.CreateCommand();
        refuse.CommandText = "CREATE TRIGGER refuse_tm BEFORE INSERT ON TranslationMemory BEGIN SELECT RAISE(ABORT, 'refused'); END;";
        await refuse.ExecuteNonQueryAsync();
    }

    [Fact]
    public Task ASavedFileThatCannotBeShown_IsSaidSoWithItsPlace()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            var output = Path.Combine(fixture.Root, "out.xml");
            fixture.Ui.SavePath = output;
            await fixture.Vm.SaveFileCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
            fixture.Ui.Messages.Clear();

            fixture.Ui.FolderOpens = false;
            await fixture.Vm.OpenSavedFolderCommand.ExecuteAsync(null);
            Assert.Contains("탐색기를 열지 못했습니다", fixture.Ui.Messages[0]);
            Assert.Contains(output, fixture.Ui.Messages[0]);
            Assert.Equal(output, fixture.Vm.SavedFilePath);

            File.Delete(output);
            fixture.Ui.FolderOpens = true;
            fixture.Ui.ShownFiles.Clear();
            await fixture.Vm.OpenSavedFolderCommand.ExecuteAsync(null);
            Assert.Contains("찾지 못했습니다", fixture.Ui.Messages[1]);
            Assert.Empty(fixture.Ui.ShownFiles);

            // A drive that comes back: the same button works again.
            await File.WriteAllTextAsync(output, "");
            await fixture.Vm.OpenSavedFolderCommand.ExecuteAsync(null);
            Assert.Equal(output, Assert.Single(fixture.Ui.ShownFiles));
        });
}
