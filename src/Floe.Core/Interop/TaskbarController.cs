using System.Runtime.InteropServices;

namespace Floe.Core.Interop;

public static class TaskbarController
{
    private const int SwHide = 0;
    private const int SwShow = 5;

    private const string PrimaryClass = "Shell_TrayWnd";
    private const string SecondaryClass = "Shell_SecondaryTrayWnd";

    // re-scan occasionally so a monitor hot-plugged after caching still gets hidden
    private const long RescanMs = 5000;

    private static IntPtr[] _cached = Array.Empty<IntPtr>();
    private static long _cachedAt;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private const uint AbmGetState = 4;
    private const uint AbmSetState = 10;
    private const int AbsAutoHide = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public uint CallbackMessage;
        public uint Edge;
        public ScreenInput.Rect Rect;
        public IntPtr Param;
    }

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);

    private static IntPtr[] TaskbarWindows()
    {
        var stale = _cached.Length == 0 || Environment.TickCount64 - _cachedAt > RescanMs;
        if (!stale)
        {
            foreach (var handle in _cached)
            {
                if (!IsWindow(handle))
                {
                    stale = true;
                    break;
                }
            }
        }

        if (!stale)
        {
            return _cached;
        }

        var found = new List<IntPtr>();
        var primary = FindWindow(PrimaryClass, null);
        if (primary != IntPtr.Zero)
        {
            found.Add(primary);
        }

        var secondary = IntPtr.Zero;
        while ((secondary = FindWindowEx(IntPtr.Zero, secondary, SecondaryClass, null)) != IntPtr.Zero)
        {
            found.Add(secondary);
        }

        _cached = found.ToArray();
        _cachedAt = Environment.TickCount64;
        return _cached;
    }

    public static void Hide()
    {
        foreach (var taskbar in TaskbarWindows())
        {
            ShowWindow(taskbar, SwHide);
        }
    }

    public static void Show()
    {
        foreach (var taskbar in TaskbarWindows())
        {
            ShowWindow(taskbar, SwShow);
        }
    }

    /// <summary>
    /// A taskbar hidden by <see cref="Hide"/> keeps its strip of the work area, and maximized windows stop above an
    /// empty band. Switched to hiding itself, the shell gives that strip to the windows. The switch is Windows' own
    /// setting, so <paramref name="note"/> (a file) remembers that it was made here: only then is it taken back, also by
    /// the next start after a run that was killed.
    /// </summary>
    public static void YieldSpace(bool yield, string note)
    {
        try
        {
            var taskbar = FindWindow(PrimaryClass, null);
            if (taskbar == IntPtr.Zero) return;
            var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>(), Window = taskbar };
            var state = (int)SHAppBarMessage(AbmGetState, ref data);
            if (yield)
            {
                if ((state & AbsAutoHide) != 0) return;
                Directory.CreateDirectory(Path.GetDirectoryName(note)!);
                File.WriteAllText(note, "The dock switched the Windows taskbar to hiding itself; it switches it back when it leaves.");
                data.Param = state | AbsAutoHide;
                SHAppBarMessage(AbmSetState, ref data);
            }
            else if (File.Exists(note))
            {
                data.Param = state & ~AbsAutoHide;
                SHAppBarMessage(AbmSetState, ref data);
                File.Delete(note);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // without the note the switch could not be taken back: it is not made
        }
    }

    public static bool IsHidden()
    {
        var any = false;
        var hidden = true;

        foreach (var taskbar in TaskbarWindows())
        {
            any = true;
            if (IsWindowVisible(taskbar))
            {
                hidden = false;
            }
        }

        return any && hidden;
    }
}
