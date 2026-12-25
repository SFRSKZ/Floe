using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.Visualizer;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Effects.Cover;

/// <summary>How the glass dock's song card shows the album cover.</summary>
public enum CoverStyle
{
    /// <summary>The cover spread under the text, darkened and melting away.</summary>
    Classic,

    /// <summary>The cover inside a thick block of glass that throws its colours on the card as light.</summary>
    Crystal,

    /// <summary>The cover as the label of a glass record whose grooves split the light.</summary>
    Record,
}

/// <summary>
/// The backdrop of the song card in the crystal and record looks: a wide layer for the light and a small one for the cover
/// itself. It listens to the music while it is on screen, and draws nothing while it is not.
/// </summary>
internal sealed class CoverCard : Grid
{
    // what the cover itself takes at the card's left end
    private const double CoverRoom = 60;

    /// <summary>The block's and the label's middle from the card's left end, as Cover.hlsl draws them.</summary>
    internal const double CoverMiddle = 29;

    // on this beat of the clock the block faces straight ahead
    private const double FacingPhase = 4 * Math.PI / .42;
    private const double ChangeSeconds = 1.5, OpenSeconds = 1.4;
    private const double Turn = Math.PI * 2;

    private readonly Rectangle _wide = Layer(), _small = Layer();
    private readonly PacedClock _clock;
    private readonly SpectrumFrame _sound = new(6);
    private readonly double[] _bands = new double[6];
    private readonly DispatcherTimer _missing = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private AudioSpectrum? _spectrum;
    private CoverEffect? _wideFx, _smallFx;
    private CoverStyle _style;
    private CoverArt _from = CoverArt.None, _to = CoverArt.None;
    private CoverArt? _next;
    private int _asked;
    private bool _dockVisible = true, _open, _playing;
    private double _last = double.NaN, _phase = 20, _level, _kick, _angle, _change = 1, _opening;

    public CoverCard()
    {
        IsHitTestVisible = false;
        _small.HorizontalAlignment = HorizontalAlignment.Left;
        _small.Width = CoverRoom;
        Children.Add(_wide);
        Children.Add(_small);
        _clock = new PacedClock(Tick, 1, everyFrameWhileDockAnimates: true) { IdleFps = 60 };
        _missing.Tick += (_, _) =>
        {
            _missing.Stop();
            Take(CoverArt.None);
        };
        IsVisibleChanged += (_, _) => Sync();
        SizeChanged += (_, _) => Push();
    }

    /// <summary>Where the buttons start, from the card's left end: the light is dimmed under them.</summary>
    public double ButtonsAt { get; set; } = 200;

    /// <summary>A song intro has just laid the cover down in its place: it is there at once, and only its light still opens.</summary>
    public bool Laid { get; set; }

    public CoverStyle Look
    {
        get => _style;
        set
        {
            if (_style == value) return;
            _style = value;
            bool crystal = value == CoverStyle.Crystal;
            _wideFx = value == CoverStyle.Classic ? null : new CoverEffect(crystal ? CoverPart.Light : CoverPart.Grooves);
            _smallFx = value == CoverStyle.Classic ? null : new CoverEffect(crystal ? CoverPart.Block : CoverPart.Label);
            _wide.Effect = _wideFx;
            _small.Effect = _smallFx;
            Visibility = value == CoverStyle.Classic ? Visibility.Collapsed : Visibility.Visible;
            PushArt();
            Sync();
        }
    }

    /// <summary>Whether the section is open wide enough to be seen; the look plays its entrance each time it opens.</summary>
    public bool Open
    {
        set
        {
            if (_open == value) return;
            _open = value;
            if (value)
            {
                _opening = Performance.AmbientMotion ? 0 : 1;
                if (Laid) (_phase, _angle, _level) = (FacingPhase, 0, 0);
                Settle();
            }

            Sync();
        }
    }

    public bool Playing { set => _playing = value; }

    /// <summary>Whether the dock itself is on screen.</summary>
    public bool DockVisible
    {
        set
        {
            _dockVisible = value;
            Sync();
        }
    }

    /// <summary>The song's cover; null when it has none.</summary>
    public async void Show(ImageSource? artwork)
    {
        int asked = ++_asked;
        if (artwork is not BitmapSource { IsFrozen: true } picture)
        {
            // players hand the title over first and the cover a moment later: only a cover that stays away is missing
            _missing.Stop();
            _missing.Start();
            return;
        }

        try
        {
            var art = await Task.Run(() => CoverArt.From(picture));
            if (asked != _asked) return;
            _missing.Stop();
            Take(art);
        }
        catch (Exception ex)
        {
            Floe.Core.Services.FloeLog.Write($"cover card: {ex.Message}");
            if (asked == _asked) Take(CoverArt.None);
        }
    }

    /// <summary>One still for a preview: everything the shaders read, set by hand.</summary>
    internal void Hold(double phase, double change, double opening, double angle, double kick, double[] bands)
    {
        _clock.Stop();
        (_phase, _change, _opening, _angle, _kick) = (phase, change, opening, angle, kick);
        bands.CopyTo(_bands, 0);
        Push();
    }

    /// <summary>The covers of a preview, without waiting for the change between them.</summary>
    internal void Hold(BitmapSource from, BitmapSource to)
    {
        (_from, _to) = (CoverArt.From(from), CoverArt.From(to));
        PushArt();
    }

    private void Take(CoverArt art)
    {
        // one change at a time: a song skipped while the last one is still turning in waits, and only the newest waits
        if (_change < 1 && Running)
        {
            _next = art;
            return;
        }

        if (ReferenceEquals(art, _to)) return;
        _from = _to;
        _to = art;
        // nobody saw the old one, or nothing may move: the new one is simply there
        bool first = ReferenceEquals(_from, CoverArt.None) && _opening < 1;
        _change = Running && _opening > 0 && !first && Performance.AmbientMotion ? 0 : 1;
        if (_change >= 1) _from = _to;
        PushArt();
    }

    private void Settle()
    {
        if (_next is { } next)
        {
            _to = next;
            _next = null;
        }

        _from = _to;
        _change = 1;
        PushArt();
    }

    private bool Running => _clock.Running;

    private void Sync()
    {
        bool run = _open && _dockVisible && IsVisible && _style != CoverStyle.Classic;
        if (run == _clock.Running) return;
        if (run)
        {
            _last = double.NaN;
            _clock.Start();
            // a level that holds idle motion still never ticks: show the finished look
            if (!Performance.AmbientMotion) _opening = 1;
            Push();
            return;
        }

        _clock.Stop();
        _spectrum?.Dispose();
        _spectrum = null;
        _level = _kick = 0;
        Settle();
    }

    private void Tick(double now)
    {
        double dt = double.IsNaN(_last) ? 0 : Math.Clamp(now - _last, 0, .05);
        _last = now;
        FpsLog.Tick("CoverCard");
        Listen(dt);
        _level += ((_playing ? 1 : 0) - _level) * Math.Min(1, dt * 2.5);
        // wrapped far out: the shaders' noise loses precision on a clock that has run for days
        _phase = (_phase + (dt * (.12 + (.88 * _level)))) % 20000;
        _opening = Math.Min(1, _opening + (dt / OpenSeconds));

        double race = _change < 1 ? Math.Pow(Math.Sin(Math.PI * _change), 2) : 0;
        _angle += dt * ((_level * .7) + (16 * race));
        // a paused record comes to rest with its label upright
        if (_level < .5 && _change >= 1)
        {
            double upright = Math.Ceiling((_angle / Turn) - .02) * Turn;
            _angle += (upright - _angle) * Math.Min(1, dt * 2.2);
        }

        if (_angle > Turn * 4) _angle -= Turn * 4;
        if (_change < 1)
        {
            _change = Math.Min(1, _change + (dt / ChangeSeconds));
            if (_change >= 1)
            {
                _from = _to;
                PushArt();
                if (_next is { } next)
                {
                    _next = null;
                    Take(next);
                }
            }
        }

        Push();
    }

    private void Listen(double dt)
    {
        if (_playing) _spectrum ??= new AudioSpectrum { Dreams = false };
        if (_spectrum is null) return;
        _spectrum.Read(_sound, dt);
        for (int i = 0; i < _bands.Length; i++)
        {
            double heard = .10 + (.72 * Math.Clamp(_sound.Bands[i], 0, 1));
            // quick to light up, slow to go out
            _bands[i] += (heard - _bands[i]) * Math.Min(1, dt * (heard > _bands[i] ? 16 : 5));
        }

        _kick = Math.Max(_kick * Math.Exp(-5.5 * dt), _sound.Kick);
    }

    private void PushArt()
    {
        foreach (var fx in new[] { _wideFx, _smallFx })
        {
            if (fx is null) continue;
            fx.SoftA = _from.Soft;
            fx.SoftB = _to.Soft;
            fx.SharpA = _from.Sharp;
            fx.SharpB = _to.Sharp;
            fx.MeanA = _from.Mean;
            fx.MeanB = _to.Mean;
        }
    }

    private void Push()
    {
        if (_wideFx is null || _smallFx is null || ActualWidth < 1) return;
        var state = new Point4D(_phase, _change, _opening, _angle % Turn);
        _wideFx.Frame = new Point4D(ActualWidth, ActualHeight, ButtonsAt, _kick);
        _smallFx.Frame = new Point4D(CoverRoom, ActualHeight, ButtonsAt, _kick);
        _wideFx.State = state;
        _smallFx.State = Laid ? new Point4D(state.X, state.Y, 1, state.W) : state;
        _wideFx.Beat = new Point4D(_bands[0], _bands[1], _bands[3], _bands[4]);
    }

    // the shader paints every pixel itself; a trace of a fill is what makes WPF run it
    private static Rectangle Layer() => new() { Fill = new SolidColorBrush(Color.FromArgb(2, 0, 0, 0)), IsHitTestVisible = false };
}
