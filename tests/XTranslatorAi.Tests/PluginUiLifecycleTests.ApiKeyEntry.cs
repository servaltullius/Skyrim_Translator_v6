using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;
using XTranslatorAi.App.ViewModels;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.Tests;

/// <summary>
/// The Gemini key: asked for where it is needed, checked with Google before it is kept, and the work goes on. A missing
/// key was a line in the status bar, and one typed without pressing "저장" was gone on the next start.
/// </summary>
public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task StartingWithoutAKey_AsksForOne_KeepsItOnceGoogleTakesIt_AndGoesOnTranslating()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle();
            await using var fixture = new Fixture(google);
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.ApiKey = "";
            var asked = 0;
            fixture.Vm.ApiKeyEntry.Asked += (_, _) => asked++;

            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null);

            Assert.False(fixture.Vm.IsTranslating);
            Assert.Empty(google.Keys);
            Assert.Equal(1, asked);
            Assert.True(fixture.Vm.ApiKeyEntry.IsOpen);
            Assert.StartsWith("번역하려면", fixture.Vm.ApiKeyEntry.Reason);
            Assert.Equal("확인하고 번역 시작", fixture.Vm.ApiKeyEntry.ConfirmText);
            Assert.False(fixture.Vm.ApiKeyEntry.ConfirmCommand.CanExecute(null));

            fixture.Vm.ApiKeyEntry.Key = " \"good-key\"\r\n";
            await fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);
            await fixture.Vm.StartTranslationCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.False(fixture.Vm.ApiKeyEntry.IsOpen);
            Assert.Equal("", fixture.Vm.ApiKeyEntry.Key);
            Assert.Equal("철검", Assert.Single(fixture.Vm.Entries).DestText);
            Assert.All(google.Keys, key => Assert.Equal("good-key", key));
            Assert.Contains("gemini-9-test", fixture.Vm.AvailableModels);
            var saved = fixture.Settings.Load();
            Assert.Equal("good-key", saved.ApiKey);
            Assert.Equal("good-key", Assert.Single(saved.ApiKeys!).ApiKey);
            Assert.False(fixture.Ui.NetworkOrDialogUsed);
        });

    [Fact]
    public Task AKeyGoogleRefuses_IsSaidSo_AndNotKept()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle { Refuse = true };
            await using var fixture = new Fixture(google);
            var entry = fixture.Vm.ApiKeyEntry;
            fixture.Vm.EnterApiKeyCommand.Execute(null);
            entry.Key = "bad-key";

            await entry.ConfirmCommand.ExecuteAsync(null);

            Assert.True(entry.IsOpen);
            Assert.Contains("받지 않았습니다", entry.Problem);
            Assert.False(entry.SaveUncheckedCommand.CanExecute(null));
            Assert.Equal("", fixture.Vm.ApiKey);
            Assert.Null(fixture.Settings.Load().ApiKeys);
            Assert.DoesNotContain("bad-key", entry.Problem + fixture.Vm.StatusMessage);

            entry.Key = "good-key";
            Assert.Equal("", entry.Problem);
            google.Refuse = false;
            await entry.ConfirmCommand.ExecuteAsync(null);
            Assert.False(entry.IsOpen);
            Assert.True(fixture.Vm.HasApiKey);
        });

    [Fact]
    public Task WithoutAnAnswerFromGoogle_TheKeyMayBeKeptUnchecked()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGoogle { Offline = true });
            var entry = fixture.Vm.ApiKeyEntry;
            fixture.Vm.EnterApiKeyCommand.Execute(null);
            entry.Key = "some-key";
            Assert.False(entry.SaveUncheckedCommand.CanExecute(null));

            await entry.ConfirmCommand.ExecuteAsync(null);

            Assert.Contains("확인하지 못했습니다", entry.Problem);
            Assert.Null(fixture.Settings.Load().ApiKeys);
            entry.SaveUncheckedCommand.Execute(null);
            Assert.False(entry.IsOpen);
            Assert.Equal("some-key", fixture.Settings.Load().ApiKey);
            Assert.Contains("확인하지 않고", fixture.Vm.StatusMessage);
        });

    [Fact]
    public Task TextThatCannotBeAKey_IsSaidSo_WithoutAskingGoogle()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle();
            await using var fixture = new Fixture(google);
            fixture.Vm.EnterApiKeyCommand.Execute(null);
            foreach (var text in new[] { "내 키", "AI za", "키:abc" })
            {
                fixture.Vm.ApiKeyEntry.Key = text;
                await fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);
                Assert.Contains("들어갈 수 없는 글자", fixture.Vm.ApiKeyEntry.Problem);
            }

            Assert.Empty(google.Keys);
            Assert.False(fixture.Vm.HasApiKey);
        });

    [Fact]
    public async Task ClosedWhileChecking_NothingIsKept_AndTheLateAnswerIsNotShownInAPanelOpenedAgain()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<GeminiModel>>();
        var kept = new List<string>();
        var entry = new ApiKeyEntryViewModel(new((_, _) => answer.Task, (key, _) => kept.Add(key), _ => true));
        entry.Ask("첫 번째");
        entry.Key = "first-key";
        var confirming = entry.ConfirmCommand.ExecuteAsync(null);
        Assert.True(entry.IsChecking);
        Assert.False(entry.CanType);

        entry.CloseCommand.Execute(null);
        Assert.False(entry.IsChecking);
        entry.Ask("두 번째");
        entry.Key = "second-key";
        answer.SetException(new HttpRequestException("late"));
        await confirming;

        Assert.True(entry.IsOpen);
        Assert.Equal("", entry.Problem);
        Assert.Equal("second-key", entry.Key);
        Assert.Empty(kept);
    }

    [Fact]
    public async Task ACheckWithoutAnAnswer_EndsByItself()
    {
        var entry = new ApiKeyEntryViewModel(new(
            async (_, token) => { await Task.Delay(Timeout.Infinite, token); return Array.Empty<GeminiModel>(); },
            (_, _) => { }, _ => true, TimeSpan.FromMilliseconds(50)));
        entry.Ask("시험");
        entry.Key = "some-key";

        await entry.ConfirmCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains("제때 답하지", entry.Problem);
        Assert.True(entry.SaveUncheckedCommand.CanExecute(null));
        Assert.False(entry.IsChecking);
    }

    [Fact]
    public void KeyPage_OpensInTheBrowser_AndItsAddressIsShownWhenThatFails()
    {
        var opened = new List<string>();
        var opens = true;
        var entry = new ApiKeyEntryViewModel(new((_, _) => throw new InvalidOperationException(), (_, _) => { }, url => { opened.Add(url); return opens; }));
        entry.Ask("시험");

        entry.OpenKeyPageCommand.Execute(null);
        Assert.Equal("https://aistudio.google.com/apikey", Assert.Single(opened));
        Assert.Equal("", entry.Problem);

        opens = false;
        entry.OpenKeyPageCommand.Execute(null);
        Assert.Contains(ApiKeyEntryViewModel.KeyPageUrl, entry.Problem);
    }

    [Fact]
    public Task EveryCommandThatNeedsAKey_AsksForItTheSameWay()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            await fixture.LoadPluginWorkspaceAsync();
            var vm = fixture.Vm;
            vm.ApiKey = "";
            vm.SelectedEntry = vm.Entries[0];
            var commands = new (IAsyncRelayCommand Command, string Purpose, string Confirm)[]
            {
                (vm.StartTranslationCommand, "번역하려면", "확인하고 번역 시작"),
                (vm.EstimateCostCommand, "비용을 추정하려면", "확인하고 비용 추정"),
                (vm.GenerateProjectContextCommand, "프로젝트 문맥을 만들려면", "확인하고 문맥 만들기"),
                (vm.RefreshModelsCommand, "계정에서 쓸 수 있는 모델을 보려면", "확인하고 저장"),
                (vm.RunCompare1Command, "모델을 비교하려면", "확인하고 저장"),
            };
            foreach (var (command, purpose, confirm) in commands)
            {
                Assert.False(vm.ApiKeyEntry.IsOpen);
                await command.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(vm.ApiKeyEntry.IsOpen, purpose);
                Assert.StartsWith(purpose, vm.ApiKeyEntry.Reason);
                Assert.Equal(confirm, vm.ApiKeyEntry.ConfirmText);
                vm.ApiKeyEntry.CloseCommand.Execute(null);
            }
        });

    [Fact]
    public Task ARunEndedByARefusedKey_AsksForAnotherOne()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle { Refuse = true };
            await using var fixture = new Fixture(google);
            await fixture.LoadPluginWorkspaceAsync();

            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(fixture.Vm.ApiKeyEntry.IsOpen);
            Assert.Contains("받지 않았습니다", fixture.Vm.ApiKeyEntry.Reason);
            Assert.DoesNotContain("fixture-key", fixture.Vm.ApiKeyEntry.Reason);
            Assert.Equal("확인하고 이어서 번역", fixture.Vm.ApiKeyEntry.ConfirmText);

            google.Refuse = false;
            fixture.Vm.ApiKeyEntry.Key = "good-key";
            await fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);
            await fixture.Vm.StartTranslationCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("철검", Assert.Single(fixture.Vm.Entries).DestText);
        });

    [Fact]
    public Task AnotherFileOpenedWhileTheKeyIsChecked_IsNotTranslatedByItself()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle { ModelsWait = new TaskCompletionSource() };
            await using var fixture = new Fixture(google);
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.ApiKey = "";
            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null);
            fixture.Vm.ApiKeyEntry.Key = "good-key";
            var confirming = fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);
            var other = Path.Combine(fixture.Root, "Other.esp");
            await File.WriteAllBytesAsync(other, PluginProjectIntegrationTests.CreateMinimalPlugin("Steel Sword"));

            fixture.Ui.OpenPath = other;
            await fixture.Vm.OpenFileCommand.ExecuteAsync(null);
            Assert.True(fixture.Vm.IsProjectLoaded);
            google.ModelsWait.SetResult();
            await confirming.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal("good-key", fixture.Settings.Load().ApiKey);
            Assert.False(fixture.Vm.ApiKeyEntry.IsOpen);
            Assert.False(fixture.Vm.IsTranslating);
            Assert.Equal(StringEntryStatus.Pending, Assert.Single(fixture.Vm.Entries).Status);
            Assert.Equal(1, google.ModelLists);
            Assert.Single(google.Keys);
        });

    [Fact]
    public Task AKeySavedUnchecked_IsOnlySaved_AndStartsNothing()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle { Offline = true };
            await using var fixture = new Fixture(google);
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.ApiKey = "";
            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null);
            fixture.Vm.ApiKeyEntry.Key = "some-key";
            await fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);

            google.Offline = false;
            fixture.Vm.ApiKeyEntry.SaveUncheckedCommand.Execute(null);

            Assert.False(fixture.Vm.IsTranslating);
            Assert.Empty(google.Keys);
            Assert.Contains("확인하지 않고 저장", fixture.Vm.StatusMessage);
        });

    [Fact]
    public Task AKeyThatCouldNotBeSaved_IsSaidInAWindow_BeforeTheRunWritesOverTheStatusLine()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGoogle());
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Settings.Save(fixture.Settings.Load());
            fixture.Vm.ApiKey = "";
            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null);
            fixture.Vm.ApiKeyEntry.Key = "good-key";

            using (new FileStream(Path.Combine(fixture.Root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await fixture.Vm.ApiKeyEntry.ConfirmCommand.ExecuteAsync(null);
            }

            Assert.Contains("이번 실행에서만", Assert.Single(fixture.Ui.Messages));
            await fixture.Vm.StartTranslationCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("철검", Assert.Single(fixture.Vm.Entries).DestText);
        });

    [Fact]
    public Task ARunThatGoesOnWithTheNextSavedKey_LeavesNoRefusedKeyPanelOpen()
        => RunOnSta(async () =>
        {
            var google = new FakeGoogle { RefusedKey = "key-a" };
            await using var fixture = new Fixture(google, new AppSettings(ApiKey: "key-a",
                ApiKeys: new[] { new SavedApiKey("A", "key-a"), new SavedApiKey("B", "key-b") }));
            await fixture.LoadPluginWorkspaceAsync();
            fixture.Vm.ChosenSavedApiKey = null;
            fixture.Vm.ChosenSavedApiKey = fixture.Vm.SavedApiKeys[0];
            fixture.Vm.EnableApiKeyFailover = true;
            fixture.Vm.EnableProjectContext = true;

            await fixture.Vm.StartTranslationCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Contains("key-a", google.Keys);
            Assert.Equal("key-b", fixture.Vm.ApiKey);
            Assert.Equal("철검", Assert.Single(fixture.Vm.Entries).DestText);
            Assert.False(fixture.Vm.ApiKeyEntry.IsOpen);
        });

    // Settings of a version before the key list, or with a key typed and never named, hold the current key alone.
    [Fact]
    public Task AKeySavedOutsideTheList_IsShownInIt_AndCanBeDeleted()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(initialSettings: new AppSettings(ApiKey: "key-old"));
            var vm = fixture.Vm;

            Assert.Equal("key-old", Assert.Single(vm.SavedApiKeys).ApiKey);
            Assert.Same(vm.SavedApiKeys[0], vm.ChosenSavedApiKey);
            Assert.Null(fixture.Settings.Load().ApiKeys);

            vm.ClearSavedApiKeyCommand.Execute(null);
            Assert.Empty(vm.SavedApiKeys);
            Assert.False(vm.HasApiKey);
            Assert.Null(fixture.Settings.Load().ApiKey);
        });

    [Fact]
    public Task PickingOrRenamingASavedKey_IsKeptForTheNextStart()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(initialSettings: new AppSettings(ApiKey: "key-a",
                ApiKeys: new[] { new SavedApiKey("A", "key-a"), new SavedApiKey("B", "key-b") }));
            var vm = fixture.Vm;
            Assert.Equal("A", vm.ChosenSavedApiKeyName);

            vm.ApiKeyEntry.Ask("시험");
            vm.ChosenSavedApiKey = vm.SavedApiKeys[1];
            Assert.False(vm.ApiKeyEntry.IsOpen);
            Assert.Equal("key-b", vm.ApiKey);
            Assert.Equal("key-b", fixture.Settings.Load().ApiKey);

            vm.ChosenSavedApiKeyName = " 유료 ";
            Assert.Equal(new[] { "A", "유료" }, fixture.Settings.Load().ApiKeys!.Select(k => k.Name));
            Assert.Contains("유료", vm.ApiKeySummary);
            vm.ChosenSavedApiKeyName = "  ";
            Assert.Equal("유료", vm.ChosenSavedApiKeyName);
        });

    // Google's side: the model list a key check asks for, and one translation.
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public bool Refuse { get; set; }
        public string? RefusedKey { get; set; }
        public bool Offline { get; set; }
        public TaskCompletionSource? ModelsWait { get; set; }
        public int ModelLists { get; private set; }
        public List<string> Keys { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline) throw new HttpRequestException("No such host is known.");
            var key = request.Headers.GetValues("x-goog-api-key").Single();
            lock (Keys) Keys.Add(key);
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/models", StringComparison.Ordinal))
            {
                ModelLists++;
                if (ModelsWait != null) await ModelsWait.Task.WaitAsync(cancellationToken);
            }

            var refuse = Refuse || key == RefusedKey;
            object answer = refuse
                ? new { error = new { code = 400, message = "API key not valid. Please pass a valid API key.", status = "INVALID_ARGUMENT", details = new[] { new { reason = "API_KEY_INVALID" } } } }
                : path.EndsWith("/models", StringComparison.Ordinal)
                    ? new { models = new[] { new { name = "models/gemini-9-test", supportedGenerationMethods = new[] { "generateContent" } } } }
                    : path.EndsWith(":countTokens", StringComparison.Ordinal)
                        ? new { totalTokens = 120 }
                        : new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = "철검" } } } } } };
            return new HttpResponseMessage(refuse ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(answer), Encoding.UTF8, "application/json"),
            };
        }
    }
}
