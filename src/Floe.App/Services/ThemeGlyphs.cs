using System.Windows.Media;

namespace Floe.App.Services;

/// <summary>
/// The dock's small pictures (weather, media buttons, start, settings, show desktop). Every theme draws them
/// with the glass dock's dot matrix; the cyber themes keep their own icon set.
/// </summary>
internal static class ThemeGlyphs
{
    public static ImageSource? Render(string key, double sizeDip, Color color, double dpiScale) =>
        DotMatrixIcons.Render(key, sizeDip, color, dpiScale);
}
