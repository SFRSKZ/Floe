using System.Windows.Media;

namespace Floe.App.Services;

/// <summary>
/// The dock's small pictures. The weather is drawn in full coloured shapes, the buttons (media, start, settings,
/// show desktop) with the glass dock's dot matrix; the cyber themes keep their own icon set.
/// </summary>
internal static class ThemeGlyphs
{
    public static ImageSource? Render(string key, double sizeDip, Color color, double dpiScale) =>
        WeatherGlyphs.Render(key, sizeDip, color, dpiScale) ?? DotMatrixIcons.Render(key, sizeDip, color, dpiScale);
}
