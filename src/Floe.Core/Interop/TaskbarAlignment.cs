using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Floe.Core.Interop;

/// <summary>
/// Earlier docks turned the taskbar's alignment left while they ran (Defender flagged that registry write), keeping
/// the value Windows had under Floe's own key. Floe One no longer writes it: the Start menu is slid over the dock's
/// start button instead (<see cref="StartMenuPlacer"/>). This puts the kept value back once and forgets it.
/// </summary>
public static class TaskbarAlignment
{
    private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string AlignValue = "TaskbarAl";
    private const string FloeKey = @"Software\Floe";
    private const string SavedSuffix = ".TaskbarAlBefore";

    // Windows 11 aligns to the middle when the value is missing
    private const int Centre = 1;

    private const int HwndBroadcast = 0xFFFF;
    private const int WmSettingChange = 0x001A;
    private const int SmtoAbortIfHung = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, string lParam, int flags, int timeout, out IntPtr result);

    /// <summary>
    /// The value an older dock kept, if any, goes back to Windows and every kept value is deleted. The docks Floe One
    /// replaced come first: a Floe One that ran before this change saved what they had already turned left.
    /// Returns what was done, for the log, or null when there was nothing to restore.
    /// </summary>
    public static string? RestoreOnce(IReadOnlyList<string> legacyProducts, string product)
    {
        try
        {
            using var floe = Registry.CurrentUser.OpenSubKey(FloeKey, writable: true);
            if (floe is null) return null;
            var names = floe.GetValueNames().Where(n => n.EndsWith(SavedSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
            if (names.Count == 0) return null;

            int? saved = null;
            foreach (var name in legacyProducts.Append(product))
            {
                if (floe.GetValue(name + SavedSuffix) is int value)
                {
                    saved = value;
                    break;
                }
            }

            foreach (var name in names) floe.DeleteValue(name, false);
            if (saved is null) return $"forgot {names.Count} kept alignment(s)";

            using var explorer = Registry.CurrentUser.CreateSubKey(ExplorerKey);
            var current = explorer.GetValue(AlignValue) is int now ? now : Centre;
            if (current == saved.Value) return $"alignment already {saved.Value}, forgot {names.Count} kept value(s)";

            explorer.SetValue(AlignValue, saved.Value, RegistryValueKind.DWord);
            SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "TraySettings", SmtoAbortIfHung, 500, out _);
            return $"alignment {current} -> {saved.Value}, forgot {names.Count} kept value(s)";
        }
        catch (Exception ex)
        {
            return $"restore failed: {ex.Message}";
        }
    }
}
