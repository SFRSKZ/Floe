using System.Runtime.InteropServices;

namespace Floe.Keys;

/// <summary>
/// The USB devices plugged in right now, as Windows lists them. OpenRGB does not look again on its own when a keyboard
/// is pulled out and plugged back in: it keeps writing to the gone one. Floe Keys watches this list and asks OpenRGB
/// to look again when its keyboard comes back.
/// </summary>
public static class UsbDevices
{
    private const uint FilterEnumerator = 0x1, FilterPresent = 0x100;

    /// <summary>Every present USB device id (USB\VID_xxxx&amp;PID_xxxx\...), upper case, one string.</summary>
    public static string Present()
    {
        try
        {
            if (CM_Get_Device_ID_List_SizeW(out uint size, "USB", FilterEnumerator | FilterPresent) != 0 || size == 0) return "";
            var buffer = new char[size];
            if (CM_Get_Device_ID_ListW("USB", buffer, size, FilterEnumerator | FilterPresent) != 0) return "";
            return new string(buffer).ToUpperInvariant();   // invariant: a Turkish upper case would turn "vid" into "VİD"
        }
        catch
        {
            return "";
        }
    }

    /// <summary>"VID_258A&amp;PID_010C" out of an OpenRGB location such as "HID: \\?\hid#vid_258a&amp;pid_010c&amp;mi_01...", or "".</summary>
    public static string VidPid(string location)
    {
        var m = System.Text.RegularExpressions.Regex.Match(location, @"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return m.Success ? $"VID_{m.Groups[1].Value}&PID_{m.Groups[2].Value}".ToUpperInvariant() : "";
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, uint length, uint flags);
}
