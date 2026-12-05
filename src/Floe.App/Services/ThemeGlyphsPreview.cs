using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Services;

/// <summary>
/// --render-theme-glyphs=&lt;png&gt;: every weather and button glyph in every theme family, a row a theme (the glass
/// dot matrix first), on the dock's dark. The sheet is drawn at 2x for review; a second file beside it
/// (name-1x.png) draws the same at the dock's own 1x pixels, as the screen gets them.
/// </summary>
internal static class ThemeGlyphsPreview
{
    private static readonly string[] Keys =
    {
        "sunny", "mostly_sunny", "partly_cloudy", "overcast", "cloudy", "fog", "light_rain", "rain", "heavy_rain", "sleet",
        "light_snow", "snow", "heavy_snow", "thunderstorm",
        "previous", "play", "pause", "next", "settings", "chevron", "desktop", "show-desktop", "show-desktop-base",
    };

    private static readonly DockTheme[] Themes =
        { DockTheme.None, DockTheme.TronLegacy, DockTheme.TronAres, DockTheme.Rohan, DockTheme.Gondor, DockTheme.Mordor, DockTheme.Dwarves };

    public static bool TryRender(string[] args)
    {
        const string option = "--render-theme-glyphs=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;
        try
        {
            var path = Path.GetFullPath(argument[option.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Save(path, 2.0);
            Save(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "-1x.png"), 1.0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }

        return true;
    }

    private static void Save(string path, double dpi)
    {
        const double cell = 40, icon = 30, label = 96, top = 22;
        double width = label + (Keys.Length * cell) + 10;
        double height = top + (Themes.Length * cell) + 10;
        var visual = new DrawingVisual();
        var face = new Typeface("Segoe UI");
        var grey = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1C)), null, new Rect(0, 0, width, height));
            for (int k = 0; k < Keys.Length; k++)
            {
                var text = new FormattedText((k + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 9, grey, dpi);
                dc.DrawText(text, new Point(label + (k * cell) + ((cell - text.Width) / 2), 6));
            }

            for (int t = 0; t < Themes.Length; t++)
            {
                double y = top + (t * cell);
                dc.DrawText(new FormattedText(Themes[t] == DockTheme.None ? "Cam (dots)" : Themes[t].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 11, grey, dpi), new Point(8, y + 12));
                for (int k = 0; k < Keys.Length; k++)
                {
                    var source = ThemeGlyphs.Render(Keys[k], icon, Colors.White, dpi, Themes[t]);
                    if (source is not null) dc.DrawImage(source, new Rect(label + (k * cell) + ((cell - icon) / 2), y + ((cell - icon) / 2), icon, icon));
                }
            }
        }

        var target = new RenderTargetBitmap((int)Math.Ceiling(width * dpi), (int)Math.Ceiling(height * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
