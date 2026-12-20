using System.Runtime.InteropServices;

namespace Floe.Keys;

/// <summary>
/// Copies whatever Floe's visualizer draws onto the keys: the visualizer's own layer window is captured on its own
/// (PrintWindow, so the dock and its icons over it stay out), and each key takes the average colour of its share of
/// the strip. Works for every visualizer and follows whichever one is picked in Floe.
/// </summary>
public sealed class MirrorKeys : IDisposable
{
    private const string LayerClass = "FloeGpuLayer";

    private readonly RgbKeyboard _keys;
    private const float Saturation = 1.3f;

    /// <summary>How much of a key's share of the strip it looks at, from its middle: 1 is all of it.</summary>
    public float Slice { get; set; } = .3f;

    /// <summary>Average change of the key colours from one capture to the next, 0..255: how much the board moves.</summary>
    public float Motion { get; private set; }

    private byte[] _previous = Array.Empty<byte>();

    private readonly float[] _sum, _weighted, _weight;
    private readonly int[] _count;
    private IntPtr _window, _screenDc, _memoryDc, _bitmap, _bits;
    private int _width, _height;

    public MirrorKeys(RgbKeyboard keys)
    {
        _keys = keys;
        _sum = new float[keys.Leds.Length];
        _weighted = new float[keys.Leds.Length * 3];
        _weight = new float[keys.Leds.Length];
        _count = new int[keys.Leds.Length];
        Rgb = new byte[keys.Leds.Length * 3];
    }

    public byte[] Rgb { get; }

    /// <summary>How bright the last captured strip was, 0..1: 0 when the visualizer is hidden or not drawing.</summary>
    public float Light { get; private set; }

    /// <summary>Captures the visualizer and fills <see cref="Rgb"/>; false when there is no visible visualizer window.</summary>
    public bool Capture()
    {
        if (_window == IntPtr.Zero || !IsWindow(_window)) _window = FindLayer();
        if (_window == IntPtr.Zero || !IsWindowVisible(_window) || !GetWindowRect(_window, out var rect)) return false;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width < 16 || height < 4) return false;
        if (width != _width || height != _height) Allocate(width, height);
        if (!PrintWindow(_window, _memoryDc, 2)) return false;
        GdiFlush();

        Array.Clear(_sum);
        Array.Clear(_weighted);
        Array.Clear(_weight);
        Array.Clear(_count);
        int rows = _keys.Rows, columns = _keys.Columns;
        float total = 0;
        unsafe
        {
            byte* p = (byte*)_bits;
            // every second pixel both ways is plenty for a 15x6 grid and keeps a capture well under a millisecond
            for (int y = 0; y < height; y += 2)
            {
                int row = Math.Min(rows - 1, y * rows / height);
                for (int x = 0; x < width; x += 2)
                {
                    int column = Math.Min(columns - 1, x * columns / width);
                    // only a slice down the middle of the key's share: a line drifting sideways then crosses from
                    // key to key instead of melting into a wide average that never changes
                    float within = ((x * columns / (float)width) - column) - .5f;
                    if (Math.Abs(within) > Slice / 2) continue;
                    int led = _keys.At(row, column);
                    if (led < 0) continue;
                    byte* px = p + (((y * width) + x) * 4);
                    // the strip is sRGB; LEDs are linear: add the light up linearly
                    float r = Linear[px[2]], g = Linear[px[1]], b = Linear[px[0]];
                    float luma = (.2126f * r) + (.7152f * g) + (.0722f * b);
                    _sum[led] += luma;
                    // the brightest lines lead: a thin line's colour is what the eye reads in a strip of them
                    float w = luma * luma * luma * luma;
                    _weighted[led * 3] += r * w;
                    _weighted[(led * 3) + 1] += g * w;
                    _weighted[(led * 3) + 2] += b * w;
                    _weight[led] += w;
                    _count[led]++;
                }
            }
        }

        for (int led = 0; led < _count.Length; led++)
        {
            float mean = _sum[led] / Math.Max(1, _count[led]);
            total += mean;
            if (_weight[led] < 1e-9f)
            {
                Rgb[led * 3] = Rgb[(led * 3) + 1] = Rgb[(led * 3) + 2] = 0;
                continue;
            }

            float r = _weighted[led * 3] / _weight[led], g = _weighted[(led * 3) + 1] / _weight[led], b = _weighted[(led * 3) + 2] / _weight[led];
            float peak = (.2126f * r) + (.7152f * g) + (.0722f * b);
            // as bright as its lines where they fill the key, dimmer (but the same colour) where they are sparse
            float scale = .35f + (.65f * Math.Min(1, mean / Math.Max(peak, 1e-6f)));
            // and a little more saturated: the LEDs sit next to each other, not in a sea of black like the lines
            float grey = peak;
            r = grey + ((r - grey) * Saturation);
            g = grey + ((g - grey) * Saturation);
            b = grey + ((b - grey) * Saturation);
            Rgb[led * 3] = (byte)(Math.Clamp(r * scale, 0, 1) * 255);
            Rgb[(led * 3) + 1] = (byte)(Math.Clamp(g * scale, 0, 1) * 255);
            Rgb[(led * 3) + 2] = (byte)(Math.Clamp(b * scale, 0, 1) * 255);
        }

        Light = total / _count.Length;
        if (_previous.Length == Rgb.Length)
        {
            float change = 0;
            for (int i = 0; i < Rgb.Length; i++) change += Math.Abs(Rgb[i] - _previous[i]);
            Motion = change / Rgb.Length;
        }

        _previous = (byte[])Rgb.Clone();
        return true;
    }

    /// <summary>Writes the last captured strip (raw BGRA, width x height) for checking the key colours against it.</summary>
    public void DumpStrip(string file)
    {
        var bytes = new byte[_width * _height * 4];
        Marshal.Copy(_bits, bytes, 0, bytes.Length);
        File.WriteAllBytes(file, bytes);
        File.WriteAllText(file + ".size", $"{_width} {_height}");
    }

    public void Dispose() => Free();

    private static readonly float[] Linear = Enumerable.Range(0, 256).Select(i => MathF.Pow(i / 255f, 2.2f)).ToArray();

    private void Allocate(int width, int height)
    {
        Free();
        _width = width;
        _height = height;
        _screenDc = GetDC(IntPtr.Zero);
        _memoryDc = CreateCompatibleDC(_screenDc);
        var info = new BitmapInfo
        {
            Size = Marshal.SizeOf<BitmapInfo>(), Width = width, Height = -height, Planes = 1, BitCount = 32,
        };
        _bitmap = CreateDIBSection(_screenDc, ref info, 0, out _bits, IntPtr.Zero, 0);
        SelectObject(_memoryDc, _bitmap);
    }

    private void Free()
    {
        if (_bitmap != IntPtr.Zero) DeleteObject(_bitmap);
        if (_memoryDc != IntPtr.Zero) DeleteDC(_memoryDc);
        if (_screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, _screenDc);
        _bitmap = _memoryDc = _screenDc = IntPtr.Zero;
        _width = _height = 0;
    }

    private static IntPtr FindLayer()
    {
        IntPtr found = IntPtr.Zero;
        var name = new char[128];
        EnumWindows((hwnd, _) =>
        {
            int n = GetClassName(hwnd, name, name.Length);
            if (n > 0 && new string(name, 0, n).StartsWith(LayerClass, StringComparison.Ordinal))
            {
                found = hwnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, char[] name, int max);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
