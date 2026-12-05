using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Floe.Core.Interop;

public static class WindowFinder
{
    private const uint GwOwner = 4;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Button",
    };

    public static IntPtr FindMainWindow(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return IntPtr.Zero;
        }

        var processIds = new HashSet<uint>();
        foreach (var process in Process.GetProcessesByName(processName))
        {
            try
            {
                processIds.Add((uint)process.Id);
            }
            catch
            {
                // the process may exit while enumerating
            }
        }

        if (processIds.Count == 0)
        {
            return IntPtr.Zero;
        }

        var result = IntPtr.Zero;

        EnumWindows((hWnd, _) =>
        {
            GetWindowThreadProcessId(hWnd, out var pid);
            if (!processIds.Contains(pid) || !IsWindowVisible(hWnd))
            {
                return true;
            }

            if (GetWindow(hWnd, GwOwner) != IntPtr.Zero || GetWindowTextLength(hWnd) == 0)
            {
                return true;
            }

            if (IgnoredClasses.Contains(GetWindowClass(hWnd)))
            {
                return true;
            }

            result = hWnd;
            return false;
        }, IntPtr.Zero);

        return result;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

    /// <summary>
    /// Whether the process behind <paramref name="hWnd"/> runs elevated (as admin). A process whose token we may not
    /// even read counts as elevated: that is what keeps a normal process from bringing its window forward.
    /// </summary>
    public static bool IsElevated(IntPtr hWnd)
    {
        GetWindowThreadProcessId(hWnd, out var pid);
        if (pid == 0)
        {
            return false;
        }

        const uint QueryLimited = 0x1000, TokenQuery = 0x0008;
        const int TokenElevation = 20;
        var process = OpenProcess(QueryLimited, false, pid);
        if (process == IntPtr.Zero)
        {
            return true;
        }

        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token))
            {
                return true;
            }

            try
            {
                return GetTokenInformation(token, TokenElevation, out var elevated, sizeof(int), out _) && elevated != 0;
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string GetWindowClass(IntPtr hWnd)
    {
        var buffer = new StringBuilder(256);
        GetClassName(hWnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }
}
