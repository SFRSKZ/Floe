using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Effects.Visualizer;

/// <summary>
/// The one beat all idle decoration in the dock's window moves on, at <see cref="Performance.AmbientFps"/>, or at
/// <see cref="FastFps"/> with the slower things on every second beat while something needs that. Whatever changes in
/// that window redraws all of it, so a cover and an icon at 60 a second and the glass at 30, each on its own clock,
/// drew it 150 times: here they change together and it is drawn once. UI thread, but for <see cref="Post"/>.
/// </summary>
internal static class DecorBeat
{
    private sealed record Moving(DoubleAnimation Path, object Rest, long Since);

    private static readonly Dictionary<(DependencyObject Target, DependencyProperty Property), Moving> Loops = new();
    private static readonly object Gate = new();
    private static readonly Dispatcher? Ui = Application.Current?.Dispatcher;
    private static List<Action> _posted = new(), _playing = new();
    private static volatile bool _beating;
    private static Action? _beat, _fast;
    private static bool _odd;
    private static PreciseTimer? _precise;
    private static DispatcherTimer? _timer;
    private static double _rate;
    private static bool _paused, _following;

    /// <summary>Raised on every beat; the timer runs only while someone listens or a loop plays.</summary>
    public static event Action? Beat
    {
        add { _beat += value; Sync(); }
        remove { _beat -= value; Sync(); }
    }

    /// <summary>The pace of what visibly drags at the ambient one.</summary>
    public const double FastFps = 60;

    /// <summary>Raised <see cref="FastFps"/> times a second; while anyone listens every second one is a <see cref="Beat"/>.</summary>
    public static event Action? FastBeat
    {
        add { _fast += value; Sync(); }
        remove { _fast -= value; Sync(); }
    }

    /// <summary>
    /// The dock is out of sight: its loops hold. Listeners stop by themselves, since one of them may have a window of
    /// its own still fading out.
    /// </summary>
    public static bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value) return;
            _paused = value;
            Sync();
        }
    }

    /// <summary>Plays an endless animation on the beat; where decoration holds still it stays at its start.</summary>
    public static void Loop(DependencyObject target, DependencyProperty property, DoubleAnimation path)
    {
        var key = (target, property);
        var rest = Loops.TryGetValue(key, out var old) ? old.Rest : target.GetValue(property);
        var loop = new Moving(path, rest, Stopwatch.GetTimestamp());
        Loops[key] = loop;
        target.SetValue(property, At(loop, loop.Since));
        Sync();
    }

    /// <summary>Ends a loop and gives the property back the value it had before.</summary>
    public static void End(DependencyObject target, DependencyProperty property)
    {
        if (!Loops.Remove((target, property), out var loop)) return;
        target.SetValue(property, loop.Rest);
        Sync();
    }

    /// <summary>Runs <paramref name="change"/> on the UI thread with the next beat, or at once when none is coming. Any thread.</summary>
    public static void Post(Dispatcher dispatcher, Action change)
    {
        lock (Gate)
        {
            if (_beating)
            {
                _posted.Add(change);
                return;
            }
        }

        dispatcher.BeginInvoke(DispatcherPriority.Render, change);
    }

    internal static double At(DoubleAnimation path, double seconds)
    {
        double length = path.Duration.TimeSpan.TotalSeconds, from = path.From ?? 0, to = path.To ?? 0;
        double turn = seconds / length % (path.AutoReverse ? 2 : 1);
        return from + ((to - from) * (turn > 1 ? 2 - turn : turn));
    }

    private static double At(Moving loop, long now) => At(loop.Path, (now - loop.Since) / (double)Stopwatch.Frequency);

    private static void Sync()
    {
        if (!_following)
        {
            _following = true;
            Performance.Changed += Sync;
        }

        bool loops = Loops.Count > 0 && !_paused;
        double rate = _fast is not null ? FastFps : loops || _beat is not null ? Performance.AmbientFps : 0;
        if (rate == _rate) return;
        _rate = rate;
        _precise?.Dispose();
        _precise = null;
        _timer?.Stop();
        _timer = null;
        if (rate > 0)
        {
            var dispatcher = Ui ?? Dispatcher.CurrentDispatcher;
            // the fast one carries what follows the pointer, and a moving mouse would hold a background tick up
            _precise = PreciseTimer.Start(dispatcher, rate, Tick, _fast is not null ? DispatcherPriority.Render : DispatcherPriority.Background);
            if (_precise is null) _timer = new DispatcherTimer(TimeSpan.FromSeconds(1 / rate), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
        }

        lock (Gate) _beating = rate > 0;
        // what still waited for a beat that will not come
        if (rate <= 0) Play();
    }

    private static void Tick()
    {
        FpsLog.Tick("DecorBeat");
        _odd = _fast is not null && !_odd;
        _fast?.Invoke();
        if (!_odd && Performance.AmbientFps > 0)
        {
            long now = Stopwatch.GetTimestamp();
            if (!_paused)
            {
                foreach (var (key, loop) in Loops) key.Target.SetValue(key.Property, At(loop, now));
            }

            _beat?.Invoke();
        }

        Play();
    }

    private static void Play()
    {
        lock (Gate)
        {
            if (_posted.Count == 0) return;
            (_posted, _playing) = (_playing, _posted);
        }

        foreach (var change in _playing) change();
        _playing.Clear();
    }
}
