using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.Core.Services;

namespace Floe.App.Services;

/// <summary>
/// The Blade Runner dock's hand-drawn icons: one PNG per app in the shared "br-icons" folder, named like the app
/// ("google-chrome.png", "chrome.png", "spotify.png": the same names the custom cards answer to). An app with no file
/// keeps its own icon. The files are drawn as they are, on the dock's black, with no card frame round them.
/// </summary>
internal static class BrIcons
{
    private const int Pixels = 384;
    private static readonly Dictionary<string, ImageSource?> Loaded = new(StringComparer.OrdinalIgnoreCase);

    internal static string Folder => Profiles.Shared("br-icons");

    public static ImageSource? Image(string name, string? process = null)
    {
        if (!Product.Br) return null;
        var key = $"{name}|{process}";
        if (Loaded.TryGetValue(key, out var known)) return known;
        if (!Directory.Exists(Folder)) return Loaded[key] = null;

        foreach (var candidate in CardIcons.Candidates(name, process))
        {
            var path = Path.Combine(Folder, $"{candidate}.png");
            if (!File.Exists(path)) continue;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.DecodePixelWidth = Pixels;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                image.EndInit();
                image.Freeze();
                return Loaded[key] = KeyOutBlack(image);
            }
            catch
            {
                // an unreadable file is skipped; the app keeps its own icon
            }
        }

        return Loaded[key] = null;
    }

    // an icon drawn on a solid black ground (the CRT look) gets its black taken away: the brighter a pixel, the more of it shows
    private static ImageSource KeyOutBlack(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);

        // only a picture that is opaque everywhere and dark at all four corners is on a black ground
        bool opaque = true;
        for (int i = 3; i < px.Length && opaque; i += 4) opaque = px[i] == 255;
        if (!opaque) return source;
        foreach (var (x, y) in new[] { (0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1) })
        {
            int i = (y * stride) + (x * 4);
            if (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) > 40) return source;
        }

        for (int i = 0; i < px.Length; i += 4)
        {
            int a = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2]));
            if (a == 0) { px[i + 3] = 0; continue; }
            // straight colour scaled back up to full strength, alpha carries the brightness (premultiplied for WPF)
            px[i + 3] = (byte)a;
        }

        // the empty ground round the picture goes too: the lit part is cropped to a square and fills the icon's box
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (px[(y * stride) + (x * 4) + 3] < 40) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        var keyed = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
        if (maxX >= minX && maxY >= minY)
        {
            int side = (int)Math.Ceiling(Math.Max(maxX - minX + 1, maxY - minY + 1) * 1.12);
            int cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            int x0 = Math.Clamp(cx - (side / 2), 0, Math.Max(0, w - side));
            int y0 = Math.Clamp(cy - (side / 2), 0, Math.Max(0, h - side));
            side = Math.Min(side, Math.Min(w - x0, h - y0));
            if (side > 8 && side < w) keyed = new CroppedBitmap(keyed, new Int32Rect(x0, y0, side, side));
        }

        keyed.Freeze();
        return keyed;
    }

    public static void Reload() => Loaded.Clear();
}
