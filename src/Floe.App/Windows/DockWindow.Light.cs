using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Floe.App.Effects.Gpu;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Windows;

/// <summary>
/// The light (or the liquid) inside the glass dock. It is a GPU layer right behind the dock that the dock's own glass
/// looks through, so it is frosted and bent like everything else behind it. The layer covers the room the capsule can
/// move in and never changes size while the pointer plays; the scene cuts itself to the capsule as it stands.
/// On the taskbar it fills the whole bar, under it as under the dock, while the visualizer stays over it.
/// </summary>
public partial class DockWindow
{
    private GpuLayerWindow? _lightLayer;
    private IDockLight? _lightScene;
    private DockLight _lightKind;
    private DispatcherTimer? _lightTimer;
    private DateTime _lightFailed = DateTime.MinValue;
    private bool _lightShown;
    // the still light of the lite level: it plays until here, then holds its picture
    private DateTime _lightSettled = DateTime.MinValue;
    private DockOutline? _lightOutline;
    private Int32Rect _lightPixels;

    /// <summary>The window the visualizer goes under: the light keeps its place between it and the dock.</summary>
    /// <remarks>A new light is born on top of everything and moves under the dock on its own thread: until it is there,
    /// "under the light" would leave the visualizer in front of the dock.</remarks>
    private IntPtr UnderDock => _lightShown && _lightLayer is { Halted: false } layer && layer.Handle != IntPtr.Zero && WindowStyling.IsAbove(_hwnd, layer.Handle) ? layer.Handle : _hwnd;

    private void InitializeLight()
    {
        if (_glassPreview || NoFx.Contains("light")) return;
        _lightTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _lightTimer.Tick += (_, _) => ApplyLight();
        _lightTimer.Start();
        GlassSettings.Changed += OnLightSettingChanged;
        Closed += (_, _) =>
        {
            _lightTimer?.Stop();
            GlassSettings.Changed -= OnLightSettingChanged;
            DropLight();
        };
    }

    private void OnLightSettingChanged() => Dispatcher.BeginInvoke(() =>
    {
        SettleLight();
        ApplyLight();
    });

    // a light that holds still plays a moment first, so it has faded in and taken on a change
    private void SettleLight()
    {
        _lightSettled = DateTime.UtcNow + TimeSpan.FromSeconds(1.5);
        PaceLight();
    }

    private void ApplyLight()
    {
        var kind = GlassSettings.Cyber || DockSettings.Vertical ? DockLight.Off : GlassSettings.DockLight;
        if (_lightLayer is { Halted: true })
        {
            Log("dock light: the layer halted");
            _lightFailed = DateTime.UtcNow;
            DropLight();
        }

        if (_lightScene is DockLightScene lit) lit.Tint = GlassSettings.NeonTint;
        if (kind != _lightKind || kind == DockLight.Off) DropLight();
        // the glass's bent rim would smear a thin tube over the whole band it lies in, so under one the glass is flat
        // (and would round off the straight beams and facets of the prismatic ones)
        bool fine = DockLightScene.Sharp(kind);
        if (_backdropCapture is GpuBackdropCapture capture) capture.Fine = fine;
        if (_liquid is not null && _liquid.Refraction != (fine ? 0 : 1)) _liquid.Refraction = fine ? 0 : 1;
        if (kind == DockLight.Off || DateTime.UtcNow - _lightFailed < TimeSpan.FromSeconds(20)) return;

        // the dock asleep, hidden or on its way is no glass to stand in
        bool show = IsVisible && _shown && !_fullscreenHidden && !_dozing && !_dozeHidden && !_particleHiding && _particleRun is null && _sleepRun is null;
        if (!show && _lightLayer is null) return;
        if (_lightLayer is null)
        {
            _lightKind = kind;
            _lightScene = kind == DockLight.Liquid ? new DockLiquidScene() : new DockLightScene(kind);
            try
            {
                _lightLayer = new GpuLayerWindow(_lightScene, capturable: true);
            }
            catch (Exception ex)
            {
                Log($"dock light: {ex.Message}");
            }

            if (_lightLayer is null || _lightLayer.Handle == IntPtr.Zero)
            {
                _lightFailed = DateTime.UtcNow;
                DropLight();
                return;
            }

            Log($"dock light: {kind}");
        }

        FollowLight();
        if (show != _lightShown)
        {
            _lightShown = show;
            SettleLight();
            _lightLayer.SetRunning(show);
            if (show)
            {
                _lightLayer.PlaceBelowDock(_hwnd);
                if (!TaskbarOn) _visualizerWindow?.PlaceBelowDock(UnderDock);
            }
        }

        // the taskbar's visualizer lies over the bar, so there the light only has the bar to stay under
        else if (show && TaskbarOn) KeepLightUnderBar();

        // both windows move on threads of their own, so the order is looked at, not assumed: dock, light, visualizer
        else if (show && _visualizerWindow is { Showing: true } visualizer && visualizer.TopHandle is var top && top != IntPtr.Zero && _lightLayer.Handle != IntPtr.Zero)
        {
            if (!WindowStyling.IsAbove(_hwnd, _lightLayer.Handle)) _lightLayer.PlaceBelowDock(_hwnd);
            else if (WindowStyling.IsAbove(top, _lightLayer.Handle)) visualizer.PlaceBelowDock(_lightLayer.Handle);
        }

        // a still light is drawn seldom: every frame of it is a frame of the glass too
        PaceLight();
    }

    private void KeepLightUnderBar()
    {
        if (_lightShown && _lightLayer is { Halted: false } layer && layer.Handle != IntPtr.Zero && !WindowStyling.IsAbove(_hwnd, layer.Handle)) layer.PlaceBelowDock(_hwnd);
    }

    // a tube has to stay on the swell while it moves, so then it is drawn at the full rate, not at the animating dock's half
    private void PaceLight()
    {
        bool still = !Performance.AmbientMotion && DateTime.UtcNow > _lightSettled;
        if (_backdropCapture is GpuBackdropCapture capture) capture.Lit = _lightShown && !still;
        if (_lightLayer is { } held) held.OnDemand = still;
        if (_lightLayer is { } layer && _lightScene is { } scene) layer.Fps = DockLightScene.Fine(_lightKind) && EffectiveBulge > .05 ? 60 : scene.Quiet ? 24 : 0;
    }

    private void DropLight()
    {
        _lightLayer?.Dispose();
        _lightLayer = null;
        _lightScene = null;
        _lightKind = DockLight.Off;
        _lightShown = false;
    }

    /// <summary>Hands the light the capsule as it stands this frame.</summary>
    private void FollowLight()
    {
        if (_lightLayer is not { } layer || _lightScene is not { } scene || !IsVisible) return;
        // the taskbar never swells, and its glass runs past both ends of the monitor: there the layer is the bar itself
        double room = TaskbarOn ? 0 : MaxBulge + 2, inset = TaskbarOn ? 0 : .5;
        double left = TaskbarOn ? BarLeft : 0, right = TaskbarOn ? BarRight : _windowWidth;
        try
        {
            var from = Root.PointToScreen(new Point(left, RestTop - room));
            var to = Root.PointToScreen(new Point(right, RestTop + RestBarHeight));
            var pixels = new Int32Rect((int)Math.Round(from.X), (int)Math.Round(from.Y), (int)Math.Round(to.X - from.X), (int)Math.Round(to.Y - from.Y));
            if (pixels.Width < 8 || pixels.Height < 8) return;
            var shape = BulgeShape;
            // half a DIP inside the glass on every side, and a little under its swell: a frame's delay stays covered
            scene.Dock = new DockOutline(
                (float)(_capsuleLeft - left + inset), (float)(room + inset), (float)(_capsuleWidth - (2 * inset)), (float)(RestBarHeight - (2 * inset)), TaskbarOn ? 0 : (float)CornerRadius - .5f,
                (float)(EffectiveBulge * .93), (float)_currentHoverX, (float)shape.Sigma * .97f, (float)shape.Plateau);
            if (scene is DockLiquidScene liquid) liquid.ShipFrom = _mediaReveal > .05 ? (float)(_taskbarMediaLeft + MediaWidth - _capsuleLeft) : 0;
            // in the glass strip the start button stands in the middle of the bar, with no end of it to itself
            if (scene is DockLightScene inside) inside.Start = _startDivider.IsVisible && (!TaskbarOn || Crown) ? (float)(Canvas.GetLeft(_startDivider) + (_startDivider.Width / 2) - _capsuleLeft - inset) : 0;
            if (DockLightScene.Fine(_lightKind)) PaceLight();
            layer.Place(pixels, pixels.Height / (room + RestBarHeight), _hwnd);
            // a held light is drawn again only when the capsule moves
            if (scene.Dock == _lightOutline && pixels == _lightPixels) return;
            _lightOutline = scene.Dock;
            _lightPixels = pixels;
            if (layer.OnDemand) layer.RequestFrame();
        }
        catch (InvalidOperationException)
        {
            // the window is closing
        }
    }

    /// <summary>The pointer over the dock, for the liquid; null when it has left.</summary>
    private void StirLight(double? x)
    {
        if (_lightScene is not DockLiquidScene liquid) return;
        liquid.Pointer = x is { } at ? (float)(at - _capsuleLeft) : float.NaN;
        if (x is not null && _lightLayer is { } layer) layer.Fps = 0;
    }
}
