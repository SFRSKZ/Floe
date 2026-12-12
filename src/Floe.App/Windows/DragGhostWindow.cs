using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Floe.Core.Interop;

namespace Floe.App.Windows;

/// <summary>
/// The icon carried off the dock. The dock's window ends at its frame, so once a dragged icon leaves the dock it is
/// shown here instead: a small click-through window that rides on the cursor, with a word under the icon saying what
/// letting go will do (take it off the dock, or close the app).
/// </summary>
internal sealed class DragGhostWindow : Window
{
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;

    private readonly Image _image = new() { Stretch = Stretch.Uniform, Opacity = .85 };
    private readonly TextBlock _label = new()
    {
        Foreground = Brushes.White,
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    private IntPtr _hwnd;

    public DragGhostWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Floe Drag";
        // off screen until the first move puts it under the cursor
        Left = -32000;
        Top = -32000;

        var pill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x14, 0x16, 0x1C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2, 9, 3),
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = _label,
        };

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(_image);
        stack.Children.Add(pill);
        Content = stack;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowStyling.MakeClickThrough(_hwnd);
    }

    /// <summary>
    /// Shows <paramref name="icon"/> at <paramref name="sizePx"/> screen pixels with <paramref name="label"/> under it,
    /// on the cursor.
    /// </summary>
    public void Present(ImageSource? icon, double sizePx, string label)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var size = Math.Max(16, sizePx / Math.Max(.5, dpi.DpiScaleX));
        _image.Source = icon;
        _image.Width = size;
        _image.Height = size;
        _label.Text = label;
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        Follow();
    }

    /// <summary>Moves the window so the icon's middle sits on the cursor.</summary>
    public void Follow()
    {
        if (_hwnd == IntPtr.Zero || !IsVisible)
        {
            return;
        }

        var (x, y) = ScreenInput.GetCursorPosition();
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        var icon = (int)Math.Round(_image.ActualHeight * dpi.DpiScaleY);
        SetWindowPos(_hwnd, HwndTopmost, x - (width / 2), y - (icon / 2), 0, 0, SwpNoSize | SwpNoActivate);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
