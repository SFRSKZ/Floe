using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Floe.App.Effects.Cyber;
using Floe.App.Effects.Glass;
using Floe.App.Effects.MiddleEarth;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Windows;

/// <summary>
/// The leading Start button. Shared by both products: the plain dock draws a dot-matrix glyph, while the
/// Cyberpunk edition draws a chamfered angular Start badge.
/// </summary>
public partial class DockWindow
{
    private const double StartWidth = 40;
    private const double StartGap = 14;
    private const double StartGlyph = 28;
    // the start and quick-settings glyphs: larger on the dock, and larger still on the taskbar, whose root is drawn
    // at TaskbarScale (about 0.7), so they come out about 28 DIP on screen in both
    private const double DockButtonGlyph = 34, TaskbarButtonGlyph = 40;
    private const double DockMedallionGlyph = 52, TaskbarMedallionGlyph = 56;

    private double ButtonGlyph => TaskbarOn ? TaskbarButtonGlyph : DockButtonGlyph;
    private double MedallionGlyph => TaskbarOn ? TaskbarMedallionGlyph : DockMedallionGlyph;
    private double _appliedButtonGlyph = StartGlyph;

    // icons begin after the start button and its divider
    private const double LeadX = PadX + StartWidth + StartGap;

    private readonly Grid _start = new() { Width = StartWidth, Height = StartWidth, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly Image _startGlyph = new() { Width = StartGlyph, Height = StartGlyph, IsHitTestVisible = false };
    private readonly CyberStartGlyph _cyberStart = new(StartGlyph);
    private readonly RohanStartGlyph _rohanStart = new(StartGlyph);
    private readonly TronStartGlyph _tronStart = new(StartGlyph);
    private readonly Rectangle _startDivider = new() { Width = 1, Height = 34, RadiusX = 0.5, RadiusY = 0.5, IsHitTestVisible = false };
    private readonly ScaleTransform _startScale = new(1, 1);

    private void InitializeStartButton()
    {
        _start.ToolTip = Loc.T("Başlat");
        _start.RenderTransformOrigin = new Point(0.5, 0.5);
        _start.RenderTransform = _startScale;
        _start.Children.Add(_startGlyph);
        _start.Children.Add(_cyberStart);
        _rohanStart.HorizontalAlignment = HorizontalAlignment.Center;
        _rohanStart.VerticalAlignment = VerticalAlignment.Center;
        _rohanStart.Margin = new Thickness(-10);
        _tronStart.HorizontalAlignment = HorizontalAlignment.Center;
        _tronStart.VerticalAlignment = VerticalAlignment.Center;
        _tronStart.Margin = new Thickness(-10);
        _rohanStart.SetSize(MedallionGlyph);
        _tronStart.SetSize(MedallionGlyph);
        _start.Children.Add(_rohanStart);
        _start.Children.Add(_tronStart);
        _start.MouseLeftButtonUp += (_, _) =>
        {
            _cyberStart.Pressed(false);
            _rohanStart.Pressed(false);
            _tronStart.Pressed(false);
            DesktopController.OpenStartMenu();
        };
        _start.MouseEnter += (_, _) =>
        {
            AnimateStart(GlassSettings.Cyber ? 1 : 1.12, 1);
            if (GlassSettings.Cyber) _cyberStart.Engage(true);
            if (GlassSettings.MiddleEarth) _rohanStart.Engage(true);
            if (GlassSettings.Tron) _tronStart.Engage(true);
        };
        _start.MouseLeave += (_, _) =>
        {
            AnimateStart(1, GlassSettings.Cyber || GlassSettings.MiddleEarth || GlassSettings.Tron ? 1 : 0.82);
            _cyberStart.Engage(false);
            _cyberStart.Pressed(false);
            _rohanStart.Engage(false);
            _rohanStart.Pressed(false);
            _tronStart.Engage(false);
            _tronStart.Pressed(false);
        };
        _start.MouseLeftButtonDown += (_, _) =>
        {
            if (GlassSettings.Cyber) _cyberStart.Pressed(true);
            if (GlassSettings.MiddleEarth) _rohanStart.Pressed(true);
            if (GlassSettings.Tron) _tronStart.Pressed(true);
        };
        _startGlyph.Opacity = 0.82;
        RenderOptions.SetBitmapScalingMode(_startGlyph, BitmapScalingMode.HighQuality);

        _startDivider.Fill = _lineBrush;
        _clockLayer.Children.Add(_start);
        _clockLayer.Children.Add(_startDivider);

        UpdateStartGlyph();
        DesktopButtonSettings.Changed += OnStartSettingsChanged;
        DpiChanged += (_, _) => UpdateStartGlyph();
        Closed += (_, _) => DesktopButtonSettings.Changed -= OnStartSettingsChanged;
    }

    private void OnStartSettingsChanged() => Dispatcher.BeginInvoke(UpdateStartGlyph);

    /// <summary>Sizes the start and quick-settings glyphs for the dock or the taskbar.</summary>
    private void ApplyButtonGlyphSize()
    {
        var size = ButtonGlyph;
        if (size == _appliedButtonGlyph) return;
        _appliedButtonGlyph = size;
        _cyberStart.SetSize(size);
        _rohanStart.SetSize(MedallionGlyph);
        _tronStart.SetSize(MedallionGlyph);
        _startGlyph.Width = _startGlyph.Height = size;
        _cyberSettings.SetSize(size);
        _settingsGlyph.Width = _settingsGlyph.Height = size;
        UpdateStartGlyph();
        if (!GlassSettings.Cyber) _settingsGlyph.Source = ThemeGlyphs.Render("settings", size, InkGlyphColor, VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    private void UpdateStartGlyph()
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        bool cyber = GlassSettings.Cyber;
        bool middleEarth = GlassSettings.MiddleEarth;
        bool tron = GlassSettings.Tron;
        _cyberStart.Visibility = cyber ? Visibility.Visible : Visibility.Collapsed;
        _rohanStart.Visibility = middleEarth ? Visibility.Visible : Visibility.Collapsed;
        _tronStart.Visibility = tron ? Visibility.Visible : Visibility.Collapsed;
        _startGlyph.Visibility = cyber || middleEarth || tron ? Visibility.Collapsed : Visibility.Visible;
        if (cyber)
        {
            var look = CyberLook.Current;
            _cyberStart.Paint(StartGlyphColor, CyberLook.Readable(look.Accent, look.Body));
            return;
        }
        if (middleEarth)
        {
            _rohanStart.SetTheme(GlassSettings.Theme);
            return;
        }
        if (tron)
        {
            _tronStart.SetAres(GlassSettings.Theme == DockTheme.TronAres);
            return;
        }

        _startGlyph.Source = ThemeGlyphs.Render("desktop", _appliedButtonGlyph, StartGlyphColor, dpi);
        _startGlyph.Opacity = 0.82;
    }

    private void AnimateStart(double scale, double opacity)
    {
        var duration = TimeSpan.FromMilliseconds(160);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        _startScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        _startScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        _startGlyph.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, duration) { EasingFunction = ease });
    }

    /// <summary>
    /// The Start menu just came up (the button, the Win key or Ctrl+Esc): as a taskbar, slide it over our start button.
    /// </summary>
    private void PlaceStartMenu(IntPtr hwnd)
    {
        if (!DockSettings.TaskbarOn || !IsVisible || _fullscreenHidden || !StartMenuPlacer.IsStartMenu(hwnd)) return;
        try
        {
            var center = _start.PointToScreen(new Point(StartWidth / 2, StartWidth / 2));
            StartMenuPlacer.MoveTo(hwnd, (int)Math.Round(center.X), Log);
        }
        catch (InvalidOperationException)
        {
            // the button is not in a visible tree right now
        }
    }

    private void PositionStartButton()
    {
        var left = StartButtonLeft;
        Canvas.SetLeft(_start, left);
        Canvas.SetTop(_start, RestTop + ((RestBarHeight - StartWidth) / 2));
        Canvas.SetLeft(_startDivider, left + StartWidth + (StartGap / 2));
        Canvas.SetTop(_startDivider, RestTop + ((RestBarHeight - _startDivider.Height) / 2));
    }
}
