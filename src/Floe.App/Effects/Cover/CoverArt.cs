using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Effects.Cover;

/// <summary>An album cover as the card's shaders read it: the picture itself, a blurred one for its light, and its mean colour.</summary>
internal sealed record CoverArt(ImageBrush Sharp, ImageBrush Soft, Color Mean)
{
    // the block and the label show the cover at 42 to 46 DIP; twice that keeps it crisp on a scaled screen
    private const int SharpSize = 112, SoftSize = 64;

    private static readonly Lazy<CoverArt> BlankArt = new(() => From(Blank()));
    private static readonly Lazy<ImageBrush> NoiseBrush = new(MakeNoise);

    /// <summary>What a song without a cover shows.</summary>
    public static CoverArt None => BlankArt.Value;

    /// <summary>64 random values a side; one more row and column repeat the first, so a bilinear read never meets a seam.</summary>
    public static ImageBrush Noise => NoiseBrush.Value;

    /// <summary>Safe off the UI thread when <paramref name="picture"/> is frozen.</summary>
    public static CoverArt From(BitmapSource picture, int sharpSize = SharpSize)
    {
        var source = picture.Format == PixelFormats.Bgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight, side = Math.Min(width, height);
        var pixels = new byte[side * side * 4];
        source.CopyPixels(new Int32Rect((width - side) / 2, (height - side) / 2, side, side), pixels, side * 4, 0);

        var sharp = Scale(pixels, side, sharpSize);
        var soft = Scale(pixels, side, SoftSize);
        for (int pass = 0; pass < 3; pass++) soft = Blur(soft, SoftSize, 2);

        double b = 0, g = 0, r = 0;
        for (int i = 0; i < soft.Length; i += 3)
        {
            // the shader works in linear light, near enough the square
            b += soft[i] * soft[i];
            g += soft[i + 1] * soft[i + 1];
            r += soft[i + 2] * soft[i + 2];
        }

        double count = SoftSize * SoftSize;
        var mean = Color.FromRgb((byte)Math.Sqrt(r / count), (byte)Math.Sqrt(g / count), (byte)Math.Sqrt(b / count));
        return new CoverArt(Brush(sharp, sharpSize), Brush(soft, SoftSize), mean);
    }

    // area average, bilinear when the picture is smaller than asked for
    private static double[] Scale(byte[] pixels, int side, int size)
    {
        var made = new double[size * size * 3];
        double step = (double)side / size;
        int taps = Math.Clamp((int)Math.Ceiling(step), 2, 12);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double b = 0, g = 0, r = 0;
                for (int j = 0; j < taps; j++)
                {
                    for (int i = 0; i < taps; i++)
                    {
                        double u = Math.Clamp(((x + ((i + .5) / taps)) * step) - .5, 0, side - 1), v = Math.Clamp(((y + ((j + .5) / taps)) * step) - .5, 0, side - 1);
                        int x0 = (int)u, y0 = (int)v, x1 = Math.Min(x0 + 1, side - 1), y1 = Math.Min(y0 + 1, side - 1);
                        double fx = u - x0, fy = v - y0;
                        void Add(int px, int py, double w)
                        {
                            int at = ((py * side) + px) * 4;
                            b += pixels[at] * w;
                            g += pixels[at + 1] * w;
                            r += pixels[at + 2] * w;
                        }

                        Add(x0, y0, (1 - fx) * (1 - fy));
                        Add(x1, y0, fx * (1 - fy));
                        Add(x0, y1, (1 - fx) * fy);
                        Add(x1, y1, fx * fy);
                    }
                }

                int n = ((y * size) + x) * 3;
                made[n] = b / (taps * taps);
                made[n + 1] = g / (taps * taps);
                made[n + 2] = r / (taps * taps);
            }
        }

        return made;
    }

    private static double[] Blur(double[] from, int size, int radius)
    {
        var across = new double[from.Length];
        var made = new double[from.Length];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                for (int k = -radius; k <= radius; k++)
                    for (int c = 0; c < 3; c++)
                        across[(((y * size) + x) * 3) + c] += from[(((y * size) + Math.Clamp(x + k, 0, size - 1)) * 3) + c] / ((2 * radius) + 1);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                for (int k = -radius; k <= radius; k++)
                    for (int c = 0; c < 3; c++)
                        made[(((y * size) + x) * 3) + c] += across[(((Math.Clamp(y + k, 0, size - 1) * size) + x) * 3) + c] / ((2 * radius) + 1);
        return made;
    }

    private static ImageBrush Brush(double[] colours, int size)
    {
        var pixels = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            for (int c = 0; c < 3; c++) pixels[(i * 4) + c] = (byte)Math.Clamp(Math.Round(colours[(i * 3) + c]), 0, 255);
            pixels[(i * 4) + 3] = 255;
        }

        return Brush(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4));
    }

    private static ImageBrush Brush(BitmapSource bitmap)
    {
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    private static BitmapSource Blank()
    {
        const int size = 64;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double t = (x + y) / (2.0 * (size - 1));
                int i = ((y * size) + x) * 4;
                pixels[i] = (byte)(150 - (70 * t));
                pixels[i + 1] = (byte)(104 - (54 * t));
                pixels[i + 2] = (byte)(96 - (30 * t));
                pixels[i + 3] = 255;
            }
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static ImageBrush MakeNoise()
    {
        const int cells = 64, side = cells + 1;
        var random = new Random(41);
        var values = new byte[cells * cells];
        random.NextBytes(values);
        var pixels = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int i = ((y * side) + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = values[((y % cells) * cells) + (x % cells)];
                pixels[i + 3] = 255;
            }
        }

        return Brush(BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, pixels, side * 4));
    }
}
