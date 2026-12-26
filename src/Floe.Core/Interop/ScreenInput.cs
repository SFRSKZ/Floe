using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Floe.Core.Interop;

public static class ScreenInput
{
    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const uint MonitorDefaultToPrimary = 1;
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    public static (int X, int Y) GetCursorPosition()
        => GetCursorPos(out var point) ? (point.X, point.Y) : (0, 0);

    public static int PrimaryScreenWidth => GetSystemMetrics(SmCxScreen);

    public static int PrimaryScreenHeight => GetSystemMetrics(SmCyScreen);

    public static bool TryGetWindowRect(IntPtr hwnd, out Rect rect)
        => GetWindowRect(hwnd, out rect);

    /// <summary>Monitor that currently contains the window (primary when it has no window yet).</summary>
    public static IntPtr GetMonitorForWindow(IntPtr hwnd)
        => hwnd == IntPtr.Zero
            ? MonitorFromWindow(hwnd, MonitorDefaultToPrimary)
            : MonitorFromWindow(hwnd, MonitorDefaultToNearest);

    public static IntPtr GetForegroundMonitor()
    {
        var foreground = GetForegroundWindow();
        return foreground == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(foreground, MonitorDefaultToNearest);
    }

    public static bool TryGetMonitorInfo(IntPtr monitor, out MonitorInfo info)
    {
        info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info);
    }

    /// <summary>Effective DPI scale (1.0 at 96 DPI) of the monitor the window is on.</summary>
    public static double GetDpiScale(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return 1.0;
        }

        try
        {
            var dpi = GetDpiForWindow(hwnd);
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    public static int GetIdleMilliseconds()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info))
        {
            return 0;
        }

        var elapsed = unchecked((uint)Environment.TickCount - info.Time);
        return (int)Math.Min(elapsed, int.MaxValue);
    }

    public static IntPtr GetForegroundHandle() => GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    public static bool IsWindowMinimized(IntPtr hwnd) => hwnd != IntPtr.Zero && IsIconic(hwnd);

    public static string GetForegroundProcessName()
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return string.Empty;
        }

        GetWindowThreadProcessId(foreground, out var processId);

        try
        {
            return Process.GetProcessById((int)processId).ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    public readonly record struct ForegroundInfo(string ProcessName, string Title, string Path, string AppId = "");

    public static ForegroundInfo GetForegroundInfo() => GetWindowInfo(GetForegroundWindow());

    public static ForegroundInfo GetWindowInfo(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return new ForegroundInfo(string.Empty, string.Empty, string.Empty);
        }

        // a UWP app's frame belongs to ApplicationFrameHost: name the app inside it, with its app id
        if (AppWindows.Describe(hwnd) is { } app)
        {
            return new ForegroundInfo(app.Name, GetWindowTitle(hwnd), app.Path, app.AppId);
        }

        GetWindowThreadProcessId(hwnd, out var processId);

        var name = string.Empty;
        try
        {
            name = Process.GetProcessById((int)processId).ProcessName;
        }
        catch
        {
            // process may have exited
        }

        return new ForegroundInfo(name, GetWindowTitle(hwnd), AppWindows.GetProcessPath(processId));
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    /// <summary>True when the desktop itself has the foreground, as after "Show desktop".</summary>
    public static bool IsDesktopForeground()
        => GetForegroundWindow() is var hwnd && hwnd != IntPtr.Zero && GetWindowClassName(hwnd) is "Progman" or "WorkerW";

    public static bool IsForegroundFullscreen() => IsForegroundFullscreen(IntPtr.Zero);

    /// <summary>
    /// True when the foreground window covers the whole monitor rect (caption or not).
    /// When <paramref name="monitor"/> is given, the window must also live on that monitor.
    /// </summary>
    public static bool IsForegroundFullscreen(IntPtr monitor)
        => ForegroundFills(monitor, out var foreground) && !IsShellOverlay(foreground);

    /// <summary>
    /// True while the snipping frame, the see-through sheet a screenshot tool lays over the whole monitor, has the
    /// foreground. The full-screen app under it has not left, so the dock must not come up over it.
    /// </summary>
    public static bool IsSnippingFrameForeground(IntPtr monitor)
        => ForegroundFills(monitor, out var foreground) && IsProcessOf(foreground, SnippingTools);

    private static bool ForegroundFills(IntPtr monitor, out IntPtr foreground)
    {
        foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || IsIconic(foreground))
        {
            return false;
        }

        var className = GetWindowClassName(foreground);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return false;
        }

        var foregroundMonitor = MonitorFromWindow(foreground, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero && foregroundMonitor != monitor)
        {
            return false;
        }

        var target = monitor != IntPtr.Zero ? monitor : foregroundMonitor;
        if (!TryGetMonitorInfo(target, out var info) || !GetWindowRect(foreground, out var rect))
        {
            return false;
        }

        return FillsScreen(rect, info.Monitor, IsZoomed(foreground));
    }

    /// <summary>
    /// Whether a window at <paramref name="rect"/> is a full-screen one. Where no bar takes room a merely maximized
    /// window covers the monitor too, but it hangs its frame over all four edges; a full-screen one ends on them.
    /// </summary>
    public static bool FillsScreen(Rect rect, Rect area, bool maximized)
    {
        const int tolerance = 2;
        if (maximized && rect.Left < area.Left - tolerance && rect.Top < area.Top - tolerance
            && rect.Right > area.Right + tolerance && rect.Bottom > area.Bottom + tolerance) return false;
        return rect.Left <= area.Left + tolerance
            && rect.Top <= area.Top + tolerance
            && rect.Right >= area.Right - tolerance
            && rect.Bottom >= area.Bottom - tolerance;
    }

    // Windows' own see-through overlays span the whole monitor while a flyout or the snipping frame is up; they are
    // not a full-screen app, and hiding the dock for them only made it blink
    private static readonly HashSet<string> ShellOverlays = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "SnippingTool", "ScreenClippingHost",
    };

    private static readonly HashSet<string> SnippingTools = new(StringComparer.OrdinalIgnoreCase) { "SnippingTool", "ScreenClippingHost" };

    /// <summary>True when the foreground window is one of the shell's overlays (Quick Settings, notifications, Start, Search, snipping).</summary>
    public static bool IsShellOverlayForeground() => IsShellOverlay(GetForegroundWindow());

    private static bool IsShellOverlay(IntPtr hwnd) => IsProcessOf(hwnd, ShellOverlays);

    private static bool IsProcessOf(IntPtr hwnd, HashSet<string> names)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var processId);
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return names.Contains(process.ProcessName);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(64);
        GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }
}
