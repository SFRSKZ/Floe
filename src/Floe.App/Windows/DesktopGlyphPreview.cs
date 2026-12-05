using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>
/// --render-desktop-glyph=&lt;dir&gt;: the glass dock's show-desktop button through one hover and leave, built as the
/// dock builds it (the windows clipped at the line, sliding down), as numbered PNGs at 4x on the dock's dark glass,
/// plus the old 2x2 glyph beside the new one at rest (compare.png).
/// </summary>
internal static class DesktopGlyphPreview
{
    private const double Glyph = 28, Box = 40, Zoom = 4;
    private const double LineRow = 21, TopRow = 2, Rows = 24;

    public static bool TryRender(string[] args)
    {
        const string option = "--render-desktop-glyph=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;
        var dir = Path.GetFullPath(argument[option.Length..]);
        Directory.CreateDirectory(dir);
        var ink = Color.FromRgb(0xEC, 0xEF, 0xF4);
        var ground = new SolidColorBrush(Color.FromRgb(0x1A, 0x1E, 0x26));

        // the hover: 220 ms down (ease in), a beat, 200 ms back (cubic ease out), at 60 fps
        var drop = Glyph * (LineRow - TopRow + 1) / Rows;
        var offsets = new List<(double Y, double Line)>();
        for (int i = 0; i < 10; i++) offsets.Add((0, .82));
        for (int i = 0; i <= 13; i++)
        {
            var t = i / 13.0;
            offsets.Add((drop * t * t, .82 + (.18 * Math.Min(1, t * 1.4))));
        }
        for (int i = 0; i < 24; i++) offsets.Add((drop, 1));
        for (int i = 0; i <= 12; i++)
        {
            var t = i / 12.0;
            var e = 1 - Math.Pow(1 - t, 3);
            offsets.Add((drop * (1 - e), 1 - (.18 * Math.Min(1, t * 1.4))));
        }
        for (int i = 0; i < 14; i++) offsets.Add((0, .82));

        for (int f = 0; f < offsets.Count; f++)
        {
            Save(Button(ink, ground, offsets[f].Y, offsets[f].Line), Path.Combine(dir, $"f{f:000}.png"));
        }

        // before and after at rest, at the dock's size and 4x
        var old = new Image { Width = Glyph, Height = Glyph, Source = DotMatrixIcons.Render("desktop", Glyph, ink, Zoom) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Background = ground };
        row.Children.Add(new Border { Width = Box, Height = Box, Child = old });
        row.Children.Add(new Border { Width = 12 });
        row.Children.Add(Button(ink, null, 0, .82));
        Save(row, Path.Combine(dir, "compare.png"));
        return true;
    }

    private static Grid Button(Color ink, Brush? ground, double y, double line)
    {
        var windows = new Image { Width = Glyph, Height = Glyph, Opacity = .82, Source = DotMatrixIcons.Render("show-desktop", Glyph, ink, Zoom) };
        windows.RenderTransform = new TranslateTransform(0, y);
        var host = new Grid { Width = Glyph, Height = Glyph, Clip = new RectangleGeometry(new Rect(0, 0, Glyph, Glyph * LineRow / Rows)) };
        host.Children.Add(windows);
        var baseLine = new Image { Width = Glyph, Height = Glyph, Opacity = line, Source = DotMatrixIcons.Render("show-desktop-base", Glyph, ink, Zoom) };
        var button = new Grid { Width = Box, Height = Box, Background = ground ?? Brushes.Transparent };
        button.Children.Add(host);
        button.Children.Add(baseLine);
        return button;
    }

    private static void Save(FrameworkElement element, string path)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
        var target = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * Zoom), (int)Math.Ceiling(element.ActualHeight * Zoom), 96 * Zoom, 96 * Zoom, PixelFormats.Pbgra32);
        target.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
