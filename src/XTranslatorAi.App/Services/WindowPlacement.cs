using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace XTranslatorAi.App.Services;

/// <summary>A rectangle in WPF units (pixels at 96 dpi).</summary>
public readonly record struct WindowBounds(double Left, double Top, double Width, double Height);

/// <summary>Where the window was when it closed: its normal place, and whether it filled the screen.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized)
{
    [JsonIgnore]
    public WindowBounds Bounds => new(Left, Top, Width, Height);
}

/// <summary>
/// Puts the window inside the screen it opens on. It always opened at 1400×900 in the middle: on a 1920×1080 screen at
/// 125% (816 high without the taskbar) the title bar was above the screen and the status bar under the taskbar, and a
/// size chosen by hand was gone on the next start.
/// </summary>
public static class WindowPlacer
{
    public const double DefaultWidth = 1400;
    public const double DefaultHeight = 900;

    /// <summary>The place for the window: as it was left, or in the middle, and in both cases wholly in the work area.</summary>
    public static WindowBounds Fit(WindowBounds? saved, WindowBounds workArea)
    {
        var width = Math.Min(saved?.Width ?? DefaultWidth, workArea.Width);
        var height = Math.Min(saved?.Height ?? DefaultHeight, workArea.Height);
        var left = saved?.Left ?? workArea.Left + (workArea.Width - width) / 2;
        var top = saved?.Top ?? workArea.Top + (workArea.Height - height) / 2;
        return new WindowBounds(
            Within(left, workArea.Left, workArea.Left + workArea.Width - width),
            Within(top, workArea.Top, workArea.Top + workArea.Height - height),
            width,
            height);
    }

    // Not Math.Clamp, which throws when the end lies before the start: a window as large as the screen has both at the
    // same place, and on a screen that starts at a fraction the end comes out a rounding error short of it.
    private static double Within(double value, double start, double end) => Math.Max(start, Math.Min(value, end));

    public static void Place(Window window, WindowPlacement? saved)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        if (WorkAreaFor(saved?.Bounds, dpi) is not { } workArea)
        {
            return;
        }

        // A screen smaller than the smallest useful window still shows all of it.
        window.MinWidth = Math.Min(window.MinWidth, workArea.Width);
        window.MinHeight = Math.Min(window.MinHeight, workArea.Height);
        var bounds = Fit(saved?.Bounds, workArea);
        window.Left = bounds.Left;
        window.Top = bounds.Top;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        if (saved?.Maximized == true) window.WindowState = WindowState.Maximized;
    }

    public static WindowPlacement Read(Window window)
    {
        // A maximized or minimized window's own size is not the one to come back to.
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;
        return new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized);
    }

    // The screen the window was on (or the nearest one left, when that is unplugged), else the one the pointer is on.
    private static WindowBounds? WorkAreaFor(WindowBounds? saved, DpiScale dpi)
    {
        IntPtr monitor;
        if (saved is { } at)
        {
            var rect = new NativeRect
            {
                Left = (int)(at.Left * dpi.DpiScaleX), Top = (int)(at.Top * dpi.DpiScaleY),
                Right = (int)((at.Left + at.Width) * dpi.DpiScaleX), Bottom = (int)((at.Top + at.Height) * dpi.DpiScaleY),
            };
            monitor = MonitorFromRect(ref rect, MonitorDefaultToNearest);
        }
        else
        {
            GetCursorPos(out var pointer);
            monitor = MonitorFromPoint(pointer, MonitorDefaultToNearest);
        }

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
        var work = info.Work;
        return new WindowBounds(work.Left / dpi.DpiScaleX, work.Top / dpi.DpiScaleY,
            (work.Right - work.Left) / dpi.DpiScaleX, (work.Bottom - work.Top) / dpi.DpiScaleY);
    }

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}

/// <summary>
/// Keeps the window's place in window.json, apart from settings.json: that file holds the API keys, and closing the
/// window is no reason to write it.
/// </summary>
public sealed class WindowPlacementStore
{
    private readonly string _path;

    public WindowPlacementStore(string? path = null)
        => _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TulliusTranslator", "window.json");

    /// <summary>The place kept last; null when there is none or it cannot be used, and the window opens in the middle.</summary>
    public WindowPlacement? Load()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            var kept = JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(_path));
            return kept != null && IsUsable(kept) ? kept : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Write($"WARN 창 위치를 읽지 못했습니다: {ex.Message}");
            return null;
        }
    }

    public void Save(WindowPlacement placement)
    {
        if (!IsUsable(placement)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            File.WriteAllText(_path, JsonSerializer.Serialize(placement));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"WARN 창 위치를 저장하지 못했습니다: {ex.Message}");
        }
    }

    private static bool IsUsable(WindowPlacement p)
        => double.IsFinite(p.Left) && double.IsFinite(p.Top) && double.IsFinite(p.Width) && double.IsFinite(p.Height)
           && p.Width > 0 && p.Height > 0;
}
