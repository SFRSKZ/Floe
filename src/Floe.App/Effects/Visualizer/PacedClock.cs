using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Effects.Visualizer;

/// <summary>
/// Frame clock for ambient animations that share the render thread with the visualizer.
/// Every repaint re-presents a whole layered window, so while the visualizer plays the clock
/// ticks on the visualizer's own frames instead of filling the frames in between; otherwise at
/// <see cref="Performance.AmbientFps"/>.
/// <para>
/// It only holds <see cref="CompositionTarget.Rendering"/> while the dock animates, because the
/// dock repaints every frame then anyway. Idle it moves on the shared <see cref="DecorBeat"/>
/// instead, or nothing at all when <see cref="Performance.AmbientFps"/> is 0, so the render thread
/// sleeps while the dock sits still and the content holds its last frame.
/// </para>
/// </summary>
public sealed class PacedClock
{
    // Two ticks this close together belong to the same animation frame: a
    // duplicate would only repaint the same content twice.
    private const double SameFrameSeconds = 0.002;

    // While a visualizer repaints it drives the clock; a tick in between would
    // only repaint the same content.
    private const double VisualizerQuietSeconds = 0.25;

    private readonly Action<double> _tick;
    private readonly int _divider;
    private readonly bool _everyFrameWhileDockAnimates;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _frameHooked;
    private bool _running;
    private double _lastTick = double.NegativeInfinity;
    private double _lastVisualizerRepaint = double.NegativeInfinity;
    private double _lastRendering = double.NegativeInfinity;
    private int _repaints;

    /// <param name="tick">Called with seconds since the clock was made.</param>
    /// <param name="divider">Tick on every n-th visualizer repaint.</param>
    /// <param name="everyFrameWhileDockAnimates">For content inside the dock window, which repaints every frame anyway then.</param>
    public PacedClock(Action<double> tick, int divider, bool everyFrameWhileDockAnimates)
    {
        _tick = tick;
        _divider = Math.Max(1, divider);
        _everyFrameWhileDockAnimates = everyFrameWhileDockAnimates;
    }

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    public bool Running => _running;

    public void Start()
    {
        if (_running)
        {
            return;
        }

        _running = true;
        VisualizerPacing.Repainted += OnVisualizerRepainted;
        VisualizerPacing.DockAnimatingChanged += Sync;
        Performance.Changed += Sync;
        Sync();
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        VisualizerPacing.Repainted -= OnVisualizerRepainted;
        VisualizerPacing.DockAnimatingChanged -= Sync;
        Performance.Changed -= Sync;
        UseFrames(false);
        UseDockBeat(false);
        UseTimer(false);
    }

    private double _idleFps;

    /// <summary>
    /// A faster idle pace than <see cref="Performance.AmbientFps"/> for content that visibly drags at it (smoke); 0
    /// keeps the ambient one. Only the full level grants it.
    /// </summary>
    public double IdleFps
    {
        get => _idleFps;
        set
        {
            if (_idleFps == value) return;
            _idleFps = value;
            if (_running) Sync();
        }
    }

    private double IdleRate => _idleFps > 0 && Performance.Level == PerformanceLevel.Full ? _idleFps : Performance.AmbientFps;

    /// <summary>
    /// Picks the tick source: the dock's own frames while it animates, a background timer while it
    /// rests, and nothing when the level holds idle decoration still.
    /// </summary>
    private void Sync()
    {
        bool animate = VisualizerPacing.DockAnimating && Performance.AmbientMotion;
        UseFrames(animate && !VisualizerPacing.DockOnBeat);
        UseDockBeat(animate && VisualizerPacing.DockOnBeat);
        // an idle rate of 0 means no idle ticks at all: the content keeps its last frame.
        UseTimer(!animate && IdleRate > 0);
    }

    private void UseFrames(bool on)
    {
        if (on == _frameHooked)
        {
            return;
        }

        if (on)
        {
            CompositionTarget.Rendering += OnRendering;
        }
        else
        {
            CompositionTarget.Rendering -= OnRendering;
        }

        _frameHooked = on;
    }

    private void UseDockBeat(bool on)
    {
        if (on == _onDockBeat) return;
        _onDockBeat = on;
        if (on) DecorBeat.FastBeat += OnDockBeat;
        else DecorBeat.FastBeat -= OnDockBeat;
    }

    private bool _onDockBeat;

    private void OnDockBeat()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_everyFrameWhileDockAnimates) Tick(now);
        else AmbientTick(now);
    }

    // the beat everything else in the dock's window moves on, so that window is drawn once for all of it
    private void UseTimer(bool on)
    {
        bool fast = on && IdleRate > 30, slow = on && !fast;
        if (fast != _onFastBeat)
        {
            _onFastBeat = fast;
            if (fast) DecorBeat.FastBeat += OnBeat;
            else DecorBeat.FastBeat -= OnBeat;
        }

        if (slow != _onBeat)
        {
            _onBeat = slow;
            if (slow) DecorBeat.Beat += OnBeat;
            else DecorBeat.Beat -= OnBeat;
        }
    }

    private bool _onBeat, _onFastBeat;

    private void OnBeat() => AmbientTick(_clock.Elapsed.TotalSeconds);

    private void OnRendering(object? sender, EventArgs e)
    {
        // Rendering can be raised more than once for one frame; the timestamp
        // identifies the frame.
        double frame = e is RenderingEventArgs args
            ? args.RenderingTime.TotalSeconds
            : _clock.Elapsed.TotalSeconds;
        if (frame <= _lastRendering)
        {
            return;
        }

        _lastRendering = frame;

        var now = _clock.Elapsed.TotalSeconds;
        if (_everyFrameWhileDockAnimates && VisualizerPacing.DockAnimating)
        {
            // under the dock's frame cap a tick on a frame the dock skips would redraw its window for nothing; with
            // no dock frame for a while (the dock dissolves) the clock goes by itself
            if (Performance.DockFrameCap > 0 && frame != VisualizerPacing.DockFrame && frame - VisualizerPacing.DockFrame < .05) return;
            Tick(now);
        }
        else
        {
            AmbientTick(now);
        }
    }

    /// <summary>Idle pace: <see cref="Performance.AmbientFps"/>, skipped while a visualizer repaints.</summary>
    private void AmbientTick(double now)
    {
        double fps = IdleRate;
        // a fast pace is kept by its timer; a beat close behind a late one still counts, or every late one costs two
        // the dock's beats come faster than most clocks need: they take every n-th
        double gap = _onDockBeat ? (1 / fps) - (.5 / DecorBeat.FastFps) : _onFastBeat || _onBeat ? .5 / fps : 1 / fps;
        if (!_running || fps <= 0 || now - _lastVisualizerRepaint <= VisualizerQuietSeconds || now - _lastTick < gap)
        {
            return;
        }

        Tick(now);
    }

    private void OnVisualizerRepainted()
    {
        _lastVisualizerRepaint = _clock.Elapsed.TotalSeconds;
        if (++_repaints % _divider == 0 && !(_everyFrameWhileDockAnimates && VisualizerPacing.DockAnimating))
        {
            Tick(_lastVisualizerRepaint);
        }
    }

    private void Tick(double now)
    {
        // Idle decoration holds its last frame when the level cannot afford motion, whatever woke us.
        if (!Performance.AmbientMotion)
        {
            return;
        }

        // Repainted is raised from inside a visualizer's Rendering handler, so a
        // frame can reach Tick from both sources; keep only the first.
        if (now - _lastTick < SameFrameSeconds)
        {
            return;
        }

        _lastTick = now;
        _tick(now);
    }
}
