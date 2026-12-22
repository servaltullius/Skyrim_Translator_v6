using XTranslatorAi.App.Services;

namespace XTranslatorAi.Tests;

/// <summary>
/// app.log only ever grew; it is rotated by size, keeping one previous file. Each test has a log of its own: in the test
/// run's shared one, a line another test wrote between two steps moved the full log first.
/// </summary>
public sealed class AppLogTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "xt-app-log-tests", Guid.NewGuid().ToString("N"))).FullName;

    private string Log => Path.Combine(_root, "app.log");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Write_MovesAFullLogAsideAndStartsANewOne()
    {
        AppLog.WriteTo(Log, new string('x', (int)AppLog.MaxLogBytes));

        AppLog.WriteTo(Log, "after rotation");

        Assert.True(new FileInfo(AppLog.PreviousPath(Log)).Length >= AppLog.MaxLogBytes);
        Assert.EndsWith("after rotation", Assert.Single(File.ReadAllLines(Log)));
        Assert.Equal(2, Directory.GetFiles(_root).Length);
    }

    // Both found the log full: the second move put the few lines written since over the 5 MB just set aside.
    [Fact]
    public void Write_LeavesAFullLogToTheProcessMovingIt()
    {
        AppLog.WriteTo(Log, new string('x', (int)AppLog.MaxLogBytes));
        using (new FileStream(
            AppLog.RotationLockPath(Log), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            AppLog.WriteTo(Log, "while moving");

            Assert.EndsWith("while moving", File.ReadAllLines(Log)[^1]);
            Assert.False(File.Exists(AppLog.PreviousPath(Log)));
        }

        AppLog.WriteTo(Log, "moved once");

        Assert.EndsWith("while moving", File.ReadAllLines(AppLog.PreviousPath(Log))[^1]);
        Assert.EndsWith("moved once", Assert.Single(File.ReadAllLines(Log)));
        Assert.False(File.Exists(AppLog.RotationLockPath(Log)));
    }

    // The window and an agent process write the same log: the one that found it held lost its line.
    [Fact]
    public async Task Write_WaitsOutAnotherProcessHoldingTheLog()
    {
        AppLog.WriteTo(Log, "before the hold");
        Task writer;
        using (new FileStream(Log, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            writer = Task.Run(() => AppLog.WriteTo(Log, "held"));
            Thread.Sleep(50);
        }

        await writer;
        Assert.EndsWith("held", File.ReadAllLines(Log)[^1]);
    }
}
