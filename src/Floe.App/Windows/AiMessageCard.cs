using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Windows;

/// <summary>
/// A message from an AI app, on a card over the dock in the dock's own theme: dark glass, or the flat plate with the
/// strip colour in the cyber looks. A window of its own that takes no focus and no clicks, so it shows over a film or a
/// game without disturbing it; one card at a time, the rest wait their turn.
/// </summary>
internal sealed class AiMessageCard : Window
{
    private const int MaxQueued = 4;
    private readonly Queue<AiMessage> _queue = new();
    private readonly DispatcherTimer _timer = new();
    private readonly Func<Point> _anchor;
    private readonly TranslateTransform _lift = new();
    private bool _showing;
    private AiMessage? _current;

    public AiMessageCard(Func<Point> anchor)
    {
        _anchor = anchor;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        _timer.Tick += (_, _) => Dismiss();
        Cursor = System.Windows.Input.Cursors.Hand;
        MouseLeftButtonUp += (_, e) =>
        {
            if (_current is null) return;
            e.Handled = true;
            if (_current.Heading is null) AiMessages.Open(_current);
            Dismiss();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // takes no focus and stays out of Alt+Tab; a click on it opens the app and clears the message
            const int noActivate = 0x08000000, toolWindow = 0x80;
            var style = GetWindowLongPtr(hwnd, -20).ToInt64();
            SetWindowLongPtr(hwnd, -20, new IntPtr(style | noActivate | toolWindow));
        };
    }

    public void Post(AiMessage message)
    {
        if (_showing)
        {
            if (_queue.Count < MaxQueued) _queue.Enqueue(message);
            return;
        }

        Present(message);
    }

    /// <summary>Shows a message at once in place of the one on the card, for a card that follows something as it happens.</summary>
    public void Say(AiMessage message, double seconds)
    {
        bool up = _showing && _timer.IsEnabled;
        Present(message, rise: !up);
        _timer.Interval = TimeSpan.FromSeconds(seconds);
    }

    private void Present(AiMessage message, bool rise = true)
    {
        _showing = true;
        _current = message;
        var card = Build(message);
        // measured on its own: the window has no template to measure it through until it is shown
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = card.DesiredSize;
        Content = card;
        var at = _anchor();
        Left = at.X - (size.Width / 2);
        Top = at.Y - size.Height;
        if (rise) Opacity = 0;
        if (!IsVisible) Show();
        WindowStyling.BringToTop(new WindowInteropHelper(this).Handle);

        if (rise) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        if (rise) _lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        // long enough to read it: a few seconds, more for a longer message
        _timer.Interval = TimeSpan.FromSeconds(Math.Min(11, 4.5 + ((message.Title.Length + message.Body.Length) * 0.035)));
        _timer.Stop();
        _timer.Start();
    }

    private void Dismiss()
    {
        _timer.Stop();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260));
        fade.Completed += (_, _) =>
        {
            if (Opacity > .01) return;
            if (_queue.Count > 0) Present(_queue.Dequeue());
            else
            {
                _showing = false;
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fade);
    }

    private FrameworkElement Build(AiMessage message)
    {
        var card = GlassSettings.Cyber ? (Floe.Core.Services.Product.Br ? BuildBr(message) : BuildCyber(message)) : BuildGlass(message);
        card.RenderTransform = _lift;
        card.Margin = new Thickness(22, 14, 22, 22);
        card.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Direction = 270, Opacity = .5, Color = Colors.Black };
        return card;
    }

    private static TextBlock Text(string text, double size, FontWeight weight, Brush brush, int lines = 1, double max = 340, bool title = false)
        => new()
        {
            Text = text, FontSize = size, FontWeight = weight, Foreground = brush, FontFamily = title && GlassSettings.Cyber ? CyberLook.Title : CyberLook.UiFont,
            TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = max, MaxHeight = lines > 1 ? lines * size * 1.45 : double.PositiveInfinity,
        };

    private static FrameworkElement BuildGlass(AiMessage message)
    {
        var white = Brushes.White;
        var soft = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF));
        var dim = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF));
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Text(message.App, 10.5, FontWeights.Normal, dim));
        lines.Children.Add(Text(message.Title, 14, FontWeights.SemiBold, white));
        if (message.Body.Length > 0) lines.Children.Add(new ContentControl { Content = Text(message.Body, 12.5, FontWeights.Normal, soft, 3), Margin = new Thickness(0, 3, 0, 0) });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (message.Icon is { } icon)
        {
            var image = new Image { Source = icon, Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            row.Children.Add(image);
        }

        row.Children.Add(lines);
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1B, 0x1C, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(14, 12, 18, 13),
            Child = row,
        };
    }

    // the 1982 card: a square slab of black with an amber edge, dust over it, all seen through the Trinitron
    private static FrameworkElement BuildBr(AiMessage message)
    {
        var look = CyberLook.Current;
        var amber = new SolidColorBrush(look.Accent);
        var ink = new SolidColorBrush(look.Ink);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Text($"{message.App.ToUpper(Loc.Culture)}  ·  {DateTime.Now:HH:mm}", 10, FontWeights.Normal, amber, title: true));
        lines.Children.Add(Text(message.Title, 14, FontWeights.Bold, ink, max: 360, title: true));
        if (message.Body.Length > 0) lines.Children.Add(new ContentControl { Content = Text(message.Body, 14, FontWeights.Medium, new SolidColorBrush(Color.FromRgb((byte)((look.Ink.R * .78) + (look.Body.R * .22)), (byte)((look.Ink.G * .78) + (look.Body.G * .22)), (byte)((look.Ink.B * .78) + (look.Body.B * .22)))), 3), Margin = new Thickness(0, 3, 0, 0) });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Rectangle { Width = 2, Fill = amber, Margin = new Thickness(0, 1, 12, 1) });
        if (message.Icon is { } icon)
        {
            var image = new Image { Source = icon, Width = 76, Height = 76, Margin = new Thickness(-2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            row.Children.Add(image);
        }

        row.Children.Add(lines);
        var slab = new Grid { Background = new SolidColorBrush(look.Body) };
        slab.Children.Add(new Border { Padding = new Thickness(12, 10, 20, 11), Child = row });
        slab.Children.Add(new Rectangle { IsHitTestVisible = false, Fill = DockWindow.BrTexture("BrDust.png", 640, 160, true), Opacity = .4 });
        slab.Children.Add(new Rectangle { IsHitTestVisible = false, Fill = DockWindow.BrTexture("BrScratch.png", 800, 200, true), Opacity = .2 });
        slab.Children.Add(new Rectangle { Height = 1, Fill = amber, VerticalAlignment = VerticalAlignment.Bottom });
        if (Effects.Glass.CrtEffect.IsAvailable)
        {
            var crt = new Effects.Glass.CrtEffect();
            slab.SizeChanged += (_, e) => crt.Size(e.NewSize.Width, e.NewSize.Height);
            slab.Effect = crt;
            crt.Run(true);
            slab.Unloaded += (_, _) => crt.Run(false);
        }

        // the outer grid carries the shadow; the effect sits inside it
        return new Grid { Children = { slab } };
    }

    private static FrameworkElement BuildCyber(AiMessage message)
    {
        var look = CyberLook.Current;
        var strip = new SolidColorBrush(look.Strip);
        var ink = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEE));
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Text($"// {message.Heading ?? Loc.T("YENİ MESAJ")} // {message.App.ToUpper(Loc.Culture)}", Floe.Core.Services.Product.Br ? 10.5 : 13, FontWeights.Bold, strip, title: true));
        lines.Children.Add(Text(message.Title, Floe.Core.Services.Product.Br ? 14 : 17, FontWeights.Bold, Brushes.White, max: 360, title: true));
        if (message.Body.Length > 0) lines.Children.Add(new ContentControl { Content = Text(message.Body, 14.5, FontWeights.Medium, ink, 3), Margin = new Thickness(0, 2, 0, 0) });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Rectangle { Width = 4, Fill = strip, Margin = new Thickness(0, 1, 12, 1) });
        if (message.Icon is { } icon)
        {
            // the cyber card's icon fills the room beside the strip: big, centred on the card's height
            var image = new Image { Source = icon, Width = 76, Height = 76, Margin = new Thickness(-2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.95 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            row.Children.Add(image);
        }

        row.Children.Add(lines);
        var grid = new Grid();
        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x0B, 0x10)),
            BorderBrush = strip, BorderThickness = new Thickness(1.5),
            Padding = new Thickness(12, 10, 20, 11),
            Child = row,
        });
        // the cut corner the cyber cards wear
        grid.Children.Add(new Polygon
        {
            Points = [new Point(0, 12), new Point(12, 12), new Point(12, 0)],
            Fill = new SolidColorBrush(look.Accent), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Width = 12, Height = 12,
        });
        return grid;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
