using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.Cyber;
using Floe.App.Services;
using Floe.App.ViewModels;
using Floe.Core.Services;

namespace Floe.App.Windows;

public partial class DockWindow
{
    // The cyber themes swap the glass capsule for flat plates with cut corners: one bar, or separate modules for the
    // start button, the icons, the sections and the clock. The plates share the glass's geometry, so the shadow and
    // the click-through follow them. Nothing bulges; the hovered icon stands on a plate of its own instead.

    private readonly Path _slotFill = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Fill = CyberFxLayer.Solid(FxInk) };
    private static double CyberChamfer => 14 * GlassSettings.CyberCut;
    private const double DecalRoom = 160;
    // the decal stands this far right of the capsule
    private const double CyberDecalGap = 12;
    private const double CardBleed = 10; // the Cyberpunk card's frame takes this much room around the logo
    private const int SecondBars = 6;
    private const double ClockLight = 11;

    private readonly Path _cyberAccent = new() { IsHitTestVisible = false };
    private readonly List<(Image Image, string Key, double Size)> _inkGlyphs = new();
    private string? _weatherCondition;
    private double _sectionsX;
    private double _clockX;
    private Color? _appliedDockColor;
    private CyberLook? _appliedCyberLook;
    private double _appliedCut = 1;

    // the markings beside the bar; the six slanted bars count the minute, one more every ten seconds
    private readonly Canvas _cyberDecal = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private static readonly Color DecalBacking = Color.FromRgb(0x0A, 0x0A, 0x10);
    private readonly Path[] _secondBars = new Path[SecondBars];
    private readonly Path _decalBox = new() { StrokeThickness = 1.5 };
    private readonly Path _decalBoxEdge = new() { StrokeThickness = 3.5 };
    private readonly Path _decalCross = new() { StrokeThickness = 1.5, Data = Geometry.Parse("M0,0 L16,16 M16,0 L0,16") };
    private readonly Path _decalCrossEdge = new() { StrokeThickness = 3.5 };
    private readonly RotateTransform _crossTurn = new() { CenterX = 8, CenterY = 8 };
    private double _crossAngle;
    private int _shownSecond = -1;
    private int _shownTens = -1;
    private readonly Path _decalText = new(), _decalTextEdge = new() { StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
    private readonly DispatcherTimer _secondsTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private void InitializeCyber()
    {
        ShapeLayer.Children.Add(_cyberAccent);
        InitializeCyberGrain();
        ShapeLayer.Children.Add(_cyberDecal);

        // the markings hang straight on the wallpaper; each carries a thin dark edge, so they read on any desktop
        var edge = CyberFxLayer.Solid(DecalBacking);
        _decalTextEdge.Stroke = edge;
        _cyberDecal.Children.Add(_decalTextEdge);
        _cyberDecal.Children.Add(_decalText);
        for (var i = 0; i < SecondBars; i++)
        {
            double x = i * 17;
            _secondBars[i] = new Path { Data = Geometry.Parse($"M{x + 14},0 h12 L{x + 12},30 h-12 Z"), Stroke = edge, StrokeThickness = 1 };
            Canvas.SetTop(_secondBars[i], 28);
            _cyberDecal.Children.Add(_secondBars[i]);
        }

        _decalBox.Data = Geometry.Parse("M0,0 H16 V16 H0 Z");
        _decalBoxEdge.Data = _decalBox.Data;
        _decalBoxEdge.Stroke = edge;
        _decalCrossEdge.Data = _decalCross.Data;
        _decalCrossEdge.Stroke = edge;
        _decalCross.RenderTransform = _decalCrossEdge.RenderTransform = _crossTurn;
        foreach (var mark in new[] { _decalBoxEdge, _decalCrossEdge, _decalBox, _decalCross })
        {
            Canvas.SetLeft(mark, 124);
            Canvas.SetTop(mark, 35);
            _cyberDecal.Children.Add(mark);
        }

        _secondsTimer.Tick += (_, _) => ShowSeconds();
        _secondsTimer.Start();
        CardIcons.CacheCleared += OnCardCacheCleared;
        Closed += (_, _) => CardIcons.CacheCleared -= OnCardCacheCleared;
    }

    private void OnCardCacheCleared() => Dispatcher.BeginInvoke(() =>
    {
        if (!GlassSettings.Cyber) return;
        CancelFxSettle(restoreArtwork: false);
        foreach (var slot in _slots) ApplyCyberIcon(slot);
        MarkCyberSlot(null);
    });

    private static readonly CubicEase CrossTurnEase = CreateCrossTurnEase();

    private static CubicEase CreateCrossTurnEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }

    private void ShowSeconds()
    {
        if (!GlassSettings.Cyber || !IsVisible || _fullscreenHidden || _trayHidden || _dozeHidden || FxAsleep) return;
        var second = DateTime.Now.Second;
        _clockDivider.Opacity = second % 2;
        var lit = (second + 1) / 10;
        var look = CyberLook.Current;
        var unlit = CyberLook.Readable(look.Body, DecalBacking);
        var off = CyberFxLayer.Solid(unlit);
        // lit bars take the strip's colour when it tells them from the unlit ones
        var on = CyberFxLayer.Solid(CyberLook.Contrast(look.Strip, unlit) >= 2 ? look.Strip : FxCyan);
        for (var i = 0; i < SecondBars; i++) _secondBars[i].Fill = i < lit ? on : off;

        // the cross ticks like a watch, and every ten seconds it spins round in the glitch's blue; a repaint within
        // the same second must not tick it again, and it aims at a set angle so an interrupted turn can't leave it crooked
        bool ten = _shownTens >= 0 && lit != _shownTens;
        if (second == _shownSecond) return;
        _shownSecond = second;
        _shownTens = lit;
        _decalCross.Stroke = ten ? on : off;
        if (!ten && second % 2 != 0) return;
        _crossAngle += ten ? 270 : 90;
        var turn = new DoubleAnimation { To = _crossAngle, Duration = TimeSpan.FromSeconds(ten ? .5 : .22), EasingFunction = CrossTurnEase };
        _crossTurn.BeginAnimation(RotateTransform.AngleProperty, turn);
    }

    private static void AddPlate(PathGeometry target, double left, double top, double right, double bottom, double chamfer)
    {
        var figure = new PathFigure { IsClosed = true, IsFilled = true, StartPoint = new Point(left + chamfer, top) };
        figure.Segments.Add(new PolyLineSegment(new[]
        {
            new Point(right, top),
            new Point(right, bottom - chamfer),
            new Point(right - chamfer, bottom),
            new Point(left, bottom),
            new Point(left, top + chamfer),
        }, false));
        target.Figures.Add(figure);
    }

    private void BuildCyberShape()
    {
        double left = _capsuleLeft, right = _capsuleLeft + _capsuleWidth, top = RestTop, bottom = Bottom;
        var accent = new PathGeometry();
        _shapeGeometry.Figures.Clear();
        // the 2049 dock draws its own stepped slab; the rest take the chamfered plate
        if (!BuildBrShape(left, top, right, bottom)) AddPlate(_shapeGeometry, left, top, right, bottom, CyberChamfer);
        AddPlate(accent, left + 20, bottom + 4, left + 110, bottom + 8, 0);
        _cyberAccent.Data = accent;
        Canvas.SetLeft(_cyberDecal, right + CyberDecalGap);
        Canvas.SetTop(_cyberDecal, top + 6);
    }

    // every frame with the layout: the most magnified icon takes the item frame
    private void UpdateCyberHover(IReadOnlyList<double> scales)
    {
        if (!GlassSettings.Cyber || scales.Count == 0 || _isDragging)
        {
            MarkCyberSlot(null);
            return;
        }

        var index = 0;
        for (var i = 1; i < scales.Count; i++)
        {
            if (scales[i] > scales[index]) index = i;
        }

        var lift = (scales[index] - 1) / (HoverMaxScale - 1);
        lift = Math.Round(lift * 6) / 6; // it climbs in steps, it does not swell
        MarkCyberSlot(CyberDropSlot ?? (lift > .3 ? _slots[index] : null));
    }

    // a file held over an icon gets the same frame as the cursor
    private IconSlot? CyberDropSlot => GlassSettings.Cyber && _dropIndex >= 0 && _dropIndex < _slots.Count ? _slots[_dropIndex] : null;

    private void MarkCyberSlot(IconSlot? hovered)
    {
        SetFxHover(hovered);
        PlaceSlotFill(hovered);

        // the frame's inside is dark on every theme, where the ink would vanish
        var look = CyberLook.Current;
        var dockInk = CyberLook.Readable(look.Ink, look.Body);
        foreach (var slot in _slots)
        {
            bool isHovered = ReferenceEquals(slot, hovered) && GlassSettings.Cyber && !FxAsleep;
            bool isSettling = ReferenceEquals(slot, _fxSettleSlot) && !isHovered && GlassSettings.Cyber && !FxAsleep;
            var color = isHovered ? CyberLook.Readable(look.Accent, FxInk) : look.Ink;
            if (slot.LineBrush.Color != color) slot.LineBrush.Color = color;
            if (slot.Button.Content is Grid { Children: [Image artwork, ..] })
            {
                if (slot.Card is { } card)
                {
                    if (artwork.Opacity != 1) artwork.Opacity = 1;
                    ImageSource face;
                    // a colour card keeps its own frame and colours while the live logo plays in its aperture
                    bool colour = GlassSettings.IconSet == DockIconSet.ColorCards;
                    if (isHovered && CardIcons.ExtractLogo(card.OnFrame) is not null)
                    {
                        face = colour ? CardIcons.WithoutLogo(card.OnFrame) : CardIcons.FrameOnly;
                    }
                    else if (isSettling && CardIcons.ExtractLogo(card.OnDock) is not null)
                    {
                        face = colour ? CardIcons.WithoutLogo(card.OnDock) : CardIcons.OnBody(CardIcons.FrameOnly, look.Body, dockInk);
                    }
                    else
                    {
                        face = isHovered ? card.OnFrame : card.OnDock;
                    }

                    if (!ReferenceEquals(artwork.Source, face)) artwork.Source = face;
                }
                else
                {
                    if (artwork.Opacity != 1) artwork.Opacity = 1;
                }
            }
        }
    }

    private void RestoreCyberSlotArtwork(IconSlot slot)
    {
        if (slot.Button.Content is not Grid { Children: [Image artwork, ..] }) return;
        if (slot.Card is { } card)
        {
            artwork.Opacity = 1;
            if (!ReferenceEquals(artwork.Source, card.OnDock)) artwork.Source = card.OnDock;
        }
        else if (artwork.Opacity != 1)
        {
            artwork.Opacity = 1;
        }
    }

    // the frame's inside sits under the icons, its lines over them
    private void PlaceSlotFill(IconSlot? slot)
    {
        _slotFill.Visibility = slot is null ? Visibility.Collapsed : Visibility.Visible;
        if (slot is not null) _slotFill.Data = CyberFxLayer.SlotOutline(SlotFrameBounds(slot));
    }

    // the text and glyphs that sit on the dock itself
    private void ApplyCyberInk()
    {
        bool cyber = GlassSettings.Cyber;
        UpdateCyberGrain();
        var look = CyberLook.Current;
        var ink = cyber ? look.Ink : LitPlateInk() ?? Colors.White;
        var brush = new SolidColorBrush(ink);
        brush.Freeze();
        var soft = new SolidColorBrush(Color.FromArgb(0xB0, ink.R, ink.G, ink.B));
        soft.Freeze();
        _clockTime.Foreground = _clockDate.Foreground = _weatherTemp.Foreground = brush;
        _weatherPlace.Foreground = soft;
        if (DialInk() is { } dial)
        {
            var amber = new SolidColorBrush(dial);
            amber.Freeze();
            _clockTime.Foreground = _clockDate.Foreground = amber;
        }

        _clockTime.FontFamily = _clockDate.FontFamily = cyber ? CyberLook.Font : _clockFont;
        _clockTime.FontSize = ClockTimeSize(cyber);
        _clockDate.FontSize = cyber ? 15 : 14;
        _clockDate.Opacity = cyber ? 1 : 0.9;
        _weatherTemp.FontSize = cyber ? 20 : 17;
        _weatherPlaceSize = cyber ? 13 : 10;
        _weatherPlace.FontSize = _weatherPlaceSize;
        _weatherPlace.Foreground = cyber ? brush : soft;
        _weatherPlace.Width = cyber ? 56 : 46;
        _weatherIcon.Width = _weatherIcon.Height = cyber ? 26 : 30;
        _weatherIcon.Margin = new Thickness(0, 0, cyber ? 4 : 6, 0);
        _weatherTemp.FontFamily = _weatherPlace.FontFamily = _mediaTitle.FontFamily = _mediaArtist.FontFamily = _tooltipText.FontFamily = cyber ? CyberLook.Font : new FontFamily("Segoe UI");

        foreach (var text in new[] { _clockTime, _clockDate })
        {
            // the glass clock's soft glow
            if (text.Effect is DropShadowEffect halo) halo.Opacity = cyber ? 0 : 0.6;
        }

        byte line = !cyber ? (byte)0x2E : (byte)0x66;
        _lineBrush.Color = Color.FromArgb(line, ink.R, ink.G, ink.B);
        ((SolidColorBrush)_separator.Fill).Color = cyber || LitPlateInk() is not null ? Color.FromArgb(0x66, ink.R, ink.G, ink.B) : Color.FromArgb(0x6E, 0xFF, 0xFF, 0xFF);
        _runningDotBrush.Color = cyber ? CyberLook.Readable(look.Accent, look.Body) : LitPlateInk() is { } plateInk ? Color.FromArgb(0xCC, plateInk.R, plateInk.G, plateInk.B) : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF);

        var accent = new SolidColorBrush(look.Accent);
        accent.Freeze();
        _cyberAccent.Fill = accent;
        _cyberAccent.Visibility = cyber && !Floe.Core.Services.Product.Br ? Visibility.Visible : Visibility.Collapsed;
        _cyberDecal.Visibility = _cyberAccent.Visibility;
        if (cyber)
        {
            _decalBox.Stroke = CyberFxLayer.Solid(CyberLook.Readable(look.Body, DecalBacking));
            _decalText.Fill = CyberFxLayer.Solid(Color.FromRgb(0xF3, 0xEF, 0xDC));
            var words = new FormattedText(
                "BATCH A7-53X" + Environment.NewLine + "[ACCESS RESTRICTED]",
                System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(CyberLook.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                11,
                Brushes.White,
                VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { LineHeight = 13 };
            _decalText.Data = _decalTextEdge.Data = words.BuildGeometry(default);
            ShowSeconds();
        }

        bool barcode = cyber;
        _settingsDivider.Visibility = barcode ? Visibility.Collapsed : Visibility.Visible;
        _barcodeTag.Visibility = barcode ? Visibility.Visible : Visibility.Collapsed;
        _barcodeTag.Paint(look.Ink);

        // the clock's divider is a warning light on the HUD
        bool br = Floe.Core.Services.Product.Br;
        _clockDivider.Width = barcode ? (br ? 2 : ClockLight) : 1;
        _clockDivider.Height = barcode ? (br ? 15 : ClockLight) : 34;
        _clockDivider.RadiusX = _clockDivider.RadiusY = barcode ? 0 : .5;
        _clockDivider.Fill = barcode ? CyberFxLayer.Solid(look.Accent) : _lineBrush;
        _clockDivider.Opacity = 1;
        _grain.Visibility = cyber ? Visibility.Collapsed : Visibility.Visible;

        foreach (var (image, key, size) in _inkGlyphs)
        {
            var drawn = image == _settingsGlyph ? _appliedButtonGlyph : size;
            image.Source = cyber ? CyberIcons.Draw(CyberGlyph(key), brush) : ThemeGlyphs.Render(key, drawn, InkGlyphColor, DpiScale);
        }

        _cyberSettings.Visibility = cyber ? Visibility.Visible : Visibility.Collapsed;
        _settingsGlyph.Visibility = cyber ? Visibility.Collapsed : Visibility.Visible;
        if (cyber)
        {
            _cyberSettings.Paint(look.Ink, CyberLook.Readable(look.Accent, look.Body));
        }

        if (_weatherCondition is not null) _weatherIcon.Source = WeatherGlyph(_weatherCondition);
        FitWeatherPlace();
        ApplyCyberMedia();
        UpdateStartGlyph();
        UpdateDesktopGlyph();
        foreach (var slot in _slots) ApplyCyberIcon(slot);
    }

    // the cyber themes draw the apps of the outline set in the ink, as one family; the rest keep their own artwork
    private void ApplyCyberIcon(IconSlot slot)
    {
        if (ReferenceEquals(slot, _fxSettleSlot)) CancelFxSettle(restoreArtwork: false);
        if (slot.Button.Content is not Grid { Children: [Image artwork, Rectangle line, ..] }) return;
        var mask = ContourMask(slot.Item);
        // the 1982 dock's hand-drawn icons are shown as drawn, in the icon's own square
        if (BrIcons.Image(slot.Item.Name, slot.Item.ProcessName) is { } drawn)
        {
            slot.Card = null;
            artwork.Source = drawn;
            artwork.Opacity = 1;
            artwork.Width = artwork.Height = IconBox;
            artwork.Margin = new Thickness(0);
            artwork.Visibility = Visibility.Visible;
            line.Visibility = Visibility.Collapsed;
            UpdateStack(slot);
            return;
        }

        var card = CardIcon(slot.Item, out bool preserveLogoColors);
        var look = CyberLook.Current;
        var onDock = card is null ? null : CardIcons.OnBody(card, look.Body, CyberLook.Readable(look.Ink, look.Body), preserveLogoColors);
        slot.Card = card is null ? null : (onDock!, card);
        artwork.Source = onDock ?? slot.Item.Icon;
        artwork.Opacity = 1;
        artwork.Width = artwork.Height = IconBox + (card is null ? 0 : 2 * CardBleed);
        artwork.Margin = new Thickness(card is null ? 0 : -CardBleed);
        artwork.Visibility = mask is null ? Visibility.Visible : Visibility.Hidden;
        line.Visibility = mask is null ? Visibility.Collapsed : Visibility.Visible;
        slot.LineBrush.Color = CyberLook.Current.Ink;
        line.Fill = slot.LineBrush;
        line.OpacityMask = mask;
        UpdateStack(slot);
    }

    private static ImageBrush? ContourMask(DockItemViewModel item)
    {
        if (!GlassSettings.Cyber) return null;
        if (IconChoices.SetIcon(item.App) is { } file) return ContourIcons.Load(file);
        return !IconChoices.HasChoice(item.App) && GlassSettings.IconSet == DockIconSet.Contour ? ContourIcons.Mask(item.Name, item.ProcessName) : null;
    }

    private static ImageSource? CardIcon(DockItemViewModel item) => CardIcon(item, out _);

    private static ImageSource? CardIcon(DockItemViewModel item, out bool preserveLogoColors)
    {
        preserveLogoColors = false;
        if (!GlassSettings.Cyber) return null;
        if (IconChoices.CardIcon(item.App) is { } file) return CardIcons.Load(file);
        if (IconChoices.UsesForged(item.App)) return item.Icon is { } forced ? CardIcons.Forge(forced) : null;
        if (IconChoices.HasChoice(item.App)) return null;

        if (GlassSettings.IconSet == DockIconSet.ColorCards)
        {
            var baseCard = CardIcons.Image(item.Name, item.ProcessName) ?? (item.Icon is { } ownIcon ? CardIcons.Forge(ownIcon) : null);
            if (baseCard is null) return null;
            preserveLogoColors = true;
            return CardIcons.ForgeColor(baseCard, item.Icon, item.Name, item.ProcessName);
        }

        if (GlassSettings.IconSet != DockIconSet.Cards) return null;
        return CardIcons.Image(item.Name, item.ProcessName) ?? (item.Icon is { } own ? CardIcons.Forge(own) : null);
    }

    private static string CyberGlyph(string key) => key == "settings" ? "adjustments-horizontal" : "chevron-up";

    private ImageSource? WeatherGlyph(string condition) => GlassSettings.Cyber
        ? CyberIcons.Weather(condition.Replace(WeatherGlyphs.Night, ""), CyberFxLayer.Solid(CyberLook.Current.Ink))
        : ThemeGlyphs.Render(condition, 30, InkGlyphColor, DpiScale);

    private ImageSource? MediaGlyphSource(string key, double size) => GlassSettings.Cyber
        ? CyberIcons.Draw($"floe-{key}", CyberFxLayer.Solid(CyberLook.Current.Ink))
        : ThemeGlyphs.Render(key, size, GlyphColor, DpiScale);

    private Image MediaGlyph(string key, double size)
    {
        var glyph = Glyph(key, size);
        _mediaGlyphs.Add((glyph, key, size));
        return glyph;
    }

    // glass: the cover spreads under the text, darkened and melting away. Cyber: a square plate on the dock's own
    // colour, with the text and the buttons in its ink
    private void ApplyCyberMedia()
    {
        bool cyber = GlassSettings.Cyber;
        var ink = cyber ? CyberLook.Current.Ink : Colors.White;
        Brush Tone(byte alpha) => CyberFxLayer.Solid(Color.FromArgb(alpha, ink.R, ink.G, ink.B));

        _media.Width = MediaWidth;
        ApplyTaskbarMedia();
        _cover.Margin = cyber ? new Thickness(0, -8, 0, -8) : CoverBleed;
        _cover.HorizontalAlignment = cyber ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        _cover.Width = cyber ? CoverSquare : double.NaN;
        bool fx = CoverFxOn;
        _cover.OpacityMask = cyber || fx ? null : _coverMelt;
        _cover.Clip = cyber ? CyberFxLayer.Plate(new Rect(0, 0, CoverSquare, CoverSquare), CoverChamfer) : fx ? null : _coverClip;
        foreach (var glass in _coverGlass) glass.Visibility = cyber || fx ? Visibility.Collapsed : Visibility.Visible;
        // the crystal and the record draw the cover themselves; the pictures stay loaded for the intros
        _mediaArt.Visibility = _mediaArtBehind.Visibility = fx ? Visibility.Collapsed : Visibility.Visible;
        ApplyCoverCard();

        _mediaText.Margin = cyber ? new Thickness(CoverSquare + 8, 0, 2, 0) : fx ? new Thickness(59, 0, 6, 0) : new Thickness(6, 0, 6, 0);
        _mediaTitle.Foreground = Tone(0xFF);
        _mediaArtist.Foreground = Tone(cyber ? (byte)0xFF : (byte)0xB0);
        _mediaTitle.FontSize = cyber ? 16 : 12.5;
        _mediaArtist.FontSize = cyber ? 13 : 10.5;
        _mediaTrack.Background = Tone(0x33);
        _mediaFill.Background = cyber ? CyberFxLayer.Solid(CyberLook.Current.Accent) : Tone(0xDD);
        _mediaTrack.CornerRadius = _mediaFill.CornerRadius = new CornerRadius(cyber ? 0 : 1);

        foreach (var (image, key, size) in _mediaGlyphs) image.Source = MediaGlyphSource(key, size);
        _playGlyph.Source = MediaGlyphSource(_mediaPlaying ? "pause" : "play", 22);

        // under the text the cover is only its colours: lettering on it would run into the title and the buttons
        _mediaArt.Effect = cyber ? null : CoverBlur;
        _mediaArtBehind.Effect = cyber ? null : CoverBlur;
    }

    private static readonly System.Windows.Media.Effects.BlurEffect CoverBlur = MakeCoverBlur();

    private static System.Windows.Media.Effects.BlurEffect MakeCoverBlur()
    {
        var blur = new System.Windows.Media.Effects.BlurEffect { Radius = 14, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
        blur.Freeze();
        return blur;
    }

    private double _weatherPlaceSize = 10;

    private void FitWeatherPlace() => _weatherPlace.FontSize = _weatherPlaceSize;

    private Color InkGlyphColor => GlassSettings.Cyber ? CyberLook.Current.Ink : GlyphColor;

    private Color StartGlyphColor => GlassSettings.Cyber ? CyberLook.Current.Ink : DesktopButtonSettings.Color;
}
