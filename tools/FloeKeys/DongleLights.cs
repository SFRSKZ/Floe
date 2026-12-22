using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Floe.Keys;

/// <summary>Where the key colours go: OpenRGB (the keyboard on its cable) or straight to the 2.4G dongle.</summary>
public interface IKeyLights
{
    /// <summary>Takes the keyboard over from its own effect.</summary>
    void Direct(RgbKeyboard keyboard);

    /// <summary>One colour per LED (r, g, b).</summary>
    void Show(RgbKeyboard keyboard, ReadOnlySpan<byte> rgb);
}

/// <summary>
/// The AULA F75 through its 2.4G dongle (3554:FA09), which OpenRGB does not know. Found by watching AULA's own
/// program (OemDrv.exe) stream its music effect, 20.12.2026:
/// <code>13 88 N i L data… sum</code>
/// 20-byte output reports with report id 0x13 on the dongle's vendor collection (usage page FF02, MI_01 Col01).
/// 0x88 is a live frame; N is the frame's packet count, i the packet number, L is 0x10 | the data bytes (at most 14),
/// the last byte is the sum of the 19 before it. The frame's data, cut into packets, is a list of groups
/// <c>r g b count led…</c>: every LED in the group takes that colour, LEDs in no group go dark. LED = column * 6 + row
/// (Esc 0, ` 1, Tab 2 …, F1 12): the same 15 x 6 grid OpenRGB gives the cable.
/// The radio is the limit: packets closer than ~10 ms apart get lost (more so while typing, the key presses share it),
/// and a frame with a packet missing is not shown. So the colours are pooled into a few groups and dark keys are left
/// out, to keep a frame to a handful of packets. Without a frame for a while the keyboard goes back to its own effect,
/// so an unchanged frame is sent again now and then.
/// </summary>
public sealed class DongleLights : IKeyLights, IDisposable
{
    public const string VidPid = "VID_3554&PID_FA09";

    /// <summary>The same keyboard on its cable, where OpenRGB drives it.</summary>
    public const string WiredVidPid = "VID_258A&PID_010C";
    private const string Collection = "vid_3554&pid_fa09&mi_01&col01";
    private const int Columns = 15, Rows = 6;

    private readonly SafeFileHandle _hid;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly byte[] _sent = new byte[Columns * Rows * 3];
    private double _lastPacket, _lastFrame = -10;

    /// <summary>Time between two packets, seconds.</summary>
    public double Gap { get; set; } = .010;

    /// <summary>The most packets one frame may take; colours are pooled until it fits.</summary>
    public int MaxPackets { get; set; } = 7;

    /// <summary>The keyboard as a grid, as if OpenRGB had described it.</summary>
    public RgbKeyboard Keyboard { get; }

    private DongleLights(SafeFileHandle hid, string path)
    {
        _hid = hid;
        var matrix = new int[Rows * Columns];
        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Columns; c++) matrix[(r * Columns) + c] = (c * Rows) + r;
        }

        Keyboard = new RgbKeyboard(-1, "AULA F75 (2.4G dongle)", true, Enumerable.Repeat("", Rows * Columns).ToArray(), Rows, Columns, matrix, path);
        timeBeginPeriod(1);    // 10 ms sleeps that are 10 ms, not 15.6
    }

    /// <summary>Whether the dongle is plugged in.</summary>
    public static bool Present() => HidPaths().Any(p => p.Contains(Collection, StringComparison.OrdinalIgnoreCase));

    /// <summary>The dongle, if it is plugged in; null otherwise.</summary>
    public static DongleLights? Open()
    {
        foreach (string path in HidPaths())
        {
            if (!path.Contains(Collection, StringComparison.OrdinalIgnoreCase)) continue;
            var handle = CreateFileW(path, GenericWrite | GenericRead, 3, 0, OpenExisting, 0, 0);
            if (handle.IsInvalid) continue;
            return new DongleLights(handle, path);
        }

        return null;
    }

    public void Dispose()
    {
        _hid.Dispose();
        timeEndPeriod(1);
    }

    public void Direct(RgbKeyboard keyboard) => _lastFrame = -10;

    public void Show(RgbKeyboard keyboard, ReadOnlySpan<byte> rgb)
    {
        double now = _clock.Elapsed.TotalSeconds;
        bool same = rgb.Length == _sent.Length && rgb.SequenceEqual(_sent);
        // nothing new: only a reminder now and then, so the keyboard does not fall back to its own effect
        if (same && now - _lastFrame < .4) return;
        rgb[..Math.Min(rgb.Length, _sent.Length)].CopyTo(_sent);
        _lastFrame = now;
        var data = Encode(rgb, MaxPackets * 14);
        int packets = Math.Max(1, (data.Count + 13) / 14);
        var report = new byte[20];
        for (int p = 0; p < packets; p++)
        {
            Array.Clear(report);
            int n = Math.Min(14, data.Count - (p * 14));
            report[0] = 0x13;
            report[1] = 0x88;
            report[2] = (byte)packets;
            report[3] = (byte)p;
            report[4] = (byte)(0x10 | n);
            for (int i = 0; i < n; i++) report[5 + i] = data[(p * 14) + i];
            int sum = 0;
            for (int i = 0; i < 19; i++) sum += report[i];
            report[19] = (byte)sum;
            Pace();
            if (!WriteFile(_hid, report, report.Length, out _, 0)) throw new IOException($"the dongle took no packet (error {Marshal.GetLastWin32Error()})");
            _lastPacket = _clock.Elapsed.TotalSeconds;
        }
    }

    private void Pace()
    {
        while (_clock.Elapsed.TotalSeconds - _lastPacket < Gap) Thread.Sleep(1);
    }

    /// <summary>The groups <c>r g b count led…</c>, at most <paramref name="budget"/> bytes; dark LEDs are left out.</summary>
    public static List<byte> Encode(ReadOnlySpan<byte> rgb, int budget)
    {
        // first pass: LEDs whose colours round to the same 32-step cell share a group
        var groups = new List<Group>();
        var byCell = new Dictionary<int, Group>();
        for (int led = 0; led < rgb.Length / 3; led++)
        {
            int r = rgb[led * 3], g = rgb[(led * 3) + 1], b = rgb[(led * 3) + 2];
            if (Math.Max(r, Math.Max(g, b)) < 6) continue;
            int cell = ((r >> 5) << 6) | ((g >> 5) << 3) | (b >> 5);
            if (!byCell.TryGetValue(cell, out var group)) groups.Add(byCell[cell] = group = new Group());
            group.Add(led, r, g, b);
        }

        // too many bytes: the smallest group joins the group nearest its colour, until the frame fits
        while (groups.Count > 1 && Bytes(groups) > budget)
        {
            var small = groups.MinBy(x => x.Leds.Count)!;
            groups.Remove(small);
            var near = groups.MinBy(x => x.Distance(small))!;
            near.Take(small);
        }

        var data = new List<byte>();
        foreach (var group in groups)
        {
            // a group that alone is longer than the budget (every key lit) is cut short rather than sent in vain
            var (r, g, b) = group.Colour;
            int count = Math.Min(group.Leds.Count, Math.Min(255, budget - data.Count - 4));
            if (count <= 0) break;
            data.Add(r);
            data.Add(g);
            data.Add(b);
            data.Add((byte)count);
            for (int i = 0; i < count; i++) data.Add((byte)group.Leds[i]);
        }

        return data;
    }

    private static int Bytes(List<Group> groups) => groups.Sum(x => 4 + x.Leds.Count);

    private sealed class Group
    {
        public readonly List<int> Leds = new();
        private long _r, _g, _b;

        public void Add(int led, int r, int g, int b)
        {
            Leds.Add(led);
            _r += r;
            _g += g;
            _b += b;
        }

        public void Take(Group other)
        {
            Leds.AddRange(other.Leds);
            _r += other._r;
            _g += other._g;
            _b += other._b;
        }

        public (byte R, byte G, byte B) Colour => ((byte)(_r / Leds.Count), (byte)(_g / Leds.Count), (byte)(_b / Leds.Count));

        public int Distance(Group other)
        {
            var (r, g, b) = Colour;
            var (r2, g2, b2) = other.Colour;
            return ((r - r2) * (r - r2)) + ((g - g2) * (g - g2)) + ((b - b2) * (b - b2));
        }
    }

    private static IEnumerable<string> HidPaths()
    {
        var hid = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        if (CM_Get_Device_Interface_List_SizeW(out uint size, ref hid, null, 0) != 0 || size <= 1) yield break;
        var buffer = new char[size];
        if (CM_Get_Device_Interface_ListW(ref hid, null, buffer, size, 0) != 0) yield break;
        foreach (string path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)) yield return path;
    }

    private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, OpenExisting = 3;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(SafeFileHandle file, byte[] buffer, int count, out int written, nint overlapped);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid guid, string? device, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string? device, char[] buffer, uint size, uint flags);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint period);
}
