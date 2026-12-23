using System.Runtime.InteropServices;

namespace Floe.Core.Interop;

public static class WindowActivator
{
    private const int SwRestore = 9;
    private const int SwMinimize = 6;
    private const uint InputMouse = 0;
    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x0008;
    // no move, no size, no activation, and never waiting for a busy window
    private const uint RaiseFlags = 0x0001 | 0x0002 | 0x0010 | 0x4000;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, ref Input input, int size);

    [DllImport("user32.dll")]
    private static extern bool IsHungAppWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int capacity);

    // INPUT with its MOUSEINPUT arm, the largest of the union
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public UIntPtr Extra;
    }

    /// <summary>
    /// The foreground window when it belongs to the same app as one of <paramref name="windows"/> (same window, or
    /// same process), else zero.
    /// </summary>
    public static IntPtr ForegroundAmong(IReadOnlyList<IntPtr> windows)
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || windows.Count == 0)
        {
            return IntPtr.Zero;
        }

        if (windows.Contains(foreground))
        {
            return foreground;
        }

        GetWindowThreadProcessId(foreground, out var foregroundProcess);
        foreach (var window in windows)
        {
            GetWindowThreadProcessId(window, out var process);
            if (process != 0 && process == foregroundProcess)
            {
                return foreground;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>Minimises <paramref name="hwnd"/>, handing the foreground to the window under it.</summary>
    public static void Minimize(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, SwMinimize);
        }
    }

    public static bool Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SwRestore);
        }

        var foreground = GetForegroundWindow();
        if (foreground == hwnd)
        {
            return true;
        }

        // A click on the dock normally carries the right to change the foreground.
        if (TrySetForeground(hwnd))
        {
            return true;
        }

        // Windows held it back: an empty mouse event makes this process the source of the last input, which grants the
        // right again. (A tapped Alt did this before, but it also put the app in front into its menu, and Windows
        // refuses every foreground change while a menu is active.)
        var nothing = new Input { Type = InputMouse };
        SendInput(1, ref nothing, Marshal.SizeOf<Input>());
        if (TrySetForeground(hwnd))
        {
            return true;
        }

        // Share the input state of the window in front. Never with a hung one: the dock would hang along with it.
        var current = GetCurrentThreadId();
        var foregroundThread = GetWindowThreadProcessId(foreground, out _);
        if (foregroundThread != 0 && foregroundThread != current && !IsHungAppWindow(foreground)
            && AttachThreadInput(current, foregroundThread, true))
        {
            try
            {
                if (!IsHungAppWindow(hwnd))
                {
                    BringWindowToTop(hwnd);
                }

                SetForegroundWindow(hwnd);
            }
            finally
            {
                AttachThreadInput(current, foregroundThread, false);
            }

            if (GetForegroundWindow() == hwnd)
            {
                return true;
            }
        }

        SwitchToThisWindow(hwnd, true);
        return GetForegroundWindow() == hwnd;
    }

    /// <summary>
    /// Last resort when the foreground stays refused: lifts the window above the others without focusing it, so a click
    /// on the dock at least shows it. A window that is always on top is left as it is.
    /// </summary>
    public static void Raise(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || (GetWindowLong(hwnd, GwlExStyle) & WsExTopmost) != 0)
        {
            return;
        }

        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, RaiseFlags);
        SetWindowPos(hwnd, HwndNoTopmost, 0, 0, 0, 0, RaiseFlags);
    }

    /// <summary>What stood in the way, for the log.</summary>
    public static string Describe(IntPtr hwnd)
    {
        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out var process);
        var name = new System.Text.StringBuilder(128);
        GetClassName(foreground, name, name.Capacity);
        return $"foreground={foreground} pid={process} class={name} foregroundHung={IsHungAppWindow(foreground)} targetHung={IsHungAppWindow(hwnd)}";
    }

    private static bool TrySetForeground(IntPtr hwnd)
    {
        SetForegroundWindow(hwnd);
        return GetForegroundWindow() == hwnd;
    }
}
