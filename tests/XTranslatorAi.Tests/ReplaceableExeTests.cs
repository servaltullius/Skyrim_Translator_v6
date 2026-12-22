using System.Diagnostics;
using XTranslatorAi.App.Services.AgentMode;

namespace XTranslatorAi.Tests;

/// <summary>
/// The file of a running program is locked by Windows itself, so these run a real one: a copy of cmd.exe stands in for
/// TulliusTranslator.exe and waits on its input until the test closes it.
/// </summary>
public sealed class ReplaceableExeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "replaceable-exe-tests", Guid.NewGuid().ToString("N"));
    private readonly string _exe;
    private readonly string _work;
    private readonly List<Process> _running = new();
    private readonly List<string> _log = new();

    public ReplaceableExeTests()
    {
        _exe = Path.Combine(_root, "TulliusTranslator.exe");
        _work = Path.Combine(_root, "agent-kit", "work");
        Directory.CreateDirectory(Path.Combine(_root, "agent-kit"));
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), _exe);
    }

    public void Dispose()
    {
        foreach (var process in _running) Stop(process);
        Directory.Delete(_root, recursive: true);
    }

    private string[] Kept => Directory.GetFiles(Path.Combine(_work, ReplaceableExe.FolderName));

    private Process Start()
    {
        var process = Process.Start(new ProcessStartInfo(_exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
        _running.Add(process);
        return process;
    }

    private static void Stop(Process process)
    {
        if (process.HasExited) return;
        process.Kill();
        process.WaitForExit();
    }

    private ReplaceableExe Free() => ReplaceableExe.Free(_exe, _work, _log.Add);

    // The update of the user's report: the translator window is closed, the subscription app still runs the server.
    [Fact]
    public void RunningServer_LetsItsExeBeOverwritten_AndKnowsItIsTheEarlierOne()
    {
        var original = File.ReadAllBytes(_exe);
        var server = Start();
        Assert.ThrowsAny<Exception>(() => File.WriteAllBytes(_exe, new byte[] { 1 }));

        var exe = Free();

        Assert.Empty(_log);
        Assert.False(server.HasExited);
        Assert.Equal(original, File.ReadAllBytes(_exe));
        Assert.False(exe.WasReplaced);

        File.WriteAllBytes(_exe, new byte[] { 1, 2, 3 });
        Assert.True(exe.WasReplaced);
        Assert.False(server.HasExited);
    }

    [Fact]
    public void NextStarts_UseTheCopyMadeBefore_AndNeverPileFilesUp()
    {
        for (var start = 0; start < 3; start++)
        {
            var server = Start();
            Free();
            Assert.Single(Kept);
            File.OpenWrite(_exe).Dispose();
            Stop(server);
        }

        // Two servers at once: the second one runs the copy put in the place of the first one's file.
        Start();
        Free();
        Start();
        Free();
        File.OpenWrite(_exe).Dispose();
        Assert.Equal(2, Kept.Length);
        Assert.Empty(_log);
    }

    [Fact]
    public void AfterAnUpdate_TheEarlierVersionIsNotPutBack()
    {
        var before = Start();
        Free();
        Stop(before);
        var update = File.ReadAllBytes(_exe).Concat(new byte[] { 0 }).ToArray();
        File.WriteAllBytes(_exe, update);

        Start();
        Free();

        Assert.Equal(update, File.ReadAllBytes(_exe));
        File.OpenWrite(_exe).Dispose();
        Assert.Equal(update, File.ReadAllBytes(Assert.Single(Kept)));
    }

    // Size and time are not enough to put a file in the translator's place.
    [Fact]
    public void AnEarlierCopyOfTheSameSizeAndTime_IsNotPutBackEither()
    {
        var before = Start();
        Free();
        Stop(before);
        var time = File.GetLastWriteTimeUtc(_exe);
        var update = File.ReadAllBytes(_exe);
        update[^1] ^= 1;
        File.WriteAllBytes(_exe, update);
        File.SetLastWriteTimeUtc(_exe, time);

        Start();
        Free();

        Assert.Equal(update, File.ReadAllBytes(_exe));
        Assert.Empty(_log);
    }

    // A server can be ended at any moment (an app closed, the power gone): there must always be a translator.
    [Fact]
    public async Task TheFolderIsNeverWithoutATranslator_WhileItsFileIsSwapped()
    {
        using var done = new CancellationTokenSource();
        var looks = 0;
        var missing = 0;
        var watching = Task.Run(() =>
        {
            while (!done.IsCancellationRequested)
            {
                // Looks as a virus scanner or a folder window does, with the file open: a plain replacing move is refused then.
                looks++;
                try { new FileStream(_exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete).Dispose(); }
                catch (FileNotFoundException) { missing++; }
            }
        });

        for (var start = 0; start < 10; start++)
        {
            var server = Start();
            Free();
            Stop(server);
        }

        done.Cancel();
        await watching;
        Assert.Empty(_log);
        Assert.True(looks > 100, $"{looks}");
        Assert.Equal(0, missing);
    }

    // A drive such as exFAT gives a file no second name, and NTFS none past 1,024. Without one the swap took two moves, and a
    // server ended between them left no translator: there the file stays where it is, and the update asks for the app closed.
    [Fact]
    public void WhereTheSwapCannotBeOneStep_NothingIsMoved_AndTheLogSaysToCloseTheApp()
    {
        var links = Directory.CreateDirectory(Path.Combine(_root, "links")).FullName;
        for (var i = 0; CreateHardLink(Path.Combine(links, $"{i}"), _exe, IntPtr.Zero); i++) Assert.True(i < 2000);
        var original = File.ReadAllBytes(_exe);
        Start();

        var exe = Free();

        Assert.Contains("먼저 끄세요", Assert.Single(_log));
        Assert.Empty(Kept);
        Assert.Equal(original, File.ReadAllBytes(_exe));
        Assert.ThrowsAny<Exception>(() => File.OpenWrite(_exe).Dispose());
        Assert.False(exe.WasReplaced);
    }

    // Ended after its file got the second name and before the copy took the first one.
    [Fact]
    public void AStartCutShortBetweenItsSteps_IsTakenUpByTheNextOne()
    {
        var original = File.ReadAllBytes(_exe);
        var folder = Directory.CreateDirectory(Path.Combine(_work, ReplaceableExe.FolderName)).FullName;
        Assert.True(CreateHardLink(Path.Combine(folder, "TulliusTranslator-000000000000.exe"), _exe, IntPtr.Zero));

        for (var start = 0; start < 2; start++)
        {
            var server = Start();
            Free();
            Assert.Equal(original, File.ReadAllBytes(_exe));
            File.OpenWrite(_exe).Dispose();
            Stop(server);
        }

        Assert.Empty(_log);
        Start();
        Free();
        Assert.Single(Kept);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newName, string existingFile, IntPtr securityAttributes);

    [Fact]
    public void FilesThatAreNotCopiesMadeHere_AreLeftAlone()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_work, ReplaceableExe.FolderName)).FullName;
        var others = new[] { "메모.txt", "Other.exe", "TulliusTranslator-설명.txt" }.Select(name => Path.Combine(folder, name)).ToArray();
        foreach (var other in others) File.WriteAllText(other, "내 파일");
        Start();

        Free();

        Assert.All(others, other => Assert.Equal("내 파일", File.ReadAllText(other)));
    }

    [Fact]
    public void ACopyCutShort_IsNotTakenForTheTranslator()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_work, ReplaceableExe.FolderName)).FullName;
        File.WriteAllBytes(Path.Combine(folder, "TulliusTranslator-1.exe.partial"), new byte[] { 1 });
        var original = File.ReadAllBytes(_exe);
        Start();

        Free();

        Assert.Equal(original, File.ReadAllBytes(_exe));
        Assert.Single(Kept);
    }

    [Fact]
    public async Task ServersStartedTogether_LeaveOneWholeExe()
    {
        var original = File.ReadAllBytes(_exe);
        Start();
        Start();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => ReplaceableExe.Free(_exe, _work, _ => { }))));

        Assert.Equal(original, File.ReadAllBytes(_exe));
        File.OpenWrite(_exe).Dispose();
    }

    [Fact]
    public void WithoutTheAgentKit_OrFromAFileNobodyRuns_NothingIsMoved()
    {
        Free();
        Assert.Empty(Kept);

        Directory.Delete(Path.Combine(_root, "agent-kit"), recursive: true);
        Start();
        var exe = Free();
        Assert.False(Directory.Exists(_work));
        Assert.False(exe.WasReplaced);
        Assert.Empty(_log);
    }
}
