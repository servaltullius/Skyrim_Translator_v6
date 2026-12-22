using System.Windows;
using System.Windows.Input;
using XTranslatorAi.App;
using XTranslatorAi.App.Services;
using XTranslatorAi.App.ViewModels;
using XTranslatorAi.Core.Models;

namespace XTranslatorAi.Tests;

/// <summary>What the translation page and the quality check show around their lists: counts that filter, the order, the header.</summary>
public sealed partial class PluginUiLifecycleTests
{
    private static Tally State(MainViewModel vm, string label) => vm.EntryStates.Single(state => state.Label == label);

    [Fact]
    public Task StateCounts_FollowTheRows_AndPickTheRowsTheyCount()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Sword", "Glass Sword");
            vm.SelectedEntry = null;
            rows[1].Status = StringEntryStatus.Done;
            rows[2].Status = StringEntryStatus.Edited;
            rows[3].Status = StringEntryStatus.Error;
            PumpDispatcher();

            Assert.Equal(new[] { ("전체", 4), ("검토 필요", 3), ("완료", 1), ("직접 수정", 1), ("대기", 1), ("오류", 1) },
                vm.EntryStates.Where(state => state.IsShown).Select(state => (state.Label, state.Count)));

            vm.EntryStateFilter = State(vm, "검토 필요");
            Assert.Equal(new[] { rows[0], rows[2], rows[3] }, VisibleRows(vm));
            Assert.True(vm.IsEntryFilterOn);

            // The state in use stays to be seen, and to be taken off, when its last row leaves it.
            vm.EntryStateFilter = State(vm, "오류");
            rows[3].Status = StringEntryStatus.Done;
            PumpDispatcher();
            Assert.Empty(VisibleRows(vm));
            Assert.Equal((true, 0), (State(vm, "오류").IsShown, State(vm, "오류").Count));
            Assert.Equal("모두 보기", vm.EntriesEmpty?.ActionText);

            vm.EntryFilterText = "Sword";
            vm.EntryFilterTagMismatchOnly = true;
            vm.ClearEntryFiltersCommand.Execute(null);
            Assert.Equal(rows, VisibleRows(vm));
            Assert.Equal((false, false, false, ""), (vm.IsEntryFilterOn, vm.EntryFilterTagsOnly, vm.EntryFilterTagMismatchOnly, vm.EntryFilterText));
            Assert.Null(vm.EntriesEmpty);
            Assert.False(State(vm, "오류").IsShown);

            // Ctrl+click on the legend's picked entry leaves it with none.
            vm.EntryStateFilter = null;
            Assert.Same(State(vm, "전체"), vm.EntryStateFilter);
        });

    [Fact]
    public Task Rows_AreSortedByWhatIsPicked_AndStillLeaveAFilteredList()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Glass Sword", "Elven Sword");
            vm.SelectedEntry = null;
            rows[0].Status = StringEntryStatus.Done;
            rows[2].Status = StringEntryStatus.Error;
            rows[0].DestText = "철검";

            void Sort(string label, bool descending = false)
            {
                vm.SelectedEntrySort = vm.EntrySorts.Single(sort => sort.Label == label);
                vm.EntrySortDescending = descending;
            }

            Sort("상태");
            Assert.Equal(new[] { rows[2], rows[1], rows[0] }, VisibleRows(vm));
            Sort("원문");
            Assert.Equal(new[] { rows[2], rows[1], rows[0] }, VisibleRows(vm));
            Sort("원문", descending: true);
            Assert.Equal(new[] { rows[0], rows[1], rows[2] }, VisibleRows(vm));
            // What has no translation comes after what has, whichever way; among them the file's order holds.
            Sort("번역문");
            Assert.Equal(rows, VisibleRows(vm));
            Sort("번역문", descending: true);
            Assert.Equal(rows, VisibleRows(vm));
            Sort("파일 순서", descending: true);
            Assert.Equal(rows.Reverse(), VisibleRows(vm));

            Sort("원문");
            vm.EntryStateFilter = State(vm, "대기");
            Assert.Equal(new[] { rows[1] }, VisibleRows(vm));
            rows[1].Status = StringEntryStatus.Done;
            Assert.Empty(VisibleRows(vm));
        });

    [Fact]
    public Task Header_SaysHowFarTheFileIs_AndWhatComesNext()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            Assert.Equal("번역할 파일을 여세요", vm.WorkTitle);
            Assert.Equal((false, false), (vm.IsCheckNext, vm.IsSaveNext));
            Assert.Null(vm.EntriesEmpty);
            Assert.Equal("파일 열기", vm.LqaEmpty?.ActionText);

            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Sword", "Glass Sword");
            var told = new List<string?>();
            vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
            (vm.TotalCount, vm.DoneCount, vm.PendingCount) = (4, 1, 3);
            Assert.Contains("4행 가운데 1행 완료", vm.WorkSummary);
            Assert.Equal(("3행", false, false, ""), (vm.PendingText, vm.IsCheckNext, vm.IsSaveNext, vm.LqaBadge));
            Assert.Contains(nameof(vm.WorkSummary), told);
            Assert.Contains(nameof(vm.IsCheckNext), told);
            Assert.Equal("검사 시작", vm.LqaEmpty?.ActionText);

            vm.IsTranslating = true;
            Assert.StartsWith("번역하고 있습니다.", vm.WorkSummary);
            Assert.True(vm.IsBusy);
            vm.IsTranslating = false;

            (vm.DoneCount, vm.PendingCount) = (4, 0);
            // Checked first, then saved.
            Assert.Equal("4행을 모두 번역했습니다. 다음은 품질 검사입니다.", vm.WorkSummary);
            Assert.Equal(("", true, false, "다음"), (vm.PendingText, vm.IsCheckNext, vm.IsSaveNext, vm.LqaBadge));
            told.Clear();
            await vm.ScanLqaCommand.ExecuteAsync(null);
            Assert.Equal((false, true), (vm.IsCheckNext, vm.IsSaveNext));
            Assert.Contains(nameof(vm.IsSaveNext), told);
            Assert.Contains(nameof(vm.LqaBadge), told);
            Assert.Equal("4행을 모두 번역했습니다.", vm.WorkSummary);

            // An error is fixed or marked "확인함" before the file is saved; a warning may stay.
            told.Clear();
            var error = new LqaIssueViewModel(rows[0].Id, 0, null, "INFO:NAM1", "Error", "token_mismatch", "m", "s", "d");
            vm.LqaIssues.Add(error);
            Assert.False(vm.IsSaveNext);
            Assert.Contains(nameof(vm.IsSaveNext), told);
            vm.LqaIssues.Remove(error);
            vm.LqaIssues.Add(new LqaIssueViewModel(rows[0].Id, 0, null, "INFO:NAM1", "Warn", "english_residue", "m", "s", "d"));
            Assert.True(vm.IsSaveNext);
            vm.DoneCount = 3;
            Assert.EndsWith("나머지는 건너뛴 행입니다.", vm.WorkSummary);
        });

    [Fact]
    public Task IssueCounts_LeaveOutWhatIsReviewed_AndPickBySeverityAndKind()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            LqaIssueViewModel Issue(int row, string severity, string code) => new(row, row, null, "INFO:NAM1", severity, code, "m", "s", "d");
            vm.LqaIssues.ReplaceAll(new[] { Issue(1, "Error", "token_mismatch"), Issue(2, "Warn", "english_residue"), Issue(3, "Warn", "tone_inconsistent"), Issue(4, "Info", "tm_fallback") });

            Assert.Equal(new[] { ("전체", 4), ("오류", 1), ("경고", 2), ("참고", 1) },
                vm.LqaStates.Where(state => state.IsShown).Select(state => (state.Label, state.Count)));
            Assert.Equal("3", vm.LqaBadge);

            // "전체" counts what it shows.
            vm.LqaHideInfo = true;
            Assert.Equal(3, vm.LqaStates[0].Count);
            // Picked by name, the hidden ones are shown: that is what the filter is for.
            vm.LqaStateFilter = vm.LqaStates.Single(state => state.Label == "참고");
            Assert.Equal(new long[] { 4 }, Shown(fixture).Select(issue => issue.Id));

            vm.LqaStateFilter = vm.LqaStates.Single(state => state.Label == "경고");
            var tone = vm.LqaIssues.Single(issue => issue.Id == 3).CodeDisplay;
            Assert.Contains(tone, vm.LqaKinds);
            vm.LqaKindFilter = tone;
            Assert.Equal(new long[] { 3 }, Shown(fixture).Select(issue => issue.Id));
            Assert.Equal((true, "표시 1 / 전체 4건"), (vm.LqaTab.IsLqaFilterOn, vm.LqaTab.LqaVisibleSummary));

            // Everything again, but for what is hidden on purpose.
            vm.LqaTab.ShowAllLqaCommand.Execute(null);
            Assert.Equal((false, true), (vm.LqaTab.IsLqaFilterOn, vm.LqaHideInfo));
            Assert.Equal(new long[] { 1, 2, 3 }, Shown(fixture).Select(issue => issue.Id).Order());
            vm.LqaKindFilter = tone;

            // The kind picked is gone from the next results: every kind is shown, not nothing.
            vm.LqaIssues.ReplaceAll(new[] { Issue(2, "Warn", "english_residue") });
            Assert.Equal(vm.LqaKinds[0], vm.LqaKindFilter);
            Assert.Equal(new long[] { 2 }, Shown(fixture).Select(issue => issue.Id));

            vm.LqaStateFilter = vm.LqaStates.Single(state => state.Label == "오류");
            Assert.Equal("모두 보기", vm.LqaEmpty?.ActionText);
            vm.ShowAllLqaCommand.Execute(null);
            Assert.Single(Shown(fixture));
            Assert.Null(vm.LqaEmpty);

            // Nothing but what is hidden: "모두 보기" shows that.
            vm.LqaIssues.ReplaceAll(new[] { Issue(4, "Info", "tm_fallback") });
            vm.LqaIssuesView.Refresh();
            Assert.Equal("모두 보기", vm.LqaEmpty?.ActionText);
            vm.ShowAllLqaCommand.Execute(null);
            Assert.Equal(new long[] { 4 }, Shown(fixture).Select(issue => issue.Id));
        });

    [Fact]
    public Task Issues_AreSortedByWhatIsPicked()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            LqaIssueViewModel Issue(int row, string severity, string message, string dest) => new(row, row, $"E{9 - row}", "INFO:NAM1", severity, "english_residue", message, "s", dest);
            vm.LqaIssues.ReplaceAll(new[] { Issue(3, "Error", "나", "검"), Issue(1, "Warn", "다", ""), Issue(2, "Warn", "가", "도끼") });
            var sort = vm.LqaTab.LqaSort;
            long[] Sorted(string label, bool descending = false)
            {
                sort.Choices.Single(choice => choice.Label == label).PickCommand.Execute(null);
                sort.IsDescending = descending;
                return Shown(fixture).Select(issue => issue.Id).ToArray();
            }

            Assert.Equal(new long[] { 3, 1, 2 }, Sorted("심각도"));
            Assert.Equal(new long[] { 2, 1, 3 }, Sorted("심각도", descending: true));
            Assert.Equal(new long[] { 1, 2, 3 }, Sorted("행 번호"));
            Assert.Equal(new long[] { 2, 3, 1 }, Sorted("내용"));
            Assert.Equal(new long[] { 1, 3, 2 }, Sorted("내용", descending: true));
            Assert.Equal(new long[] { 3, 2, 1 }, Sorted("EDID"));
            // No translation goes last either way.
            Assert.Equal(new long[] { 3, 2, 1 }, Sorted("번역문"));
            Assert.Equal(new long[] { 2, 3, 1 }, Sorted("번역문", descending: true));
            Assert.Equal("번역문", Assert.Single(sort.Choices, choice => choice.IsPicked).Label);
        });

    /// <summary>Ctrl+C on the lists: the grids before them did it by themselves.</summary>
    [Fact]
    public Task CopiedRows_AreInTheListsOrder_ALineEach()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadXmlWorkspaceAsync(fixture, "Iron Sword", "Steel Sword", "Elven Sword");
            rows[2].SourceText = "Elven\r\nSword\tof <mag>";
            rows[2].DestText = "엘프 검";
            string[][] Copied() => fixture.Ui.Copied!.Split("\r\n").Select(line => line.Split('\t')).ToArray();

            vm.StringsTab.Editor.CopyRowsCommand.Execute(new[] { rows[2], rows[0] });
            Assert.Equal(new[] { "Iron Sword", "Elven Sword of <mag>" }, Copied().Select(cells => cells[5]));
            Assert.Equal((rows[2].OrderIndex.ToString(), "엘프 검", 7), (Copied()[1][0], Copied()[1][6], Copied()[1].Length));
            Assert.Equal("2행을 복사했습니다.", vm.StatusMessage);

            var said = new string('가', 300);
            vm.LqaIssues.ReplaceAll(new[] { new LqaIssueViewModel(1, 1, "Edid", "INFO:NAM1", "Warn", "english_residue", said, "Iron Sword", "검") });
            vm.LqaTab.Editor.CopyRowsCommand.Execute(Shown(fixture).ToArray());
            Assert.Contains(said, Assert.Single(Copied()));

            fixture.Ui.Copies = false;
            vm.CopyRowsCommand.Execute(new[] { rows[0] });
            Assert.StartsWith("복사하지 못했습니다.", vm.StatusMessage);
            vm.StatusMessage = "";
            vm.CopyRowsCommand.Execute(Array.Empty<StringEntryViewModel>());
            Assert.Equal("", vm.StatusMessage);
        });

    /// <summary>The box over the list lets go of its pick when its list is replaced; bound, that came back as no kind at all.</summary>
    [Fact]
    public Task KindBox_KeepsItsPick_WhenTheResultsChange()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            LqaIssueViewModel Issue(int row, string code) => new(row, row, null, "INFO:NAM1", "Warn", code, "m", "s", "d");
            vm.LqaIssues.ReplaceAll(new[] { Issue(1, "english_residue"), Issue(2, "tone_inconsistent") });
            var box = new System.Windows.Controls.ComboBox { DataContext = vm.LqaTab };
            box.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding("LqaKinds"));
            box.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding("LqaKindFilter"));
            PumpDispatcher();
            var residue = vm.LqaIssues.Single(issue => issue.Id == 1).CodeDisplay;
            box.SelectedItem = residue;
            Assert.Equal(new long[] { 1 }, Shown(fixture).Select(issue => issue.Id));

            vm.LqaIssues.ReplaceAll(new[] { Issue(1, "english_residue"), Issue(3, "token_mismatch") });
            PumpDispatcher();

            Assert.Equal((residue, residue), (vm.LqaKindFilter, (string)box.SelectedItem));
            Assert.Equal(new long[] { 1 }, Shown(fixture).Select(issue => issue.Id));
        });

    [Fact]
    public Task SaveAndNextIssue_SavesTheFix_AndGoesToTheNextResultThatIsLeft()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadTranslatedRowsAsync(fixture, ("Iron Sword", "Iron 검"), ("Iron Axe", "Iron 도끼"), ("Iron Bow", "Iron 활"));
            vm.SelectedEntry = null;
            await vm.ScanLqaCommand.ExecuteAsync(null);
            vm.SelectedLqaIssue = Residue(fixture, rows[0].Id);
            Assert.Same(rows[0], vm.SelectedEntry);

            rows[0].EditableDestText = "철검";
            await vm.LqaTab.Editor.SaveAndNextCommand.ExecuteAsync(null);

            Assert.Equal("철검", (await fixture.State.Db!.GetStringsAsync(10, 0, CancellationToken.None))[0].DestText);
            Assert.DoesNotContain(vm.LqaIssues, issue => issue.Id == rows[0].Id && issue.Code == "english_residue");
            Assert.Equal(rows[1].Id, vm.SelectedLqaIssue?.Id);
            Assert.Same(rows[1], vm.SelectedEntry);

            vm.LqaTab.Editor.NextCommand.Execute(null);
            Assert.Equal(rows[2].Id, vm.SelectedLqaIssue?.Id);
            vm.LqaTab.Editor.NextCommand.Execute(null);
            Assert.Equal(rows[2].Id, vm.SelectedLqaIssue?.Id);
            Assert.StartsWith("아래쪽에", vm.StatusMessage);
            vm.LqaTab.Editor.PreviousCommand.Execute(null);
            Assert.Equal(rows[1].Id, vm.SelectedLqaIssue?.Id);
        });

    [Fact]
    public Task SaveAndNextIssue_TellsWhatIsLeft_AndTheCheckCanBeRunAgain()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadTranslatedRowsAsync(fixture, ("Iron Sword", "Iron 검"), ("Iron Axe", "Iron 도끼"));

            // Nothing checked yet: the page has no editor, and the row open on the other page is not its to save.
            vm.SelectedEntry = rows[0];
            rows[0].EditableDestText = "철검";
            Assert.False(MainWindow.TakeShortcut(vm, onIssues: true, Key.Enter, ModifierKeys.Control, () => { }));
            Assert.False(vm.SaveAndNextIssueCommand.CanExecute(null));
            Assert.True(rows[0].HasUnsavedDestEdit);
            await vm.SaveSelectedDestCommand.ExecuteAsync(null);

            await vm.ScanLqaCommand.ExecuteAsync(null);
            vm.LqaKindFilter = Residue(fixture, rows[1].Id).CodeDisplay;
            vm.SelectedLqaIssue = Residue(fixture, rows[1].Id);
            vm.LqaIssues.Add(new LqaIssueViewModel(rows[0].Id, rows[0].OrderIndex, null, "WEAP:FULL", "Info", "tm_fallback", "m", "s", "d"));
            rows[1].EditableDestText = "철도끼";
            Assert.True(MainWindow.TakeShortcut(vm, onIssues: true, Key.Enter, ModifierKeys.Control, () => { }));
            await vm.SaveAndNextIssueCommand.ExecutionTask!;
            Assert.StartsWith("저장했습니다.", vm.StatusMessage);
            Assert.DoesNotContain("남은 문제가 없습니다", vm.StatusMessage);

            vm.LqaIssues.Clear();
            Assert.Equal("다시 검사", vm.LqaEmpty?.ActionText);
            rows[1].EditableDestText = "Iron 도끼";
            await vm.SaveSelectedDestCommand.ExecuteAsync(null);
            vm.LqaIssues.Clear();
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.LqaEmpty!.Action!).ExecuteAsync(null);
            Assert.NotNull(Residue(fixture, rows[1].Id));
        });

    [Fact]
    public Task RowTerms_AreTheGlossarysWordsInTheOpenRow()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadXmlWorkspaceAsync(fixture, "The Jarl of Whiterun", "Iron Sword");
            GlossaryEntryViewModel Term(long id, string source, string target, bool enabled = true)
                => new(id) { SourceTerm = source, TargetTerm = target, Enabled = enabled };
            vm.GlobalGlossary.ReplaceAll(new[] { Term(1, "Jarl", "야를"), Term(2, "Whiterun", "백색 요새"), Term(3, "Sword", "검"), Term(4, "The", "그", enabled: false) });
            vm.Glossary.ReplaceAll(new[] { Term(1, "Whiterun", "화이트런") });

            async Task<(string, string, string)[]> TermsAsync()
            {
                await UntilAsync(() => vm.RowTermsWork.IsCompleted);
                return vm.StringsTab.Editor.RowTerms.Select(term => (term.SourceTerm, term.TargetTerm, term.Scope)).Order().ToArray();
            }

            vm.SelectedEntry = rows[0];
            // The project's own word goes before the shared one, as in a run.
            Assert.Equal(new[] { ("Jarl", "야를", "전체"), ("Whiterun", "화이트런", "프로젝트") }, await TermsAsync());

            vm.SelectedEntry = rows[1];
            Assert.Equal(new[] { ("Sword", "검", "전체") }, await TermsAsync());

            vm.GlobalGlossary.ReplaceAll(new[] { Term(3, "Sword", "장검") });
            Assert.Equal(new[] { ("Sword", "장검", "전체") }, await TermsAsync());

            // What was looked up is put in by a click as well, and follows the glossary too.
            vm.GlossaryLookupText = "Sword";
            Assert.Equal("장검", Assert.Single(vm.GlossaryLookupResults).TargetTerm);
            vm.GlobalGlossary.ReplaceAll(new[] { Term(3, "Sword", "검"), Term(5, "Longsword", "가 장검") });
            PumpDispatcher();
            Assert.Equal(new[] { "가 장검", "검" }, vm.GlossaryLookupResults.Select(term => term.TargetTerm));
            var sort = vm.StringsTab.Editor.GlossaryLookupSort;
            sort.Choices.Single(choice => choice.Label == "번역어").PickCommand.Execute(null);
            sort.IsDescending = true;
            Assert.Equal(new[] { "검", "가 장검" }, vm.StringsTab.Editor.GlossaryLookupResultsView.Cast<GlossaryLookupResultViewModel>().Select(term => term.TargetTerm));
            await TermsAsync();

            vm.SelectedEntry = null;
            Assert.Empty(await TermsAsync());
        });

    /// <summary>The terms of the row left before were there to be clicked until the new row's were found.</summary>
    [Fact]
    public Task RowTerms_OfTheRowBefore_ArePutAway_WhileTheSearchTakesLong()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var rows = await LoadXmlWorkspaceAsync(fixture, "The Jarl", "Iron Sword");
            vm.GlobalGlossary.ReplaceAll(new[] { new GlossaryEntryViewModel(1) { SourceTerm = "Jarl", TargetTerm = "야를" }, new GlossaryEntryViewModel(2) { SourceTerm = "Sword", TargetTerm = "검" } });
            PumpDispatcher();
            vm.SelectedEntry = rows[0];
            await UntilAsync(() => vm.RowTermsWork.IsCompleted);
            Assert.Equal("야를", Assert.Single(vm.RowTerms).TargetTerm);

            var busy = new TaskCompletionSource();
            vm.RowTermsWork = busy.Task;
            vm.SelectedEntry = rows[1];
            Assert.Single(vm.RowTerms);
            await UntilAsync(() => vm.StringsTab.Editor.IsFindingRowTerms);
            Assert.Empty(vm.RowTerms);

            busy.SetResult();
            await UntilAsync(() => vm.RowTermsWork.IsCompleted);
            Assert.Equal(("검", false), (Assert.Single(vm.RowTerms).TargetTerm, vm.IsFindingRowTerms));
        });

    /// <summary>What was started on the dispatcher, once the glossary has changed, goes on there.</summary>
    private static async Task UntilAsync(Func<bool> done)
    {
        var left = 1000;
        do
        {
            Assert.True(left-- > 0, "기다리던 상태가 되지 않았습니다.");
            PumpDispatcher();
            await Task.Delay(5);
        } while (!done());
    }

    /// <summary>A drive that takes long to answer: the file asked for after it is what stays open.</summary>
    [Fact]
    public Task RecentFile_IsLetGo_OnceAnotherFileIsAskedFor()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            var path = Path.Combine(fixture.Root, "Second.xml");
            File.WriteAllText(path, XmlProjectReopenTests.Document("Second.esp", XmlProjectReopenTests.Row("1", "Line One", "")), new System.Text.UTF8Encoding(true));
            var slow = new MainViewModel.RecentFile(Path.Combine(fixture.Root, "Slow.xml"));
            async Task WhileLookedForAsync(bool exists, Func<Task> meanwhile)
            {
                using var answered = new ManualResetEventSlim();
                vm.FileExists = _ => { answered.Wait(TimeSpan.FromSeconds(20)); return exists; };
                var opening = vm.OpenRecentFileCommand.ExecuteAsync(slow);
                Assert.StartsWith("파일을 찾고 있습니다", vm.StatusMessage);
                await meanwhile();
                answered.Set();
                await opening;
            }

            foreach (var exists in new[] { true, false })
            {
                fixture.Ui.OpenPath = path;
                await WhileLookedForAsync(exists, () => vm.OpenFileCommand.ExecuteAsync(null));
                Assert.Equal("Second.xml", vm.WorkTitle);
                Assert.DoesNotContain("최근 파일 열기", fixture.Ui.Titles);
            }

            // Another one asked for and then not picked: nothing is opened, and the status line says so.
            fixture.Ui.OpenPath = null;
            await WhileLookedForAsync(true, () => vm.OpenFileCommand.ExecuteAsync(null));
            Assert.Equal(("Second.xml", "열지 않았습니다: Slow.xml"), (vm.WorkTitle, vm.StatusMessage));
        });

    [Fact]
    public Task OpenedFiles_AreOnTheFirstScreen_TheLastOneFirst()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            var vm = fixture.Vm;
            Assert.False(vm.HasRecentFiles);
            string Xml(string name)
            {
                var path = Path.Combine(fixture.Root, name + ".xml");
                File.WriteAllText(path, XmlProjectReopenTests.Document(name + ".esp", XmlProjectReopenTests.Row("1", "Line One", "")), new System.Text.UTF8Encoding(true));
                return path;
            }

            async Task OpenAsync(string path)
            {
                fixture.Ui.OpenPath = path;
                await vm.OpenFileCommand.ExecuteAsync(null);
            }

            string[] Listed() => vm.RecentFiles.Select(file => file.Path).ToArray();
            var (first, second) = (Xml("First"), Xml("Second"));
            await OpenAsync(first);
            await OpenAsync(second);
            Assert.Equal(new[] { second, first }, Listed());
            Assert.Equal(("Second.xml", fixture.Root), (vm.RecentFiles[0].Name, vm.RecentFiles[0].Folder));

            await vm.StringsTab.OpenRecentFileCommand.ExecuteAsync(vm.RecentFiles[1]);
            Assert.Equal("First.xml", vm.WorkTitle);
            Assert.Equal(new[] { first, second }, Listed());
            Assert.Equal(new[] { first, second }, fixture.Settings.Load().RecentFiles);

            // A file that is gone says so, and leaves the list only when told to.
            File.Delete(second);
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.No);
            await vm.OpenRecentFileCommand.ExecuteAsync(vm.RecentFiles[1]);
            Assert.Contains(second, fixture.Ui.Messages[^1]);
            Assert.Equal(new[] { first, second }, Listed());
            fixture.Ui.Responses.Enqueue(UiMessageBoxResult.Yes);
            await vm.OpenRecentFileCommand.ExecuteAsync(vm.RecentFiles[1]);
            Assert.Equal(new[] { first }, Listed());
            Assert.Equal("First.xml", vm.WorkTitle);
        });

    [Fact]
    public Task OpenedFiles_AreShownAgainAtTheNextStart()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(initialSettings: new AppSettings { RecentFiles = new[] { @"D:\Mods\A.esp", "", @"D:\Mods\B.esp" } });

            Assert.True(fixture.Vm.HasRecentFiles);
            Assert.Equal(new[] { "A.esp", "B.esp" }, fixture.Vm.RecentFiles.Select(file => file.Name));
        });
}

public sealed class StateBandTests
{
    [Fact]
    public void Parts_FillTheBandByTheirWeight_AndTheSmallestIsStillSeen()
    {
        // Six failed rows of 67,390 would be a twentieth of a pixel.
        var widths = XTranslatorAi.App.Controls.BandPanel.Share(new double[] { 60000, 0, 7384, 6 }, 1000);

        Assert.Equal(0, widths[1]);
        Assert.Equal(5, widths[3]);
        Assert.Equal(60000d / 7384, widths[0] / widths[2], 6);
        Assert.Equal(1000, widths.Sum() + 2 * 2, 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(20)]
    public void Parts_NeverTakeMoreThanTheBandHas(double width)
    {
        var widths = XTranslatorAi.App.Controls.BandPanel.Share(new double[] { 100, 1, 1, 1, 1 }, width);

        Assert.All(widths, part => Assert.True(part >= 0));
        Assert.True(widths.Sum() <= width, $"{widths.Sum()}");
        Assert.Equal(new double[2], XTranslatorAi.App.Controls.BandPanel.Share(new double[2], width));
    }
}
