using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Effects.Derezz;

/// <summary>
/// The picture every smoke shader reads: red and green are a divergence-free wind (the curl of a noise), blue a cloud.
/// It repeats every 256 pixels; one more pixel on each side holds the other end, so a bilinear read never meets a seam
/// (WPF's shader samplers clamp).
/// </summary>
internal static class SmokeNoise
{
    private const int Size = 256;

    private static readonly Lazy<BitmapSource> Made = new(Make);
    private static readonly Lazy<ImageBrush> MadeBrush = new(() =>
    {
        var brush = new ImageBrush(Texture) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    });

    public static BitmapSource Texture => Made.Value;

    public static ImageBrush Brush => MadeBrush.Value;

    private static BitmapSource Make()
    {
        var octaves = new[] { (new Lattice(5, 7), .5), (new Lattice(11, 21), .27), (new Lattice(23, 5), .15), (new Lattice(47, 9), .08) };
        Lattice wide = new(4, 77), fine = new(9, 31);
        double Potential(double x, double y) => (wide.At(x, y) * .7) + (fine.At(x, y) * .3);
        const int side = Size + 2;
        var pixels = new byte[side * side * 4];
        for (int row = 0; row < side; row++)
        {
            for (int column = 0; column < side; column++)
            {
                double x = column - .5, y = row - .5, cloud = 0;
                foreach (var (lattice, share) in octaves) cloud += lattice.At(x, y) * share;
                int i = ((row * side) + column) * 4;
                pixels[i] = Byte(((cloud - .5) * 1.5) + .5);
                pixels[i + 1] = Byte(.5 - ((Potential(x + 2, y) - Potential(x - 2, y)) * 3.6));
                pixels[i + 2] = Byte(.5 + ((Potential(x, y + 2) - Potential(x, y - 2)) * 3.6));
                pixels[i + 3] = 255;
            }
        }

        var bitmap = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, pixels, side * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);

    /// <summary>Value noise that repeats over the texture, with <c>cells</c> random values along each side.</summary>
    private sealed class Lattice
    {
        private readonly int _cells;
        private readonly double[] _values;

        public Lattice(int cells, int seed)
        {
            _cells = cells;
            var random = new Random(seed);
            _values = new double[cells * cells];
            for (int i = 0; i < _values.Length; i++) _values[i] = random.NextDouble();
        }

        public double At(double x, double y)
        {
            x = x / Size * _cells;
            y = y / Size * _cells;
            int column = (int)Math.Floor(x), row = (int)Math.Floor(y);
            double u = Ease(x - column), v = Ease(y - row);
            double top = (Value(column, row) * (1 - u)) + (Value(column + 1, row) * u);
            double bottom = (Value(column, row + 1) * (1 - u)) + (Value(column + 1, row + 1) * u);
            return (top * (1 - v)) + (bottom * v);
        }

        private double Value(int column, int row) =>
            _values[((((row % _cells) + _cells) % _cells) * _cells) + (((column % _cells) + _cells) % _cells)];

        private static double Ease(double t) => t * t * t * ((t * ((t * 6) - 15)) + 10);
    }
}
