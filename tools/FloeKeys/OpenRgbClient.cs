using System.Net.Sockets;
using System.Text;

namespace Floe.Keys;

/// <summary>A keyboard as OpenRGB describes it: its LEDs and where each sits in the key grid.</summary>
public sealed record RgbKeyboard(int Index, string Name, bool IsKeyboard, string[] Leds, int Rows, int Columns, int[] Matrix, string Location = "")
{
    /// <summary>The LED under (row, column), or -1 where the grid has no key.</summary>
    public int At(int row, int column) => Matrix[(row * Columns) + column];
}

/// <summary>
/// Just enough of the OpenRGB SDK protocol (version 3) to find a keyboard, put it in its direct mode and stream
/// colours to it. Every frame waits for the server's answer to a small request sent right after it, so frames never
/// pile up in the socket when the device is slower than the caller.
/// </summary>
public sealed class OpenRgbClient : IDisposable, IKeyLights
{
    private const uint Protocol = 3;
    private const uint RequestControllerCount = 0, RequestControllerData = 1, RequestProtocolVersion = 40, SetClientName = 50, RescanDevices = 140;
    private const uint UpdateLeds = 1050, SetCustomMode = 1100, DeviceListUpdated = 100;
    private const uint KeyboardType = 5;

    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;

    public OpenRgbClient(string host = "127.0.0.1", int port = 6742, string name = "Floe Keys")
    {
        _tcp = new TcpClient { NoDelay = true };
        _tcp.Connect(host, port);
        _stream = _tcp.GetStream();
        _stream.ReadTimeout = 5000;
        Send(0, SetClientName, Encoding.UTF8.GetBytes(name + "\0"));
        Send(0, RequestProtocolVersion, BitConverter.GetBytes(Protocol));
        Receive(RequestProtocolVersion);
    }

    public void Dispose() => _tcp.Dispose();

    public int Count()
    {
        Send(0, RequestControllerCount, Array.Empty<byte>());
        return BitConverter.ToInt32(Receive(RequestControllerCount));
    }

    /// <summary>Every device OpenRGB has that lays its LEDs out in a key grid.</summary>
    public List<RgbKeyboard> Grids()
    {
        var found = new List<RgbKeyboard>();
        int count = Count();
        for (int i = 0; i < count; i++)
        {
            Send((uint)i, RequestControllerData, BitConverter.GetBytes(Protocol));
            if (Parse(i, Receive(RequestControllerData)) is { } grid) found.Add(grid);
        }

        return found;
    }

    /// <summary>The keyboard whose name contains <paramref name="match"/>; with none given, the first keyboard with a key grid.</summary>
    public RgbKeyboard? Find(string? match) => match is null
        ? Grids().FirstOrDefault(k => k.IsKeyboard)
        : Grids().FirstOrDefault(k => k.Name.Contains(match, StringComparison.OrdinalIgnoreCase));

    /// <summary>Asks OpenRGB to look for its devices again (a keyboard plugged back in); it answers with a device-list change.</summary>
    public void Rescan() => Send(0, RescanDevices, Array.Empty<byte>());

    public void Direct(RgbKeyboard keyboard) => Send((uint)keyboard.Index, SetCustomMode, Array.Empty<byte>());

    /// <summary>Sends one colour per LED (r, g, b) and waits until the server has taken it.</summary>
    public void Show(RgbKeyboard keyboard, ReadOnlySpan<byte> rgb)
    {
        int leds = rgb.Length / 3;
        var body = new byte[4 + 2 + (leds * 4)];
        BitConverter.TryWriteBytes(body.AsSpan(0), body.Length);
        BitConverter.TryWriteBytes(body.AsSpan(4), (ushort)leds);
        for (int i = 0; i < leds; i++)
        {
            body[6 + (i * 4)] = rgb[i * 3];
            body[7 + (i * 4)] = rgb[(i * 3) + 1];
            body[8 + (i * 4)] = rgb[(i * 3) + 2];
        }

        Send((uint)keyboard.Index, UpdateLeds, body);
        Count();
    }

    private void Send(uint device, uint id, byte[] data)
    {
        var packet = new byte[16 + data.Length];
        "ORGB"u8.CopyTo(packet);
        BitConverter.TryWriteBytes(packet.AsSpan(4), device);
        BitConverter.TryWriteBytes(packet.AsSpan(8), id);
        BitConverter.TryWriteBytes(packet.AsSpan(12), data.Length);
        data.CopyTo(packet, 16);
        _stream.Write(packet);
    }

    private byte[] Receive(uint id)
    {
        while (true)
        {
            var header = ReadExactly(16);
            if (header[0] != 'O' || header[1] != 'R' || header[2] != 'G' || header[3] != 'B') throw new IOException("OpenRGB: bad packet");
            uint got = BitConverter.ToUInt32(header, 8);
            var data = ReadExactly(BitConverter.ToInt32(header, 12));
            if (got == id) return data;
            // a keyboard came or went: the device indices may have moved, so start over with a fresh look
            if (got == DeviceListUpdated) throw new IOException("OpenRGB: the device list changed");
        }
    }

    private byte[] ReadExactly(int count)
    {
        var buffer = new byte[count];
        _stream.ReadExactly(buffer);
        return buffer;
    }

    private static RgbKeyboard? Parse(int index, byte[] d)
    {
        int o = 4;
        ushort U16() { var v = BitConverter.ToUInt16(d, o); o += 2; return v; }
        uint U32() { var v = BitConverter.ToUInt32(d, o); o += 4; return v; }
        string Str() { int n = U16(); var s = Encoding.UTF8.GetString(d, o, n).TrimEnd('\0'); o += n; return s; }

        bool keyboard = U32() == KeyboardType;
        string name = Str();
        for (int i = 0; i < 4; i++) Str(); // vendor, description, version, serial
        string location = Str();
        int modes = U16();
        U32(); // active mode
        for (int m = 0; m < modes; m++)
        {
            Str();
            o += 4 * 12; // value, flags, speed/brightness/colour ranges, speed, brightness, direction, colour mode
            int colours = U16();
            o += 4 * colours;
        }

        int zones = U16();
        int rows = 0, columns = 0, offset = 0;
        int[]? matrix = null;
        for (int z = 0; z < zones; z++)
        {
            Str();
            o += 4 * 3; // type, leds min, leds max
            uint count = U32();
            if (U16() > 0)
            {
                int h = (int)U32(), w = (int)U32();
                var cells = new int[h * w];
                for (int i = 0; i < cells.Length; i++)
                {
                    uint v = U32();
                    cells[i] = v == uint.MaxValue ? -1 : (int)v + offset;
                }

                if (matrix is null) (rows, columns, matrix) = (h, w, cells);
            }

            offset += (int)count;
        }

        int ledCount = U16();
        var leds = new string[ledCount];
        for (int i = 0; i < ledCount; i++)
        {
            leds[i] = Str();
            U32();
        }

        return matrix is null ? null : new RgbKeyboard(index, name, keyboard, leds, rows, columns, matrix, location);
    }
}
