using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floe.App.Services;
using Floe.Core.Keys;
using Floe.Core.Services;

namespace Floe.App.Windows;

/// <summary>
/// The keyboard section of the music page: what Floe Keys shows on the keys. The choice goes to keys.json, which
/// Floe Keys reads again within a second; each animation card plays its picture small, as the keys would show it.
/// </summary>
public partial class SettingsWindow
{
    private static readonly string[] KeysAnimLabels = { "Sırayla", "Figür", "Fişek", "Manzara", "Yağmur", "Saat", "İkon" };

    private KeysSettings _keys = KeysSettings.Load();
    private readonly List<(Border Row, Grid Shell, string Anim)> _keysCards = new();

    private void BuildKeysControls()
    {
        KeysToggle.IsChecked = _keys.On;
        KeysMirror.IsChecked = _keys.Mode == KeysSettings.Mirror;
        KeysSpectrum.IsChecked = _keys.Mode == KeysSettings.Spectrum;
        KeysPixel.IsChecked = _keys.Mode == KeysSettings.Pixel;
        KeysIdleToggle.IsChecked = _keys.IdlePixels;

        KeysToggle.Checked += (_, _) => SaveKeys(_keys with { On = true });
        KeysToggle.Unchecked += (_, _) => SaveKeys(_keys with { On = false });
        KeysMirror.Checked += (_, _) => SaveKeys(_keys with { Mode = KeysSettings.Mirror });
        KeysSpectrum.Checked += (_, _) => SaveKeys(_keys with { Mode = KeysSettings.Spectrum });
        KeysPixel.Checked += (_, _) => SaveKeys(_keys with { Mode = KeysSettings.Pixel });
        KeysIdleToggle.Checked += (_, _) => SaveKeys(_keys with { IdlePixels = true });
        KeysIdleToggle.Unchecked += (_, _) => SaveKeys(_keys with { IdlePixels = false });

        var players = new List<(PixelPictures Pictures, WriteableBitmap Bitmap)>();
        for (var i = 0; i < KeysAnimLabels.Length; i++)
        {
            // the first card is all of them in turn; the turns are quicker here so the card shows them all
            var pictures = new PixelPictures { Only = i - 1, Each = 2.5 };
            var bitmap = new WriteableBitmap(PixelPictures.W, PixelPictures.H, 96, 96, PixelFormats.Bgr32, null);
            players.Add((pictures, bitmap));
            KeysAnimList.Children.Add(KeysCard(i == 0 ? "" : PixelPictures.Names[i - 1], Loc.T(KeysAnimLabels[i]), bitmap));
        }

        // the cards play only while they are on screen; a made-up beat stands in for the music
        var strip = GlassSettings.CyberStrip ?? (Product.Br ? Color.FromRgb(0x49, 0xC6, 0xD6) : Color.FromRgb(0xFC, 0xEE, 0x0A));
        var pixels = new byte[PixelPictures.W * PixelPictures.H * 4];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double last = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(.1, now - last);
            last = now;
            if (!KeysAnimList.IsVisible) return;
            float kick = (float)Math.Exp(-(now % .6) * 6);
            foreach (var (pictures, bitmap) in players)
            {
                pictures.Step(dt, kick, .5f, (strip.R, strip.G, strip.B));
                Paint(pictures.Image, pixels);
                bitmap.WritePixels(new Int32Rect(0, 0, PixelPictures.W, PixelPictures.H), pixels, PixelPictures.W * 4, 0);
            }
        };
        Loaded += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();

        ShowKeys();
    }

    private void SaveKeys(KeysSettings next)
    {
        if (next == _keys) return;
        _keys = next;
        try
        {
            _keys.Save();
        }
        catch (System.IO.IOException)
        {
            // Floe Keys reading it that very moment: the next choice writes it again
        }

        ShowKeys();
    }

    /// <summary>The body only while the keys are on; the quiet-time pictures only beside the modes that have music.</summary>
    private void ShowKeys()
    {
        KeysBody.Visibility = _keys.On ? Visibility.Visible : Visibility.Collapsed;
        KeysIdleToggle.Visibility = _keys.Mode == KeysSettings.Pixel ? Visibility.Collapsed : Visibility.Visible;

        var accent = Resources["FloeAccent"] is SolidColorBrush brush ? brush.Color : Color.FromRgb(0x5B, 0xC8, 0xFF);
        foreach (var (row, shell, anim) in _keysCards)
        {
            bool selected = string.Equals(anim, _keys.Anim, StringComparison.OrdinalIgnoreCase);
            row.Background = new SolidColorBrush(selected ? Color.FromArgb(0x61, accent.R, accent.G, accent.B) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            row.BorderBrush = new SolidColorBrush(selected ? Color.FromArgb(0xCC, accent.R, accent.G, accent.B) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            Panel.SetZIndex(shell, selected ? 1 : 0);
        }
    }

    private Grid KeysCard(string anim, string label, WriteableBitmap bitmap)
    {
        var scale = new ScaleTransform(1, 1);
        var shell = new Grid { Margin = new Thickness(0, 0, 6, 6), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale };
        var corner = new CornerRadius(GlassSettings.Cyber ? 0 : 10);
        var row = new Border { CornerRadius = corner, Padding = new Thickness(8, 8, 8, 6), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };

        // the keys as dots of light: a dark board, the picture sharp-edged over it
        var picture = new Image { Source = bitmap, Stretch = Stretch.Fill, Height = 54 };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        var board = new Border
        {
            CornerRadius = new CornerRadius(GlassSettings.Cyber ? 0 : 4),
            Background = new SolidColorBrush(Color.FromRgb(0x08, 0x0A, 0x10)),
            ClipToBounds = true,
            Child = picture,
        };
        var content = new StackPanel();
        content.Children.Add(board);
        content.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
            FontSize = 12.5,
            Margin = new Thickness(2, 6, 0, 0),
        });
        row.Child = content;
        shell.Children.Add(row);
        shell.Children.Add(new Border
        {
            CornerRadius = corner,
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0.5, 0),
                EndPoint = new Point(0.5, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.4),
                    new GradientStop(Color.FromArgb(0x14, 0x00, 0x00, 0x00), 1.0),
                },
            },
        });

        row.MouseLeftButtonUp += (_, _) => SaveKeys(_keys with { Anim = anim });
        shell.MouseEnter += (_, _) => ScaleCard(scale, 1.03, 120);
        shell.MouseLeave += (_, _) => ScaleCard(scale, 1.0, 110);
        shell.MouseLeftButtonDown += (_, _) => ScaleCard(scale, 0.97, 70);
        shell.MouseLeftButtonUp += (_, _) => ScaleCard(scale, shell.IsMouseOver ? 1.03 : 1.0, 110);

        _keysCards.Add((row, shell, anim));
        return shell;
    }

    /// <summary>The canvas as screen pixels: the keys' light is linear, the screen's is not.</summary>
    private static void Paint(float[,,] image, byte[] bgr)
    {
        for (int y = 0; y < PixelPictures.H; y++)
        {
            for (int x = 0; x < PixelPictures.W; x++)
            {
                int o = ((y * PixelPictures.W) + x) * 4;
                for (int i = 0; i < 3; i++)
                {
                    bgr[o + 2 - i] = (byte)(Math.Pow(Math.Clamp(image[y, x, i], 0, 1), 1 / 2.2) * 255);
                }
            }
        }
    }
}
