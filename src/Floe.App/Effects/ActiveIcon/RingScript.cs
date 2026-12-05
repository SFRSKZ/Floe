using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.Core.Services;

namespace Floe.App.Effects.ActiveIcon;

/// <summary>
/// The One Ring's inscription (the ring verse in the Black Speech, in Tengwar) set in Alcarin Tengwar and baked
/// into a strip the F01 study wraps round the band: the whole verse once round the outside (top row) and once round
/// the inside (bottom row), small, as on the ring itself. White letters on clear, with a gap where the ends meet.
/// </summary>
internal static class RingScript
{
    public const int Width = 2048;
    public const int Row = 80;

    // the font's own sample of the verse (ConScript encoding), in its two halves
    private const string Outside =
        "\uE01A\uE040 \uE010\uE027\uE040\uE007 \uE004\uE014\uE04A\uE005\uE000\uE040\uE022\uE04A\uE003\uE04A\uE04A \u2E31 " +
        "\uE01A\uE040 \uE010\uE027\uE040\uE007 \uE007\uE005\uE04F\uE044\uE000\uE040\uE022\uE04A \u2E31";
    private const string Inside =
        "\uE01A\uE040 \uE010\uE027\uE040\uE007 \uE008\uE020\uE003\uE040\uE000\uE040\uE022\uE04A\uE003\uE04A\uE04A \u2E31 " +
        "\uE01F\uE040 \uE005\uE014\uE04A\uE026\uE011\uE04A\uE01A\uE044\uE02E\uE044 \uE003\uE020\uE001\uE04F\uE044\uE000\uE040\uE022\uE040 :";

    private static readonly Lazy<BitmapSource> Baked = new(Bake);
    private static ImageBrush? _brush;

    public static BitmapSource Strip => Baked.Value;

    /// <summary>The strip as a frozen brush for the effect's third sampler.</summary>
    public static ImageBrush Brush
    {
        get
        {
            if (_brush is null)
            {
                _brush = new ImageBrush(Strip) { Stretch = Stretch.Fill };
                _brush.Freeze();
            }

            return _brush;
        }
    }

    private static BitmapSource Bake()
    {
        var font = new FontFamily(new Uri($"pack://application:,,,/{Product.Exe};component/"), "./Assets/Fonts/#Alcarin Tengwar");
        var face = new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawRow(dc, face, Outside + " " + Inside, 0);
            DrawRow(dc, face, Outside + " " + Inside, Row);
        }

        var target = new RenderTargetBitmap(Width, 2 * Row, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // one face: the line set to fill the turn less a gap, centred in its row on the letters' own extent
    private static void DrawRow(DrawingContext dc, Typeface face, string text, double top)
    {
        var line = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 100, Brushes.White, 1.0);
        var ink = line.BuildGeometry(new Point(0, 0)).Bounds;
        if (ink.IsEmpty || ink.Width <= 0) return;
        double gap = Width * 0.03;
        double scale = Math.Min((Width - gap) / ink.Width, (Row * 0.86) / ink.Height);
        double x = (Width - (ink.Width * scale)) / 2 - (ink.X * scale);
        double y = top + ((Row - (ink.Height * scale)) / 2) - (ink.Y * scale);
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        dc.DrawText(line, new Point(0, 0));
        dc.Pop();
    }
}
