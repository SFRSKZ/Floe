using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.App.Services;

namespace Floe.App.Effects.Derezz;

/// <summary>A picture of the dock that comes apart and, played backwards, together again.</summary>
internal interface IDockDissolve
{
    /// <summary>Seconds until nothing is left, at speed 1.</summary>
    double Length { get; }

    /// <summary>Where a dock that comes back starts from: later than this there is next to nothing to see.</summary>
    double WakeFrom { get; }

    /// <summary>Seconds until the dock itself has gone, whatever still drifts.</summary>
    double Gone { get; }
}

/// <summary>
/// The dock going to smoke (Smoke.hlsl): this holds its picture and what the shader needs made from it once. The glass
/// lets off a thin haze and the icons, the text and the lines the thick smoke, so the smoke has the icons' colours and
/// not a slab of the wallpaper's.
/// </summary>
internal sealed class SmokeDissolve : IDockDissolve
{
    /// <summary>Room round the capsule in the smoke's two pictures, in dock units; PAD in the shader.</summary>
    private const double Pad = 12;
    private const double Glass = .22;

    public const double Seconds = 2.9;
    public const double GoneSeconds = 1.8;

    public SmokeDissolve(BitmapSource snapshot, Rect capsule, SmokeStyle style)
    {
        Capsule = capsule;
        Style = style;
        Dock = Fill(snapshot);

        int width = snapshot.PixelWidth, height = snapshot.PixelHeight;
        var pixels = new byte[width * height * 4];
        var plain = snapshot.Format == PixelFormats.Pbgra32 ? snapshot : new FormatConvertedBitmap(snapshot, PixelFormats.Pbgra32, null, 0);
        plain.CopyPixels(pixels, width * 4, 0);
        var ink = Ink(pixels, width, height);

        // half the snapshot's density is plenty for smoke
        double scale = width / Math.Max(1, capsule.Width) / 2;
        int softWidth = Math.Max(1, (int)Math.Round((capsule.Width + (2 * Pad)) * scale));
        int softHeight = Math.Max(1, (int)Math.Round((capsule.Height + (2 * Pad)) * scale));
        var soft = new float[softWidth * softHeight * 4];
        for (int y = 0; y < softHeight; y++)
        {
            for (int x = 0; x < softWidth; x++)
            {
                int fromX = (int)Math.Floor((((x / scale) - Pad) * width) / capsule.Width);
                int fromY = (int)Math.Floor((((y / scale) - Pad) * height) / capsule.Height);
                int to = ((y * softWidth) + x) * 4;
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int px = fromX + dx, py = fromY + dy;
                        if (px < 0 || py < 0 || px >= width || py >= height) continue;
                        int from = (py * width) + px;
                        for (int c = 0; c < 4; c++) soft[to + c] += pixels[(from * 4) + c] * ink[from] * .25f;
                    }
                }
            }
        }

        Soft = Fill(Blurred(soft, softWidth, softHeight, Math.Max(1, (int)Math.Round(scale))));
        Haze = Fill(Blurred(soft, softWidth, softHeight, Math.Max(2, (int)Math.Round(4 * scale))));
    }

    public Rect Capsule { get; }

    public SmokeStyle Style { get; }

    public ImageBrush Dock { get; }

    public ImageBrush Soft { get; }

    public ImageBrush Haze { get; }

    public double Length => Seconds;

    public double WakeFrom => 2.3;

    public double Gone => GoneSeconds;

    // how much of each pixel turns to smoke: what stands out from the glass, which shows in the bare rows along the
    // capsule's top and bottom
    private static float[] Ink(byte[] pixels, int width, int height)
    {
        var bare = new float[width * 3];
        int rim = Math.Max(1, height / 34), rows = Math.Max(1, height / 20);
        for (int x = 0; x < width; x++)
        {
            for (int c = 0; c < 3; c++)
            {
                float sum = 0;
                for (int r = 0; r < rows; r++)
                {
                    sum += pixels[((Math.Min(height - 1, rim + r) * width) + x) * 4 + c];
                    sum += pixels[((Math.Max(0, height - 1 - rim - r) * width) + x) * 4 + c];
                }

                bare[(x * 3) + c] = sum / (2 * rows);
            }
        }

        int reach = Math.Max(1, height / 6);
        var glass = new float[bare.Length];
        for (int c = 0; c < 3; c++)
        {
            for (int x = 0; x < width; x++)
            {
                float sum = 0;
                int count = 0;
                for (int i = Math.Max(0, x - reach); i <= Math.Min(width - 1, x + reach); i++, count++) sum += bare[(i * 3) + c];
                glass[(x * 3) + c] = sum / count;
            }
        }

        var ink = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width) + x;
                float off = 0;
                for (int c = 0; c < 3; c++) off = Math.Max(off, Math.Abs(pixels[(i * 4) + c] - glass[(x * 3) + c]));
                ink[i] = (float)(Glass + ((1 - Glass) * Math.Clamp((off - 10) / 60, 0, 1)));
            }
        }

        return ink;
    }

    // three box passes each way: close to a gaussian
    private static BitmapSource Blurred(float[] source, int width, int height, int radius)
    {
        var a = (float[])source.Clone();
        var b = new float[a.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            Box(a, b, width, height, 4, width * 4, radius);
            Box(b, a, height, width, width * 4, 4, radius);
        }

        var bytes = new byte[a.Length];
        for (int i = 0; i < a.Length; i++) bytes[i] = (byte)Math.Clamp(a[i] + .5f, 0, 255);
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, bytes, width * 4);
    }

    private static void Box(float[] from, float[] to, int length, int lines, int step, int line, int radius)
    {
        float share = 1f / ((2 * radius) + 1);
        for (int l = 0; l < lines; l++)
        {
            for (int c = 0; c < 4; c++)
            {
                int start = (l * line) + c;
                float sum = 0;
                for (int i = 0; i < Math.Min(radius, length); i++) sum += from[start + (i * step)];
                for (int i = 0; i < length; i++)
                {
                    if (i + radius < length) sum += from[start + ((i + radius) * step)];
                    if (i - radius - 1 >= 0) sum -= from[start + ((i - radius - 1) * step)];
                    to[start + (i * step)] = sum * share;
                }
            }
        }
    }

    private static ImageBrush Fill(BitmapSource picture)
    {
        if (!picture.IsFrozen) picture.Freeze();
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }
}
