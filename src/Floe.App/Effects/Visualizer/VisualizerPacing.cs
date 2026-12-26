using Floe.App.Services;

namespace Floe.App.Effects.Visualizer;

/// <summary>
/// Repaint rate for the visualizers. Every repaint re-presents the full-width visualizer strip,
/// and all windows share one render thread, so the light slows down while the dock animates.
/// </summary>
public static class VisualizerPacing
{
    private static bool _dockAnimating;

    public static bool DockAnimating
    {
        get => _dockAnimating;
        set
        {
            if (_dockAnimating == value)
            {
                return;
            }

            _dockAnimating = value;
            DockAnimatingChanged?.Invoke();
        }
    }

    private static bool _dockOnBeat;

    /// <summary>The dock moves on <see cref="DecorBeat.FastBeat"/> instead of WPF's own frames, and what moves along with it does too.</summary>
    public static bool DockOnBeat
    {
        get => _dockOnBeat;
        set
        {
            if (_dockOnBeat == value) return;
            _dockOnBeat = value;
            if (_dockAnimating) DockAnimatingChanged?.Invoke();
        }
    }

    /// <summary>The rendering time of the last frame the dock drew, in seconds: what else moves in its window moves on the same frames.</summary>
    public static double DockFrame { get; set; } = double.NegativeInfinity;

    /// <summary>Never faster than <see cref="Performance.VisualizerFps"/> when that is set.</summary>
    public static double RepaintInterval
    {
        get
        {
            double interval = DockAnimating ? 1.0 / 15 : 1.0 / 30;
            double fps = Performance.VisualizerFps;
            return fps > 0 ? Math.Max(interval, 1 / fps) : interval;
        }
    }

    /// <summary>Raised when <see cref="DockAnimating"/> changes, so frame clocks can switch tick sources.</summary>
    public static event Action? DockAnimatingChanged;

    /// <summary>Raised on the frames a visualizer repaints, so other animated content can update in step.</summary>
    public static event Action? Repainted;

    public static void MarkRepaint() => Repainted?.Invoke();
}
