using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace XTranslatorAi.App.Services.AgentMode;

/// <summary>
/// Leaves TulliusTranslator.exe free to be replaced while the MCP server runs. A subscription app keeps the server
/// running for as long as the app is open, and Windows does not let a running program's file be overwritten: an update
/// failed with "파일이 사용 중" though no translator window was open, with nothing to say which program held it.
/// A running program's file can have another name, though. So the server gives its own file a second name in
/// agent-kit\work\.running and puts an identical copy in the place of the first: the server goes on from the file there,
/// and the one in the folder is in use by nobody. The file there is that copy for the next server, so only the first
/// start of a version copies anything. The swap is one step, or it is not done: where the drive or Windows has no such
/// step, an update asks for the subscription app to be closed, as before.
/// </summary>
internal sealed class ReplaceableExe
{
    internal const string FolderName = ".running";

    private readonly string _exe;
    private readonly FileStamp? _started;

    private ReplaceableExe(string exe, FileStamp? started)
    {
        _exe = exe;
        _started = started;
    }

    // Copying keeps the file's time, so an identical file has both the same.
    private readonly record struct FileStamp(long Length, DateTime LastWriteUtc)
    {
        public static FileStamp? Of(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// The translator in the folder is no longer the one this server runs: an update was put in. The server is then the
    /// earlier version over projects the new one may have opened, so its tools stop (AgentMcpServer).
    /// </summary>
    public bool WasReplaced => _started != null && FileStamp.Of(_exe) is { } now && now != _started;

    /// <param name="exe">The running program's own file.</param>
    /// <param name="workFolder">agent-kit\work beside it; without the kit there is no place for the moved file.</param>
    /// <param name="log">Told when the file could not be freed. The server runs all the same, and an update then asks
    /// for the subscription app to be closed, as before.</param>
    public static ReplaceableExe Free(string exe, string workFolder, Action<string> log)
    {
        var replaceable = new ReplaceableExe(exe, FileStamp.Of(exe));
        try
        {
            if (Directory.Exists(Path.GetDirectoryName(workFolder))) MoveAside(exe, Path.Combine(workFolder, FolderName));
        }
        catch (Exception ex)
        {
            // Whatever stood in the way, the tools work without it.
            log($"번역기 파일을 비켜 두지 못했습니다(업데이트할 때는 이 앱을 먼저 끄세요): {ex.Message}");
        }

        return replaceable;
    }

    private static void MoveAside(string exe, string folder)
    {
        // Two apps opened together start two servers from the same file; one moves it, and the other finds it free.
        using var turn = new Mutex(initiallyOwned: false, MutexName(folder));
        if (!Wait(turn)) throw new TimeoutException("다른 번역기 서버가 같은 일을 하고 있습니다.");
        try
        {
            Directory.CreateDirectory(folder);
            var spare = TakeSpare(folder, exe);
            if (!IsInUse(exe))
            {
                return;
            }

            // Before the copy: a drive that gives a file no second name (exFAT) needs none.
            var aside = NewPath(folder);
            if (!CreateHardLink(aside, exe, IntPtr.Zero)) throw new IOException(NoSwapAtOnce);
            try
            {
                if (spare == null)
                {
                    spare = NewPath(folder);
                    CopyWhole(exe, spare);
                }

                SwapAtOnce(exe, spare);
            }
            catch
            {
                TryDelete(aside);
                throw;
            }
        }
        finally
        {
            turn.ReleaseMutex();
        }
    }

    /// <summary>
    /// The copy takes the name in one step, so a server ended in between (an app closed, the power gone) never leaves
    /// the folder without a translator. An earlier Windows has no such step, and two moves in its place would.
    /// </summary>
    private static void SwapAtOnce(string exe, string spare)
    {
        for (var attempt = 1; ; attempt++)
        {
            var error = TakeName(spare, exe);
            if (error == 0) return;
            if (error is ErrorInvalidFunction or ErrorNotSupported or ErrorInvalidParameter)
            {
                TryDelete(spare);
                throw new IOException(NoSwapAtOnce);
            }

            if (attempt == 20) throw new Win32Exception(error);
            // A virus scanner has it open for itself for a moment.
            Thread.Sleep(50);
        }
    }

    private const string NoSwapAtOnce = "이 드라이브나 Windows에서는 켜 둔 번역기 파일을 한 번에 바꿀 수 없습니다.";

    /// <summary>
    /// Renames the file over the other one, also while that is running or open somewhere: File.Move with overwrite is
    /// refused as soon as anything (a virus scanner, a folder window) looks at the file. 0, or the Windows error.
    /// </summary>
    private static int TakeName(string file, string name)
    {
        using var handle = CreateFile(file, DeleteAccess | SynchronizeAccess, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (handle.IsInvalid) return Marshal.GetLastPInvokeError();
        // FILE_RENAME_INFO: flags, root folder (none), length of the name in bytes, the name.
        var text = Encoding.Unicode.GetBytes(Path.GetFullPath(name));
        var lengthAt = 2 * IntPtr.Size;
        var info = new byte[lengthAt + sizeof(int) + text.Length + sizeof(char)];
        BitConverter.TryWriteBytes(info, RenameReplaceIfExists | RenamePosixSemantics);
        BitConverter.TryWriteBytes(info.AsSpan(lengthAt), text.Length);
        text.CopyTo(info, lengthAt + sizeof(int));
        return SetFileInformationByHandle(handle, FileRenameInfoEx, info, info.Length) ? 0 : Marshal.GetLastPInvokeError();
    }

    private const uint DeleteAccess = 0x00010000;
    private const uint SynchronizeAccess = 0x00100000;
    private const int FileRenameInfoEx = 22;
    private const int RenameReplaceIfExists = 1;
    private const int RenamePosixSemantics = 2;
    private const int ErrorInvalidFunction = 1;
    private const int ErrorNotSupported = 50;
    private const int ErrorInvalidParameter = 87;

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newName, string existingFile, IntPtr securityAttributes);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr securityAttributes, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte[] info, int size);

    private static bool Wait(Mutex turn)
    {
        try
        {
            return turn.WaitOne(TimeSpan.FromSeconds(20));
        }
        catch (AbandonedMutexException)
        {
            // The server holding it was ended; the turn is ours.
            return true;
        }
    }

    /// <summary>
    /// A file here that no server runs and that is the translator in the folder, byte for byte: it takes that one's
    /// place, where another version would undo an update. The other idle copies are deleted; what is not a copy made
    /// here stays.
    /// </summary>
    private static string? TakeSpare(string folder, string exe)
    {
        var current = FileStamp.Of(exe);
        string? spare = null;
        foreach (var file in Directory.GetFiles(folder, FilePrefix + "*"))
        {
            var whole = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            if (!whole && !file.EndsWith(PartialEnding, StringComparison.OrdinalIgnoreCase)) continue;
            if (whole && spare == null && FileStamp.Of(file) == current && !IsInUse(file) && HaveSameContent(file, exe))
            {
                spare = file;
                continue;
            }

            TryDelete(file);
        }

        return spare;
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A server runs it; a later one finds it idle.
        }
    }

    private static bool HaveSameContent(string one, string other)
    {
        using var first = File.OpenRead(one);
        using var second = File.OpenRead(other);
        if (first.Length != second.Length) return false;
        var a = new byte[1 << 20];
        var b = new byte[a.Length];
        while (true)
        {
            var read = first.ReadAtLeast(a, a.Length, throwOnEndOfStream: false);
            if (second.ReadAtLeast(b, b.Length, throwOnEndOfStream: false) != read || !a.AsSpan(0, read).SequenceEqual(b.AsSpan(0, read))) return false;
            if (read < a.Length) return true;
        }
    }

    /// <summary>A copy cut short must not be taken for the translator, so it has another name until it is whole.</summary>
    private static void CopyWhole(string from, string to)
    {
        var partial = Path.ChangeExtension(to, PartialEnding);
        File.Copy(from, partial);
        File.Move(partial, to);
    }

    /// <summary>Whether a program runs from the file (or holds it): it then cannot be opened for writing. Nothing is written.</summary>
    private static bool IsInUse(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private const string FilePrefix = "TulliusTranslator-";
    private const string PartialEnding = ".exe.partial";

    private static string NewPath(string folder) => Path.Combine(folder, $"{FilePrefix}{Guid.NewGuid():N}"[..^20] + ".exe");

    private static string MutexName(string folder)
        => @"Local\TulliusTranslator.ReplaceableExe." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).ToUpperInvariant())))[..16];
}
