using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using Floe.App.Effects.Cover;
using Floe.App.Effects.SongIntro;
using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Services;

namespace Floe.App.Windows;

/// <summary>
/// Where the dock is while the song card arrives: the slot's middle on screen (DIP), how large the dock is drawn,
/// its ends measured from that middle and its height (the dock's own units), how wide the slot is open and will be.
/// </summary>
internal readonly record struct SongIntroPlace(Point Slot, double Scale, double Left, double Right, double Height, double Open, double Full, bool AtTop);

/// <summary>Click-through overlay on the dock that plays the light beam, edge current and rolling record song intros.</summary>
internal sealed class SongIntroWindow : Window
{
    private readonly SongIntroVisual _visual;
    private readonly bool _excludeFromCapture;
    private IntPtr _hwnd;

    public SongIntroWindow(SongIntroPart part, bool excludeFromCapture)
    {
        Part = part;
        _visual = new SongIntroVisual(part);
        _excludeFromCapture = excludeFromCapture;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Title = "Floe Song Intro";
        Width = _visual.Width;
        Height = _visual.Height;
        Content = _visual;
    }

    public SongIntroPart Part { get; }

    /// <summary>When the dock starts to open, in seconds.</summary>
    public double ImpactTime => _visual.ImpactTime;

    /// <summary>How much of the real section shows: 0 until the intro has laid the cover down.</summary>
    public double ContentVeil => IsVisible ? _visual.ContentVeil : 1;

    protected override void OnClosed(EventArgs e)
    {
        CaptureReveal.Forget(_hwnd);
        base.OnClosed(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowStyling.MakeClickThrough(_hwnd);
        if (_excludeFromCapture) CaptureReveal.Exclude(_hwnd);
    }

    public void Start(SongIntroPlace place, ImageSource? art, CoverStyle cover)
    {
        _visual.Start(art, cover);
        Follow(place);
        if (!IsVisible) Show();
        WindowStyling.BringToTop(_hwnd);
    }

    public void ShowCover(ImageSource? art) => _visual.Show(art);

    /// <summary>Advances the intro and keeps it on the slot while the dock opens or moves. False once finished.</summary>
    public bool Advance(double dt, SongIntroPlace place)
    {
        Follow(place);
        if (_visual.Advance(dt)) return true;
        Hide();
        return false;
    }

    private void Follow(SongIntroPlace place)
    {
        _visual.Place(place);
        Left = place.Slot.X - _visual.SlotX;
        Top = place.Slot.Y - _visual.SlotY;
    }
}

/// <summary>The intro itself: a rectangle its shader paints, and over it one with the cover, which ends where the card shows its own.</summary>
internal sealed class SongIntroVisual : System.Windows.Controls.Canvas
{
    // the slot's middle sits half a dock above the layer's lower end, with a little room for glow
    private const double Below = 34 + 14;
    // WPF hands a shader its pictures at the size of the element: a flat layer would leave the cover a few dozen rows
    private const double CoverWidth = 380, CoverHeight = 380;

    private readonly SongIntroPart _part;
    private readonly SongIntroEffect _fx, _coverFx = new(SongIntroPart.Cover);
    private readonly Rectangle _cover;
    private readonly double _slotX, _above, _lands;
    private CoverStyle _look;

    // spread over the whole card, the cover has to close over the record before it melts into it
    private double LandAt => _part == SongIntroPart.Record && _look == CoverStyle.Classic ? 2.1 : _lands;
    private bool _atTop;
    private double _time;

    internal SongIntroVisual(SongIntroPart part)
    {
        _part = part;
        double right;
        // room left, right and above the slot; when the dock opens, when the cover goes to its place on the card
        (_slotX, right, _above, ImpactTime, _lands) = part switch
        {
            SongIntroPart.Beam => (200, 200, 34 + 284, .72, 1.9),
            SongIntroPart.Edge => (660, 640, 34 + 170, .92, 1.85),
            _ => (1110, 330, 34 + 76, 1.12, 1.72),
        };
        Width = _slotX + right;
        Height = _above + Below;
        Children.Add(Layer(Width, Height, _fx = new SongIntroEffect(part)));
        Children.Add(_cover = Layer(CoverWidth, CoverHeight, _coverFx));
        SetLeft(_cover, _slotX - (CoverWidth / 2));
    }

    // the shader paints every pixel itself; a trace of a fill is what makes WPF run it
    private static Rectangle Layer(double width, double height, SongIntroEffect fx) => new()
    {
        Width = width,
        Height = height,
        Fill = new SolidColorBrush(Color.FromArgb(2, 0, 0, 0)),
        IsHitTestVisible = false,
        Effect = fx,
    };

    public double ImpactTime { get; }

    public double SlotX => _slotX;

    /// <summary>The slot's middle from the layer's top; a dock along the top has the room under it.</summary>
    public double SlotY => _atTop ? Below : _above;

    public double ContentVeil
    {
        get
        {
            double t = Math.Clamp((_time - LandAt - (_look == CoverStyle.Classic ? 0 : .2)) / .35, 0, 1);
            return t * t * (3 - (2 * t));
        }
    }

    public void Start(ImageSource? art, CoverStyle look)
    {
        _time = 0;
        _look = look;
        Show(art);
    }

    /// <summary>The song's cover; players hand it over a moment after the title, so it may come while the intro already plays.</summary>
    public void Show(ImageSource? art)
    {
        CoverArt cover;
        try
        {
            cover = art is BitmapSource picture ? CoverArt.From(picture, 320) : CoverArt.None;
        }
        catch (Exception ex)
        {
            FloeLog.Write($"song intro cover: {ex.Message}");
            cover = CoverArt.None;
        }

        foreach (var fx in new[] { _fx, _coverFx })
        {
            fx.SoftArt = cover.Soft;
            fx.SharpArt = cover.Sharp;
            fx.Mean = cover.Mean;
        }
    }

    public void Place(SongIntroPlace place)
    {
        _atTop = place.AtTop;
        SetTop(_cover, SlotY - (CoverHeight / 2));
        _fx.Frame = new Point4D(Width, Height, SlotX, SlotY);
        _coverFx.Frame = new Point4D(CoverWidth, CoverHeight, CoverWidth / 2, CoverHeight / 2);
        _fx.Dock = _coverFx.Dock = new Point4D(place.Left, place.Right, place.Height, place.Full);
        _fx.Cast = _coverFx.Cast = new Point4D((int)_part, (int)_look, CoverCard.CoverMiddle - (place.Full / 2), LandAt);
        _fx.State = _coverFx.State = new Point4D(_time, place.Open, place.Scale, _atTop ? -1 : 1);
    }

    public bool Advance(double dt)
    {
        _time += dt;
        var state = _fx.State;
        _fx.State = _coverFx.State = new Point4D(_time, state.Y, state.Z, state.W);
        return _time < LandAt + .95;
    }
}
