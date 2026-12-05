using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Floe.Core.Interop;

/// <summary>
/// Slides the Windows Start menu sideways so it opens over a point of our choosing (the dock's start button), the way
/// <see cref="QuickSettings"/> moves its flyout. Nothing is written anywhere: the window is only moved while it is open,
/// so it works however Start was opened (the dock's button, the Win key, Ctrl+Esc). Its height stays Windows' own.
/// </summary>
public static class StartMenuPlacer
{
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const string HostProcess = "StartMenuExperienceHost";

    private static int _busy;

    /// <summary>The window that just came to the front belongs to the Start menu.</summary>
    public static bool IsStartMenu(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName.Equals(HostProcess, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Centres the Start window on <paramref name="centerX"/> (physical px), clamped to its monitor. The shell may still
    /// be animating it in, so the move is repeated until the window stays put; <paramref name="log"/> hears the outcome.
    /// </summary>
    public static void MoveTo(IntPtr hwnd, int centerX, Action<string> log)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                Move(hwnd, centerX, log);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        });
    }

    private static void Move(IntPtr hwnd, int centerX, Action<string> log)
    {
        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        int? from = null;
        var target = 0;
        var size = string.Empty;
        var moves = 0;
        var settled = 0;

        // ~600 ms: long enough to outlast the opening animation, short enough to never fight a closed menu
        for (var attempt = 0; attempt < 40; attempt++)
        {
            if (!IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var rect))
            {
                Thread.Sleep(15);
                continue;
            }

            var width = rect.Right - rect.Left;
            if (width <= 0)
            {
                Thread.Sleep(15);
                continue;
            }

            from ??= rect.Left;
            size = $"{width}x{rect.Bottom - rect.Top} at y {rect.Top}";
            target = centerX - (width / 2);
            var monitor = MonitorFromWindow(hwnd, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                target = Math.Clamp(target, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - width));
            }

            if (rect.Left == target)
            {
                // three quiet looks in a row: the shell is done placing it
                if (++settled >= 3) break;
            }
            else
            {
                settled = 0;
                if (moves >= 8)
                {
                    log($"start menu: shell keeps moving it back ({name}, at {rect.Left}, wanted {target})");
                    return;
                }

                if (!SetWindowPos(hwnd, IntPtr.Zero, target, rect.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate))
                {
                    log($"start menu: move refused ({name}, error {Marshal.GetLastWin32Error()})");
                    return;
                }

                moves++;
            }

            Thread.Sleep(15);
        }

        log(from is null
            ? $"start menu: window never showed ({name})"
            : $"start menu: moved {from} -> {target} ({name}, {size}, {moves} move(s))");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
