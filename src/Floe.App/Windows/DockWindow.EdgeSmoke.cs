using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Floe.App.Effects.Gpu;
using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Models;

namespace Floe.App.Windows;

/// <summary>
/// Smoke off the dock's outer line (DockSmokeScene): a click-through GPU layer right under the dock, larger than it.
/// The layer stands for the dock at its full size and never moves or resizes with it; the outline in it does.
/// </summary>
public partial class DockWindow
{
    // room round the dock's window, in DIPs; the window itself already has some above the capsule
    private const double SmokeAbove = 34;
    private const double SmokeAside = 70;

    private GpuLayerWindow? _smokeLayer;
    private DockSmokeScene? _smokeScene;
    private SmokeStyle? _smokeKind;
    private DispatcherTimer? _smokeTimer;
    private DateTime _smokeFailed = DateTime.MinValue;
    private bool _smokeShown;
    private readonly ConditionalWeakTable<ImageSource, float[]> _smokeTones = new();

    private void InitializeEdgeSmoke()
    {
        if (_glassPreview || NoFx.Contains("smoke")) return;
        _smokeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _smokeTimer.Tick += (_, _) => ApplyEdgeSmoke();
        _smokeTimer.Start();
        AuraSettings.Changed += OnEdgeSmokeChanged;
        Closed += (_, _) =>
        {
            _smokeTimer?.Stop();
            AuraSettings.Changed -= OnEdgeSmokeChanged;
            DropEdgeSmoke();
        };
    }

    private void OnEdgeSmokeChanged() => Dispatcher.BeginInvoke(ApplyEdgeSmoke);

    private void ApplyEdgeSmoke()
    {
        // on the taskbar the dock lies under the visualizer, and a Cyber dock is no capsule
        var kind = GlassSettings.Cyber || TaskbarOn || DockSettings.Edge != DockEdge.Bottom || Performance.AmbientFps <= 0 ? null : AuraSettings.EdgeSmoke;
        if (_smokeLayer is { Halted: true })
        {
            Log("edge smoke: the layer halted");
            _smokeFailed = DateTime.UtcNow;
            DropEdgeSmoke();
        }

        if (kind != _smokeKind) DropEdgeSmoke();
        if (kind is not { } style || DateTime.UtcNow - _smokeFailed < TimeSpan.FromSeconds(20)) return;

        bool show = IsVisible && _shown && !_fullscreenHidden && !_dozing && !_dozeHidden && !_particleHiding && !_particleHidden && _particleRun is null && _sleepRun is null;
        if (!show && _smokeLayer is null) return;
        if (_smokeLayer is null)
        {
            _smokeKind = style;
            _smokeScene = new DockSmokeScene(style);
            try
            {
                _smokeLayer = new GpuLayerWindow(_smokeScene, needAudio: false);
            }
            catch (Exception ex)
            {
                Log($"edge smoke: {ex.Message}");
            }

            if (_smokeLayer is null || _smokeLayer.Handle == IntPtr.Zero)
            {
                _smokeFailed = DateTime.UtcNow;
                DropEdgeSmoke();
                return;
            }

            Log($"edge smoke: {style}");
        }

        // the same pace resting as under the pointer: a drop is plain to see in smoke. It is a layer of its own, so
        // the rest of the dock is not drawn any faster for it
        _smokeLayer.Fps = EffectiveBulge > .05 || Performance.Level == PerformanceLevel.Full ? Effects.ActiveIcon.ActiveIconEffect.SmokeFps : Math.Min(30, Performance.AmbientFps);
        FollowEdgeSmoke();
        if (show != _smokeShown)
        {
            _smokeShown = show;
            _smokeLayer.SetRunning(show);
            if (show) _smokeLayer.PlaceBelowDock(_hwnd);
            return;
        }

        // the light and the visualizer are put under the dock too: the smoke stays over the visualizer
        var top = _visualizerWindow is { Showing: true } visualizer ? visualizer.TopHandle : IntPtr.Zero;
        if (show && (!WindowStyling.IsAbove(_hwnd, _smokeLayer.Handle) || !WindowStyling.IsTopmost(_smokeLayer.Handle)
            || (top != IntPtr.Zero && WindowStyling.IsAbove(top, _smokeLayer.Handle)))) _smokeLayer.PlaceBelowDock(_hwnd);
    }

    private void DropEdgeSmoke()
    {
        _smokeLayer?.Dispose();
        _smokeLayer = null;
        _smokeScene = null;
        _smokeKind = null;
        _smokeShown = false;
    }

    /// <summary>Hands the smoke the capsule as it stands this frame, and the colours of the icons along it.</summary>
    private void FollowEdgeSmoke()
    {
        if (_smokeLayer is not { } layer || _smokeScene is not { } scene || !IsVisible || PresentationSource.FromVisual(Root) is null) return;
        double dpi = DockScale;
        var monitor = _monitorInfo.Monitor;
        var from = PointToScreen(new Point(0, 0));
        int left = Math.Max(monitor.Left, (int)Math.Round(from.X - (SmokeAside * dpi)));
        int top = Math.Max(monitor.Top, (int)Math.Round(from.Y - (SmokeAbove * dpi)));
        int right = Math.Min(monitor.Right, (int)Math.Round(from.X + ((ActualWidth + SmokeAside) * dpi)));
        int bottom = Math.Min(monitor.Bottom, (int)Math.Round(from.Y + (ActualHeight * dpi)));
        if (right - left < 8 || bottom - top < 8) return;

        var toWindow = Root.TransformToAncestor(this);
        Point At(double x, double y)
        {
            var at = toWindow.Transform(new Point(x, y));
            return new Point(at.X + ((from.X - left) / dpi), at.Y + ((from.Y - top) / dpi));
        }

        var corner = At(_capsuleLeft, RestTop);
        var far = At(_capsuleLeft + _capsuleWidth, RestTop + RestBarHeight);
        double scale = (far.X - corner.X) / Math.Max(1, _capsuleWidth);
        var shape = BulgeShape;
        scene.Dock = new DockOutline(
            (float)corner.X, (float)corner.Y, (float)(far.X - corner.X), (float)(far.Y - corner.Y), (float)(CornerRadius * scale),
            (float)(EffectiveBulge * scale), (float)At(_currentHoverX, RestTop).X, (float)(shape.Sigma * scale), (float)(shape.Plateau * scale));
        // where the pointer is on the dock the smoke is torn away as in a storm
        scene.Storm = (float)Math.Clamp(_currentBulge / MaxBulge, 0, 1);
        scene.Colours = EdgeSmokeColours();
        layer.Place(new Int32Rect(left, top, right - left, bottom - top), dpi, _hwnd);
    }

    // each place along the dock takes the colour of the icon nearest to it, and white where there is none
    private float[] EdgeSmokeColours()
    {
        const double reach = 30;
        var tones = new float[DockSmokeScene.Tones * 4];
        for (var i = 0; i < DockSmokeScene.Tones; i++)
        {
            double at = _capsuleLeft + ((i + .5) / DockSmokeScene.Tones * _capsuleWidth), sum = .12, r = sum, g = sum, b = sum;
            foreach (var slot in _slots)
            {
                if (slot.Item.Icon is not { } icon) continue;
                double away = (Canvas.GetLeft(slot.Button) + (IconBox / 2) - at) / reach, weight = Math.Exp(-away * away);
                if (double.IsNaN(weight) || weight < .01) continue;
                var tone = _smokeTones.GetValue(icon, source =>
                {
                    var colour = IconService.GetIconColors(source, 1)[0];
                    return [colour.R / 255f, colour.G / 255f, colour.B / 255f];
                });
                sum += weight;
                r += tone[0] * weight;
                g += tone[1] * weight;
                b += tone[2] * weight;
            }

            tones[i * 4] = (float)(r / sum);
            tones[(i * 4) + 1] = (float)(g / sum);
            tones[(i * 4) + 2] = (float)(b / sum);
            tones[(i * 4) + 3] = 1;
        }

        return tones;
    }
}
