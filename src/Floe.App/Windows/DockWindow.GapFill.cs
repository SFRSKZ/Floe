using System;
using System.Windows;
using System.Windows.Threading;
using Floe.App.Effects.Derezz;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>
/// While the dock sleeps nothing stands in the visualizer's gaps (the start button, the icons, the song, the clock),
/// so the gaps close: each narrows to its middle as the dock goes, and the light runs on through. On waking they open
/// again, faster, before the icons are back.
/// </summary>
public partial class DockWindow
{
    private const double GapOpenSeconds = .45;

    // 0: the gaps stand open, 1: closed
    private double _gapFill;
    private double _gapFillTarget;
    private double _gapFillRate;
    private long _gapFillTick;
    private DispatcherTimer? _gapFillTimer;
    // the floating dock's gap as the strip was last placed, before narrowing
    private Rect _fullGap = Rect.Empty;

    /// <summary>How long the dock takes to go, so the gaps close with it.</summary>
    private double DozeGoneSeconds
    {
        get
        {
            var speed = Math.Max(.1, AuraSettings.DerezzSpeed);
            if (DozeAsFade) return .45 / speed;
            if (ParticlesOn) return (AuraSettings.SleepSmoke is null ? ParticleDissolve.SweepDuration * 1.15 : SmokeDissolve.GoneSeconds) / speed;
            return GlassSettings.Cyber ? 2.3 / speed : 1.2 / speed;
        }
    }

    private void CloseGaps() => MoveGapFill(1, DozeGoneSeconds);

    private void OpenGaps() => MoveGapFill(0, GapOpenSeconds);

    private void MoveGapFill(double target, double seconds)
    {
        if (target == _gapFillTarget && (_gapFillTimer is null || !_gapFillTimer.IsEnabled) && _gapFill == target) return;
        _gapFillTarget = target;
        _gapFillRate = 1 / Math.Max(.05, seconds);
        _gapFillTick = Environment.TickCount64;
        if (_gapFillTimer is null)
        {
            _gapFillTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            _gapFillTimer.Tick += (_, _) => StepGapFill();
            Closed += (_, _) => _gapFillTimer.Stop();
        }

        _gapFillTimer.Start();
        Log($"gaps {(target > 0 ? "close" : "open")} over {seconds:F2}s");
    }

    private void StepGapFill()
    {
        var now = Environment.TickCount64;
        var step = (now - _gapFillTick) / 1000.0 * _gapFillRate;
        _gapFillTick = now;
        _gapFill = _gapFillTarget > _gapFill ? Math.Min(_gapFillTarget, _gapFill + step) : Math.Max(_gapFillTarget, _gapFill - step);
        if (_gapFill == _gapFillTarget) _gapFillTimer?.Stop();
        PlaceGapsNow();
    }

    /// <summary>The strip's gaps as they stand this frame, handed straight to the visualizer.</summary>
    private void PlaceGapsNow()
    {
        if (_visualizerWindow is not { Showing: true }) return;
        if (TaskbarOn)
        {
            PlaceTaskbarVisualizer();
            return;
        }

        FollowDockGpu();
        FollowLight();
        if (!_fullGap.IsEmpty) _visualizerWindow.SetGapRect(NarrowGap(_fullGap));
    }

    /// <summary>The gap's share left open: quintic smootherstep, so it starts and ends gently.</summary>
    private double GapOpen
    {
        get
        {
            var t = Math.Clamp(_gapFill, 0, 1);
            return 1 - (t * t * t * ((t * ((t * 6) - 15)) + 10));
        }
    }

    /// <summary>One gap (left..right) narrowed to its middle by how far the gaps have closed.</summary>
    private (double Left, double Right) NarrowSpan(double left, double right)
    {
        var open = GapOpen;
        if (open >= 1) return (left, right);
        var middle = (left + right) / 2;
        var half = (right - left) / 2 * open;
        return (middle - half, middle + half);
    }

    /// <summary>A gap rect narrowed along the dock's run (across a side dock: down it).</summary>
    private Rect NarrowGap(Rect gap)
    {
        if (gap.IsEmpty || GapOpen >= 1) return gap;
        if (DockSettings.Vertical)
        {
            var (top, bottom) = NarrowSpan(gap.Top, gap.Bottom);
            return new Rect(gap.Left, top, gap.Width, Math.Max(.5, bottom - top));
        }

        var (left, right) = NarrowSpan(gap.Left, gap.Right);
        return new Rect(left, gap.Top, Math.Max(.5, right - left), gap.Height);
    }

    /// <summary>Clear spans (0..1 pairs) narrowed the same way; closed spans are dropped.</summary>
    private float[] NarrowSpans(float[] spans)
    {
        if (GapOpen >= 1) return spans;
        var narrowed = new System.Collections.Generic.List<float>(spans.Length);
        for (var i = 0; i + 1 < spans.Length; i += 2)
        {
            var (left, right) = NarrowSpan(spans[i], spans[i + 1]);
            if (right - left < .0005) continue;
            narrowed.Add((float)left);
            narrowed.Add((float)right);
        }

        return narrowed.ToArray();
    }
}
