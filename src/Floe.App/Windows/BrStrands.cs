using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Windows;

/// <summary>
/// The amber light along the 1982 dock's foot, seen through thin strands that each have their own height. The strands are
/// put into a bitmap here: as a WPF shape, hundreds of them were cut into triangles on the CPU again in every frame, and a
/// taskbar-wide dock kept a whole core busy with it.
/// </summary>
internal sealed class BrStrands : Image
{
    private const int Pitch = 4, Bar = 3;

    private uint[] _source = [];
    private int _sourceWidth, _sourceHeight;
    // the light at the size it is shown in, before the strands are cut out of it
    private uint[] _light = [];
    private int _lightWidth, _scale;
    private uint[] _pixels = [];
    private float[] _tops = [];
    private WriteableBitmap? _picture;
    private double _span, _drawn;

    internal BrStrands()
    {
        IsHitTestVisible = false;
        Stretch = Stretch.Fill;
        // the high quality scaler would work on the CPU again, at every change of the picture
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
    }

    internal void Load(BitmapSource light)
    {
        var pixels = new FormatConvertedBitmap(light, PixelFormats.Pbgra32, null, 0);
        (_sourceWidth, _sourceHeight) = (pixels.PixelWidth, pixels.PixelHeight);
        _source = new uint[_sourceWidth * _sourceHeight];
        pixels.CopyPixels(_source, _sourceWidth * 4, 0);
        _lightWidth = 0;
    }

    /// <summary>How much of the dock's foot the light covers; the strands follow at the next <see cref="Draw"/>.</summary>
    internal double Span
    {
        get => _span;
        set
        {
            if (_span == value) return;
            _span = value;
            Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, value), Height));
        }
    }

    /// <summary>The dock has grown past the strands drawn last.</summary>
    internal bool Short => _span > _drawn;

    internal void Draw(double t)
    {
        if (_source.Length == 0 || _span < 20) return;
        // two pixels to the DIP, so the strands stay sharp up to 200 %; one on a dock too wide for a texture of that size
        int scale = _span > 4000 ? 1 : 2;
        int width = (int)Math.Ceiling(_span) * scale, height = (int)Height * scale;
        if (_picture is null || scale != _scale || _picture.PixelWidth < width)
        {
            // some room to grow: the dock's width changes in every frame under the pointer
            _picture = new WriteableBitmap(((width / 512) + 1) * 512, height, 96, 96, PixelFormats.Pbgra32, null);
            _pixels = new uint[_picture.PixelWidth * height];
            Source = _picture;
            Width = (double)_picture.PixelWidth / scale;
            _lightWidth = 0;
        }

        _scale = scale;
        int stride = _picture.PixelWidth;
        if (_lightWidth != width) Stretched(width, height);

        int count = ((width - 1) / (Pitch * scale)) + 1;
        if (_tops.Length < count) _tops = new float[count];
        for (int i = 0; i < count; i++) _tops[i] = (float)(height * (1 - Level(i, i * Pitch, t)));

        Array.Clear(_pixels);
        for (int y = 0; y < height; y++)
        {
            int row = y * stride, from = y * width;
            for (int i = 0; i < count; i++)
            {
                float cover = y + 1 - _tops[i];
                if (cover <= 0) continue;
                int x = i * Pitch * scale, end = Math.Min(x + (Bar * scale), width);
                if (cover >= 1) Array.Copy(_light, from + x, _pixels, row + x, end - x);
                else for (; x < end; x++) _pixels[row + x] = Dimmed(_light[from + x], cover);
            }
        }

        _picture.WritePixels(new Int32Rect(0, 0, stride, height), _pixels, stride * 4, 0);
        _drawn = _span;
    }

    // a patch of strands climbs while the next sinks, and every strand also flickers on its own
    private static double Level(int index, double x, double t)
    {
        double own = (Math.Sin((t * (0.7 + (1.9 * Hash(index, 1)))) + (6.283 * Hash(index, 2))) + 1) / 2;
        double patch = 0.5 + (0.5 * Math.Sin((0.55 * t) + (x / 95))) * 0.6 + (0.4 * Math.Sin((0.9 * t) - (x / 41) + 2)) * 0.5;
        return Math.Clamp((0.10 + (0.55 * Math.Clamp(patch, 0, 1))) * (0.35 + (0.65 * own)) + (0.08 * Hash(index, 3)), 0.03, 1);
    }

    private static double Hash(int i, int seed)
    {
        uint v = ((uint)i * 374761393u) + ((uint)seed * 668265263u);
        v = (v ^ (v >> 13)) * 1274126177u;
        v ^= v >> 16;
        return (v & 0xFFFFFF) / 16777215.0;
    }

    private void Stretched(int width, int height)
    {
        if (_light.Length < width * height) _light = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = Math.Clamp(((y + .5f) * _sourceHeight / height) - .5f, 0, _sourceHeight - 1);
            int y0 = (int)v, y1 = Math.Min(y0 + 1, _sourceHeight - 1);
            for (int x = 0; x < width; x++)
            {
                float u = Math.Clamp(((x + .5f) * _sourceWidth / width) - .5f, 0, _sourceWidth - 1);
                int x0 = (int)u, x1 = Math.Min(x0 + 1, _sourceWidth - 1);
                _light[(y * width) + x] = Mixed(
                    Mixed(_source[(y0 * _sourceWidth) + x0], _source[(y0 * _sourceWidth) + x1], u - x0),
                    Mixed(_source[(y1 * _sourceWidth) + x0], _source[(y1 * _sourceWidth) + x1], u - x0), v - y0);
            }
        }

        _lightWidth = width;
    }

    private static uint Dimmed(uint colour, float by) => Mixed(0, colour, by);

    // two channels at a time, in 1/256 steps
    private static uint Mixed(uint a, uint b, float share)
    {
        uint k = (uint)((share * 256) + .5f), rest = 256 - k;
        uint low = (((a & 0x00FF00FF) * rest) + ((b & 0x00FF00FF) * k) + 0x00800080) >> 8;
        uint high = ((((a >> 8) & 0x00FF00FF) * rest) + (((b >> 8) & 0x00FF00FF) * k) + 0x00800080) >> 8;
        return (low & 0x00FF00FF) | ((high & 0x00FF00FF) << 8);
    }
}
