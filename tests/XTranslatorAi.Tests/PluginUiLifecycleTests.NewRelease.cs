using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using XTranslatorAi.App.Services;
using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.Tests;

/// <summary>A newer version of the translator is told of in the window; it was known only from the post about it.</summary>
public sealed partial class PluginUiLifecycleTests
{
    private const string Uploaded = "uploaded";

    [Fact]
    public Task ANewerVersion_IsToldAtTheStart_UntilItsNoticeIsClosed_AndTheNextOneAgain()
        => RunOnSta(async () =>
        {
            AppSettings kept;
            await using (var fixture = new Fixture(new FakeGitHub(Release("99.0.1"))))
            {
                var vm = fixture.Vm;
                var status = vm.StatusMessage;
                Assert.False(vm.NewRelease.IsNoticeOpen);
                Assert.False(vm.NewRelease.GetCommand.CanExecute(null));

                await vm.NewRelease.CheckAtStartAsync();

                Assert.True(vm.NewRelease.IsNoticeOpen);
                Assert.Equal("99.0.1 판이 나왔습니다.", vm.NewRelease.Notice);
                Assert.Equal("새 판", vm.NewRelease.Badge);
                Assert.Equal(status, vm.StatusMessage);
                vm.NewRelease.GetCommand.Execute(null);
                Assert.Equal("https://github.com/servaltullius/Skyrim_Translator_v6/releases/tag/99.0.1", Assert.Single(fixture.Ui.WebPages));
                Assert.True(vm.NewRelease.IsNoticeOpen);

                vm.NewRelease.CloseNoticeCommand.Execute(null);

                // Closed, and still to be had from the settings page the rail points to.
                Assert.False(vm.NewRelease.IsNoticeOpen);
                Assert.Equal("새 판", vm.NewRelease.Badge);
                Assert.Equal("99.0.1 판이 나왔습니다.", vm.NewRelease.Summary);
                Assert.True(vm.NewRelease.GetCommand.CanExecute(null));
                Assert.False(fixture.Ui.NetworkOrDialogUsed);
                kept = fixture.Settings.Load();
            }

            await using (var next = new Fixture(new FakeGitHub(Release("99.0.1")), kept))
            {
                await next.Vm.NewRelease.CheckAtStartAsync();
                Assert.False(next.Vm.NewRelease.IsNoticeOpen);
                Assert.True(next.Vm.NewRelease.HasFound);
            }

            await using (var later = new Fixture(new FakeGitHub(Release("99.0.2")), kept))
            {
                await later.Vm.NewRelease.CheckAtStartAsync();
                Assert.True(later.Vm.NewRelease.IsNoticeOpen);
                later.Vm.NewRelease.CloseNoticeCommand.Execute(null);
                kept = later.Settings.Load();
            }

            // 99.0.2 was withdrawn: the one closed before it is no news again.
            await using var withdrawn = new Fixture(new FakeGitHub(Release("99.0.1")), kept);
            await withdrawn.Vm.NewRelease.CheckAtStartAsync();
            Assert.False(withdrawn.Vm.NewRelease.IsNoticeOpen);
        });

    [Fact]
    public Task AskingForTheLastVersion_SendsNothingOfTheUser()
        => RunOnSta(async () =>
        {
            var gitHub = new FakeGitHub(Release("99.0.1"));
            await using var fixture = new Fixture(gitHub);
            fixture.Vm.ApiKey = "fixture-key";

            await fixture.Vm.NewRelease.CheckAtStartAsync();

            var (uri, headers) = Assert.Single(gitHub.Requests);
            Assert.Equal("https://api.github.com/repos/servaltullius/Skyrim_Translator_v6/releases/latest", uri);
            Assert.Equal(new[] { "Accept: application/vnd.github+json", "User-Agent: TulliusTranslator" }, headers);
        });

    public static TheoryData<string, object> NotToGet => new()
    {
        { "지금 쓰는 판", Release(TranslatorReleases.Installed.ToString()) },
        { "옛 판", Release("1.0.0") },
        { "시험판", Release("99.0.1", isPrerelease: true) },
        { "내지 않은 판", Release("99.0.1", isDraft: true) },
        // The release is there some minutes before its files.
        { "파일이 없는 판", new { tag_name = "99.0.1", draft = false, prerelease = false, assets = Array.Empty<object>() } },
        { "EXE를 올리는 중인 판", Release("99.0.1", exe: "starter") },
        { "zip을 올리는 중인 판", Release("99.0.1", zip: "starter") },
        { "zip이 없는 판", new { tag_name = "99.0.1", draft = false, prerelease = false, assets = new[] { new { name = "TulliusTranslator.exe", state = Uploaded } } } },
    };

    [Theory]
    [MemberData(nameof(NotToGet))]
    public Task AVersionThatCannotBeGotYet_OrIsNoNewer_IsNotToldOf(string what, object release)
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGitHub(release));

            await fixture.Vm.NewRelease.CheckAtStartAsync();

            Assert.False(fixture.Vm.NewRelease.HasFound, what);
            Assert.False(fixture.Vm.NewRelease.IsNoticeOpen);
            Assert.Equal("", fixture.Vm.NewRelease.Badge);
            Assert.StartsWith("받을 새 판이 없습니다", fixture.Vm.NewRelease.Summary);
        });

    /// <summary>The Korean patch is released from the same place: it is no version of the translator, and does not hide one.</summary>
    [Fact]
    public Task AKoreanPatchReleasedLast_DoesNotHideTheTranslatorsVersion()
        => RunOnSta(async () =>
        {
            var patch = Release("kopatch-99.10.16");
            var gitHub = new FakeGitHub(patch, all: new[] { patch, Release("99.0.9"), Release("99.0.10"), Release("99.1.0", isPrerelease: true), Release("v99.2.0"), Release("99.3") });
            await using var fixture = new Fixture(gitHub);

            await fixture.Vm.NewRelease.CheckAtStartAsync();

            Assert.Equal(new Version(99, 0, 10), fixture.Vm.NewRelease.Found);
            Assert.Equal(2, gitHub.Requests.Count);

            await using var alone = new Fixture(new FakeGitHub(patch, all: new[] { patch }));
            await alone.Vm.NewRelease.CheckAtStartAsync();
            Assert.False(alone.Vm.NewRelease.HasFound);
        });

    [Fact]
    public Task TheCheckAtTheStart_CanBeTurnedOff_AndMadeByHand()
        => RunOnSta(async () =>
        {
            AppSettings kept;
            await using (var fixture = new Fixture())
            {
                Assert.True(fixture.Vm.NewRelease.ChecksAtStart);
                fixture.Vm.NewRelease.ChecksAtStart = false;
                // Another setting saved later leaves it as it is.
                fixture.Vm.BatchSize = 7;
                kept = fixture.Settings.Load();
                Assert.False(kept.CheckNewRelease);
                Assert.Equal(7, kept.BatchSize);
            }

            var gitHub = new FakeGitHub(Release("99.0.1"));
            await using var next = new Fixture(gitHub, kept);
            await next.Vm.NewRelease.CheckAtStartAsync();
            Assert.Empty(gitHub.Requests);
            Assert.Equal("새 판이 있는지 아직 확인하지 않았습니다.", next.Vm.NewRelease.Summary);

            await next.Vm.NewRelease.CheckCommand.ExecuteAsync(null);
            Assert.True(next.Vm.NewRelease.IsNoticeOpen);
        });

    [Theory]
    [InlineData("끊김", "GitHub에 연결하지 못했습니다")]
    [InlineData("거절", "(403)")]
    [InlineData("로그인 화면", "GitHub가 아닌 곳에서 답이 왔습니다")]
    public Task ACheckThatFails_IsSaidOnTheSettingsPageOnly_AndKeepsWhatWasFound(string failure, string why)
        => RunOnSta(async () =>
        {
            var gitHub = new FakeGitHub(Release("99.0.1"));
            await using var fixture = new Fixture(gitHub);
            var (release, status) = (fixture.Vm.NewRelease, fixture.Vm.StatusMessage);
            gitHub.Failure = failure;

            await release.CheckAtStartAsync();

            Assert.StartsWith("새 판이 있는지 확인하지 못했습니다.", release.Summary);
            Assert.Contains(why, release.Summary);
            Assert.Equal((false, "", status, false), (release.IsNoticeOpen, release.Badge, fixture.Vm.StatusMessage, fixture.Ui.NetworkOrDialogUsed));

            gitHub.Failure = null;
            await release.CheckCommand.ExecuteAsync(null);
            Assert.True(release.HasFound);
            gitHub.Failure = failure;
            await release.CheckCommand.ExecuteAsync(null);
            Assert.True(release.HasFound);
            Assert.Contains(why, release.Summary);
        });

    [Fact]
    public Task WhatCouldNotBeSaved_IsSaidOnTheSettingsPage_UntilItIs()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGitHub(Release("99.0.1")));
            fixture.Settings.Save(fixture.Settings.Load());
            var release = fixture.Vm.NewRelease;
            await release.CheckAtStartAsync();
            Assert.Equal("", release.KeepProblem);

            using (new FileStream(Path.Combine(fixture.Root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                release.CloseNoticeCommand.Execute(null);
            }

            Assert.False(release.IsNoticeOpen);
            Assert.Contains("저장하지 못했습니다", release.KeepProblem);
            Assert.False(fixture.Ui.NetworkOrDialogUsed);

            // The next change saves what was closed as well.
            release.ChecksAtStart = false;
            Assert.Equal("", release.KeepProblem);
            Assert.Equal((false, "99.0.1"), (fixture.Settings.Load().CheckNewRelease, fixture.Settings.Load().ClosedReleaseNotice));
        });

    /// <summary>A log another process holds is waited for, up to a second: not by the window.</summary>
    [Fact]
    public Task AFailedCheck_IsSaidWithoutWaitingForTheLog()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGitHub(Release("99.0.1")) { Failure = "끊김" });
            var release = fixture.Vm.NewRelease;
            AppLog.Write("before the hold");
            FileStream? held = null;
            for (var attempt = 0; held == null; attempt++)
            {
                // Another test may be writing this very moment.
                try { held = new FileStream(AppLog.PathForUser, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (attempt < 100) { await Task.Delay(10); }
            }

            Task check;
            using (held)
            {
                check = release.CheckAtStartAsync();
                while (!release.Summary.StartsWith("새 판이 있는지 확인하지 못했습니다.", StringComparison.Ordinal)) await Task.Delay(5);
                Assert.False(check.IsCompleted);
            }

            await check.WaitAsync(TimeSpan.FromSeconds(10));
        });

    [Fact]
    public Task ASlowAnswer_IsGivenUp_AndNeverHoldsTheWindow()
        => RunOnSta(async () =>
        {
            var window = Environment.CurrentManagedThreadId;
            var asked = 0;
            var release = new NewReleaseViewModel(new Version(1, 0, 0), new(ChecksAtStart: true, ClosedVersion: null), new(
                async cancellation =>
                {
                    asked = Environment.CurrentManagedThreadId;
                    await Task.Delay(Timeout.Infinite, cancellation);
                    return null;
                },
                Keep: _ => true, ShowPage: _ => { }, Timeout: TimeSpan.FromMilliseconds(200)));

            var check = release.CheckAtStartAsync();
            Assert.Equal("새 판이 있는지 확인하고 있습니다.", release.Summary);
            Assert.False(release.CheckCommand.CanExecute(null));
            await check.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.NotEqual(0, asked);
            Assert.NotEqual(window, asked);
            Assert.Contains("제때 답하지 않았습니다", release.Summary);
            Assert.True(release.CheckCommand.CanExecute(null));
        });

    [Fact]
    public Task ADownloadPageThatDoesNotOpen_IsSaidWithItsAddress()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture(new FakeGitHub(Release("99.0.1")));
            fixture.Ui.WebPageOpens = false;
            await fixture.Vm.NewRelease.CheckAtStartAsync();

            fixture.Vm.NewRelease.GetCommand.Execute(null);

            Assert.Contains(TranslatorReleases.PageOf(new Version(99, 0, 1)), Assert.Single(fixture.Ui.Messages));
        });

    private static object Release(string tag, bool isPrerelease = false, bool isDraft = false, string exe = Uploaded, string zip = Uploaded) => new
    {
        tag_name = tag, draft = isDraft, prerelease = isPrerelease,
        assets = new[] { new { name = $"TulliusTranslator-{tag}.zip", state = zip }, new { name = "TulliusTranslator.exe", state = exe } },
    };

    private sealed class FakeGitHub(object latest, object[]? all = null) : HttpMessageHandler
    {
        public ConcurrentQueue<(string Uri, string[] Headers)> Requests { get; } = new();

        public string? Failure { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Enqueue((request.RequestUri!.ToString(), request.Headers.Select(header => $"{header.Key}: {string.Join(",", header.Value)}").Order().ToArray()));
            return Failure switch
            {
                "끊김" => throw new HttpRequestException("No such host is known. (api.github.com:443)"),
                "거절" => Answer("{\"message\":\"API rate limit exceeded\"}", HttpStatusCode.Forbidden),
                "로그인 화면" => Answer("<html><body>Sign in to this network</body></html>"),
                _ when request.RequestUri.AbsolutePath.EndsWith("/latest", StringComparison.Ordinal) => Answer(JsonSerializer.Serialize(latest)),
                _ => Answer(JsonSerializer.Serialize(all ?? throw new InvalidOperationException("The list is over 1 MB: asked for only when the last release is not the translator's."))),
            };
        }

        private static Task<HttpResponseMessage> Answer(string body, HttpStatusCode status = HttpStatusCode.OK)
            => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
