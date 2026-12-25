using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.Cyber;
using Floe.App.Effects.Glass;
using Floe.App.Effects.MetalRim;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Windows;

/// <summary>
/// The dock's glass for popups: the live screen behind it with the dock's vibrancy, tint and
/// sheen, edged with the rim chosen for the dock (metal or a hairline).
/// Children go on top; layers are inserted underneath them.
/// </summary>
public sealed class GlassPanel : Grid
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(GlassPanel), new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    private static readonly string NoFx = Environment.GetEnvironmentVariable("FLOE_NOFX") ?? "";

    /// <summary>Extra shade over the dock's tint: text needs more contrast than icons do.</summary>
    private static readonly Brush ReadingShadeBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x8C, 0x08, 0x09, 0x0C)));

    private readonly GlassBackdrop _backdrop = new();
    private readonly Rectangle _tint = new() { Fill = DockWindow.BuildGlassBrush(), IsHitTestVisible = false };
    private readonly Rectangle _shade = new() { Fill = ReadingShadeBrush, IsHitTestVisible = false };
    private readonly Rectangle _sheen = new() { Fill = Frozen(DockWindow.BuildSheenBrush()), IsHitTestVisible = false };
    private readonly Rectangle _hairline = new() { Stroke = DockWindow.BuildRimBrush(), StrokeThickness = 1, IsHitTestVisible = false };
    private readonly Border _metalSurface = new() { Background = Brushes.Transparent, IsHitTestVisible = false };
    private readonly RectangleGeometry _clip = new();
    // the menu's own margin leaves room for only a thin bar
    private readonly ItemPlate _cyberEdge = new() { Bar = 4 };
    private MetalRimEffect? _metal;

    public GlassPanel()
    {
        _backdrop.Clip = _clip;
        _tint.Clip = _clip;
        _shade.Clip = _clip;
        _sheen.Clip = _clip;

        Loaded += (_, _) =>
        {
            Children.Insert(0, _backdrop);
            Children.Insert(1, _tint);
            Children.Insert(2, _shade);
            Children.Insert(3, _sheen);
            Children.Insert(4, _cyberEdge);
            Children.Add(_hairline);
            Children.Add(_metalSurface);
            ApplyRim();
            ApplySurface();
            GlassSettings.Changed += OnGlassSettingsChanged;
        };
        Unloaded += (_, _) =>
        {
            GlassSettings.Changed -= OnGlassSettingsChanged;
            foreach (var layer in new UIElement[] { _backdrop, _tint, _shade, _sheen, _hairline, _metalSurface, _cyberEdge })
            {
                Children.Remove(layer);
            }
        };
        MouseMove += (_, e) =>
        {
            // the metal's highlight follows the pointer, as it does on the dock
            if (_metal is not null && ActualWidth > 0 && ActualHeight > 0)
            {
                var p = e.GetPosition(this);
                _metal.CursorX = Math.Clamp(p.X / ActualWidth, 0, 1);
                _metal.CursorY = Math.Clamp(p.Y / ActualHeight, 0, 1);
            }
        };
    }

    /// <summary>How much of the extra reading shade lies over the tint, 0..1; lighter lets more of the glass show.</summary>
    public double ReadingShade
    {
        get => _shade.Opacity;
        set => _shade.Opacity = value;
    }

    /// <summary>How dark the full shade is, 0..1. A wide panel of small text lies over whole pages of other text, so it asks for more.</summary>
    public double ShadeStrength
    {
        get => ((SolidColorBrush)_shade.Fill).Color.A / 255.0;
        set => _shade.Fill = Frozen(new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Clamp(value, 0, 1) * 255), 0x08, 0x09, 0x0C)));
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>
    /// Off leaves the hairline edge in place of the metal rim: the shader works in device pixels and
    /// on some windows (the settings panel) it drifts off the border it is meant to sit on.
    /// </summary>
    public bool MetalRimEnabled { get; set; } = true;

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        var radius = CornerRadius;
        _clip.Rect = new Rect(size);
        _clip.RadiusX = _clip.RadiusY = radius;
        _hairline.RadiusX = _hairline.RadiusY = radius;
        _metalSurface.CornerRadius = new System.Windows.CornerRadius(radius);
        if (_metal is not null && size.Width > 0 && size.Height > 0)
        {
            // the rim shader works in device pixels; this panel is laid out in DIP
            var dpi = VisualTreeHelper.GetDpi(this);
            _metal.Size = new Size(size.Width * dpi.DpiScaleX, size.Height * dpi.DpiScaleY);
            _metal.CornerRadius = radius * dpi.DpiScaleX;
        }

        return size;
    }

    private void OnGlassSettingsChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnGlassSettingsChanged));
            return;
        }

        _tint.Fill = DockWindow.BuildGlassBrush();
        _hairline.Stroke = DockWindow.BuildRimBrush();
        ApplyRim();
        ApplySurface();
    }

    // a cyber theme has no glass: the item frame stands in for all of it
    private void ApplySurface()
    {
        bool cyber = GlassSettings.Cyber;
        var glass = cyber ? Visibility.Collapsed : Visibility.Visible;
        _backdrop.Visibility = _tint.Visibility = _shade.Visibility = _sheen.Visibility = _hairline.Visibility = glass;
        _cyberEdge.Visibility = cyber ? Visibility.Visible : Visibility.Collapsed;
        TextElement.SetFontFamily(this, CyberLook.UiFont);
        _cyberEdge.InvalidateVisual();
    }

    private void ApplyRim()
    {
        _metal = !MetalRimEnabled ? null : GlassSettings.Rim switch
        {
            _ when GlassSettings.Cyber => null,
            RimStyle.MetalSilver => MetalRimEffect.ApplyPreset("silver", true),
            RimStyle.MetalGold => MetalRimEffect.ApplyPreset("gold", true),
            RimStyle.MetalChromatic => MetalRimEffect.ApplyPreset("chromatic", true),
            _ => null,
        };
        if (_metal is { IsAvailable: false } || NoFx.Contains("metal") || !RenderCapability.IsPixelShaderVersionSupported(3, 0))
        {
            _metal = null;
        }

        if (_metal is not null)
        {
            // the dock's settings for its rim
            _metal.Thickness = 1.8;
            _metal.GlowGain = 0.45;
            // before the first layout RenderSize is 0;0, which the effect rejects; ArrangeOverride sets it then
            var dpi = VisualTreeHelper.GetDpi(this);
            if (RenderSize.Width > 0 && RenderSize.Height > 0)
            {
                _metal.Size = new Size(RenderSize.Width * dpi.DpiScaleX, RenderSize.Height * dpi.DpiScaleY);
            }
            _metal.CornerRadius = CornerRadius * dpi.DpiScaleX;
        }

        _metalSurface.Effect = _metal;
        _metalSurface.Visibility = _metal is null ? Visibility.Collapsed : Visibility.Visible;
        _hairline.Visibility = _metal is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

/// <summary>
/// The screen behind the host window or popup, captured at half resolution with no blur and
/// lifted with the dock's vibrancy shader. Live while the host is excluded from capture; with
/// exclusion off (FLOE_NOFX=exclude, for screenshots) a single grab taken as it opens.
/// </summary>
internal sealed class GlassBackdrop : FrameworkElement
{
    private static readonly string NoFx = Environment.GetEnvironmentVariable("FLOE_NOFX") ?? "";

    private readonly Image _small = new() { Stretch = Stretch.Fill };
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private BackdropCapture? _capture;
    private WriteableBitmap? _bitmap;
    private HwndSource? _source;
    private HwndSourceHook? _moveHook;

    public GlassBackdrop()
    {
        IsHitTestVisible = false;
        // the capture is half resolution and linear upscaling is cheap; the image stays sharp
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
        if (RenderCapability.IsPixelShaderVersionSupported(3, 0) && !NoFx.Contains("vibrancy"))
        {
            _image.Effect = new VibrancyEffect();
        }

        AddVisualChild(_image);
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => _image;

    protected override Size MeasureOverride(Size availableSize) => default;

    protected override Size ArrangeOverride(Size finalSize)
    {
        // the capture covers the whole host window; line it up with the screen behind
        if (_source?.RootVisual is FrameworkElement root && root.IsAncestorOf(this))
        {
            var origin = TransformToAncestor(root).Transform(default);
            _image.Arrange(new Rect(-origin.X, -origin.Y, root.ActualWidth, root.ActualHeight));
        }
        else
        {
            _image.Arrange(new Rect(finalSize));
        }

        return finalSize;
    }

    private void Attach()
    {
        _source = PresentationSource.FromVisual(this) as HwndSource;
        if (_source is null)
        {
            return;
        }

        if (!NoFx.Contains("exclude"))
        {
            CaptureReveal.Exclude(_source.Handle);
            _capture ??= new BackdropCapture(this, _source.Handle, Present);
            // callers place their window after showing it: without this the frame grabbed at the
            // old rectangle stays on screen until the worker's idle wait runs out
            if (_moveHook is null)
            {
                _moveHook = OnWindowMessage;
                _source.AddHook(_moveHook);
            }
        }
        else
        {
            // callers place their window after showing it; grab once that has happened
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(GrabOnce));
        }

        InvalidateArrange();
    }

    private void Detach()
    {
        if (_source is not null && _moveHook is not null)
        {
            _source.RemoveHook(_moveHook);
            _moveHook = null;
        }

        _capture?.Dispose();
        _capture = null;
        if (_source is not null) CaptureReveal.Forget(_source.Handle);
        _source = null;
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WM_MOVE / WM_WINDOWPOSCHANGED: the capture rectangle is stale, grab from the new one now
        if (msg is 0x0003 or 0x0046)
        {
            _capture?.Wake();
        }

        return IntPtr.Zero;
    }

    private void GrabOnce()
    {
        if (_source is null || !ScreenInput.TryGetWindowRect(_source.Handle, out var rect))
        {
            return;
        }

        var sourceWidth = rect.Right - rect.Left;
        var sourceHeight = rect.Bottom - rect.Top;
        var width = Math.Max(1, (sourceWidth + 1) / 2);
        var height = Math.Max(1, (sourceHeight + 1) / 2);
        var pixels = ScreenCapture.CaptureScaled(rect.Left, rect.Top, sourceWidth, sourceHeight, width, height, out var stride);
        if (pixels is not null)
        {
            Present(pixels, width, height, stride);
        }
    }

    private void Present(byte[] pixels, int width, int height, int stride)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
        {
            // the capture size, scaled up to the panel (as the dock does)
            _bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
            _small.Source = _bitmap;
            _small.Width = width;
            _small.Height = height;
            _small.Measure(new Size(width, height));
            _small.Arrange(new Rect(0, 0, width, height));
            var drawing = new GeometryDrawing(
                new VisualBrush(_small) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, width, height) },
                null,
                new RectangleGeometry(new Rect(0, 0, width, height)));
            _image.Source = new DrawingImage(drawing);
            InvalidateArrange();
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
    }
}
