using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.SongIntro;
using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Models;

namespace Floe.App.Windows;

/// <summary>
/// The dock's trailing sections: now playing, weather, clock and the Quick Settings button.
/// Now playing exists only while music plays; it arrives as a drop of glass that falls onto the
/// dock and melts into it.
/// </summary>
public partial class DockWindow
{
    // the taskbar's buttons are drawn larger, and the card grows by what they take
    private static double MediaWidth => (GlassSettings.Cyber || CoverFxOn ? 286 : 250) + (MediaButton * 3 * (MediaButtonScale - 1));

    private static double MediaButtonScale => DockSettings.TaskbarOn ? TaskbarMediaButtonScale : 1;
    private const double WeatherWidth = 84;
    private const double ArtSize = 40;
    private const double MediaButton = 30;
    private static readonly TimeSpan MediaLinger = TimeSpan.FromSeconds(4);
    private static readonly Color GlyphColor = Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF);

    private readonly Grid _media = new() { Width = MediaWidth, Height = ArtSize, Opacity = 0 };
    private readonly Image _mediaArt = new() { Stretch = Stretch.UniformToFill };
    private readonly ColumnDefinition _mediaButtonsColumn = new();
    private readonly ScaleTransform _mediaButtonsScale = new(1, 1);
    // the cover before a track change, under the new one while that fades in
    private readonly Image _mediaArtBehind = new() { Stretch = Stretch.UniformToFill };
    // the cover fills the whole section, a little past the text, up to the dividers and nearly the bar's height
    private static readonly Thickness CoverBleed = new(-(ClockGap / 2) + 2, -8, -(ClockGap / 2) + 2, -8);
    private const double CoverRadius = 12;
    private readonly Grid _cover = new() { IsHitTestVisible = false };
    private readonly RectangleGeometry _coverClip = new() { RadiusX = CoverRadius, RadiusY = CoverRadius };
    private readonly List<UIElement> _coverGlass = new();
    private readonly List<(Image Image, string Key, double Size)> _mediaGlyphs = new();
    private readonly StackPanel _mediaText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _mediaTrack = new();
    private readonly Border _mediaFill = new() { RenderTransformOrigin = new Point(0, 0.5) };
    private Brush? _coverMelt;
    private readonly TextBlock _mediaTitle = new() { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _mediaArtist = new() { Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ScaleTransform _mediaProgress = new(0, 1);
    private readonly Image _playGlyph = new() { Width = 22, Height = 22, IsHitTestVisible = false };
    private readonly Rectangle _mediaDivider = new() { Width = 1, Height = 34 };

    private readonly StackPanel _weather = new() { Orientation = Orientation.Horizontal, Width = WeatherWidth, Height = 40 };
    private readonly Image _weatherIcon = new() { Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _weatherTemp = new() { Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.SemiBold, Text = "–" };
    private readonly TextBlock _weatherPlace = new() { Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, Width = 46 };
    private readonly Rectangle _sectionDivider = new() { Width = 1, Height = 34 };

    private readonly Grid _quickSettings = new() { Width = StartWidth, Height = StartWidth, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly Image _settingsGlyph = new() { Width = StartGlyph, Height = StartGlyph, IsHitTestVisible = false };
    private readonly CyberSettingsGlyph _cyberSettings = new(StartGlyph);
    private readonly Rectangle _settingsDivider = new() { Width = 1, Height = 34 };
    private readonly BarcodeTag _barcodeTag = new(34) { Visibility = Visibility.Collapsed };

    private const double DesktopWidth = 34;
    private const double DesktopGap = 10;
    private readonly Rectangle _desktopDivider = new() { Width = 1, Height = 34 };
    private readonly Grid _showDesktop = new() { Width = DesktopWidth, Height = StartWidth, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly Image _desktopGlyph = new() { Width = StartGlyph, Height = StartGlyph, IsHitTestVisible = false };
    // the glass show-desktop button: the windows (above) slide down into the line (below) on hover; the host clips
    // them at the line so they vanish into it
    private readonly Image _desktopBase = new() { Width = StartGlyph, Height = StartGlyph, IsHitTestVisible = false };
    private readonly Grid _desktopWindows = new() { Width = StartGlyph, Height = StartGlyph, IsHitTestVisible = false };
    private readonly TranslateTransform _desktopDrop = new();
    // the line is the glyph grid's row 21 of 24; the windows' top row is row 2
    private const double DesktopLineRow = 21, DesktopTopRow = 2, DesktopGridRows = 24;
    private readonly DesktopSlabGlyph _desktopSlab = new(DesktopWidth, StartWidth);
    private readonly Border _desktopEdgeBar = new() { Width = 3, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };

    private LiquidDropWindow? _dropWindow;
    private CubesIntroWindow? _cubesIntroWindow;
    private SongIntroWindow? _songIntroWindow;
    private bool _introIsSong;
    private bool _introIsCubes;
    private bool _cubesOutro;
    private double _dropImpact = LiquidDropWindow.ImpactTime;
    private double _dropX;

    private readonly DispatcherTimer _mediaTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(15) };

    private double _mediaReveal;
    private double _mediaRevealVel;
    private double _mediaTarget;
    private double _dropTime = -1;
    private DateTime _lastPlaying = DateTime.MinValue;
    private bool _mediaRefreshing;
    private bool _mediaPlaying;
    // the text box can hold a scrambled title for a moment, this is the real one
    private string _mediaTrackTitle = string.Empty;
    // the app that plays, so a click on the cover can bring it forward
    private string? _mediaSource;
    private double _restContent;

    /// <summary>Width of everything after the icons, with now playing grown to <paramref name="media"/>.</summary>
    private static double TrailWidth(double media) => DockSettings.Vertical
        // down a side: no song, no weather, and the time alone in a short slot
        ? ClockGap + TrayWidth + ClockGap + SideClockSlot + StartGap + StartWidth + DesktopGap + DesktopWidth + ClockPad
        : ClockGap + ((MediaWidth + ClockGap) * media) + WeatherWidth + TrayWidth + ClockGap + ClockWidth + StartGap + StartWidth + DesktopGap + DesktopWidth + ClockPad;

    private bool SectionsSettled => _dropTime < 0 && !_cubesOutro && Math.Abs(_mediaReveal - RevealTarget) < 0.002 && Math.Abs(_mediaRevealVel) < 0.01;

    private void InitializeSections()
    {
        foreach (var divider in new[] { _mediaDivider, _sectionDivider, _settingsDivider, _desktopDivider })
        {
            divider.Width = 1;
            divider.Height = 34;
            divider.RadiusX = divider.RadiusY = 0.5;
            divider.Fill = _lineBrush;
            divider.IsHitTestVisible = false;
            _clockLayer.Children.Add(divider);
        }

        _clockLayer.Children.Add(_barcodeTag);

        BuildMedia();
        BuildWeather();
        BuildSettings();
        BuildShowDesktop();
        _clockLayer.Children.Add(_media);
        _clockLayer.Children.Add(_weather);
        _clockLayer.Children.Add(_quickSettings);
        _clockLayer.Children.Add(_showDesktop);
        InitializeTray();
        InitializeCover();

        _mediaTimer.Tick += async (_, _) => await PollMediaAsync();
        _mediaTimer.Start();
        _weatherTimer.Tick += async (_, _) => await RefreshWeatherAsync();
        _weatherTimer.Start();
        DesktopButtonSettings.Changed += OnDesktopButtonSettingsChanged;
        DpiChanged += OnDesktopDpiChanged;
        Closed += (_, _) =>
        {
            DesktopButtonSettings.Changed -= OnDesktopButtonSettingsChanged;
            GlassSettings.WeatherCityChanged -= OnWeatherCityChanged;
            DpiChanged -= OnDesktopDpiChanged;
            _mediaTimer.Stop();
            _weatherTimer.Stop();
            _dropWindow?.Close();
            _cubesIntroWindow?.Close();
            _songIntroWindow?.Close();
        };

        _ = RefreshMediaAsync();
        _ = RefreshWeatherAsync();
        GlassSettings.WeatherCityChanged += OnWeatherCityChanged;
    }

    private void OnWeatherCityChanged() => _ = RefreshWeatherAsync();

    private readonly StackPanel _mediaButtons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private void BuildMedia()
    {
        _media.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _mediaButtonsColumn.Width = new GridLength(MediaButton * 3 * MediaButtonScale);
        _media.ColumnDefinitions.Add(_mediaButtonsColumn);
        _media.Children.Add(BuildCover());

        var progress = new Grid { Height = 2, Margin = new Thickness(0, 4, 0, 0) };
        _mediaFill.RenderTransform = _mediaProgress;
        progress.Children.Add(_mediaTrack);
        progress.Children.Add(_mediaFill);

        _mediaText.Children.Add(_mediaTitle);
        _mediaText.Children.Add(_mediaArtist);
        _mediaText.Children.Add(progress);
        Grid.SetColumn(_mediaText, 0);
        _media.Children.Add(_mediaText);

        var buttons = _mediaButtons;
        buttons.LayoutTransform = _mediaButtonsScale;
        _mediaButtonsScale.ScaleX = _mediaButtonsScale.ScaleY = MediaButtonScale;
        buttons.Children.Add(GlyphButton(MediaGlyph("previous", 20), MediaButton, () => _ = MediaService.PreviousAsync()));
        _playGlyph.Source = MediaGlyphSource("play", 22);
        buttons.Children.Add(GlyphButton(_playGlyph, MediaButton, () => _ = TogglePlayAsync()));
        buttons.Children.Add(GlyphButton(MediaGlyph("next", 20), MediaButton, () => _ = MediaService.NextAsync()));
        Grid.SetColumn(buttons, 1);
        _media.Children.Add(buttons);

        // the cover and the titles open the player; the buttons handle their own clicks first
        _media.Background = Brushes.Transparent;
        _media.Cursor = Cursors.Hand;
        _media.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            BringPlayerForward(_mediaSource);
        };
    }

    // The album cover as the section's backdrop: it melts into the glass at both ends, darkens under the text and
    // buttons so they stay readable, and carries the same soft sheen as the glass on top.
    private Grid BuildCover()
    {
        var cover = _cover;
        cover.Margin = new Thickness(0, 4, 0, 4);
        _coverClip.RadiusX = _coverClip.RadiusY = 12;
        Grid.SetColumnSpan(cover, 2);
        cover.Children.Add(_coverCard);
        cover.Children.Add(_mediaArtBehind);
        cover.Children.Add(_mediaArt);

        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0, 0, 0), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x84, 0, 0, 0), 0.45));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0, 0, 0), 1));
        shade.Freeze();
        _coverGlass.Add(new Border { Background = shade });

        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.5));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x1A, 0, 0, 0), 1));
        sheen.Freeze();
        _coverGlass.Add(new Border { Background = sheen });
        foreach (var glass in _coverGlass) cover.Children.Add(glass);

        var melt = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        melt.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        melt.GradientStops.Add(new GradientStop(Colors.White, 0.1));
        melt.GradientStops.Add(new GradientStop(Colors.White, 0.9));
        melt.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        melt.Freeze();
        _coverMelt = melt;
        cover.SizeChanged += (_, e) => _coverClip.Rect = new Rect(e.NewSize);
        return cover;
    }

    // a new track's cover fades in over the last one instead of popping in
    private void ShowCover(ImageSource? artwork)
    {
        _mediaArtBehind.Source = _mediaArt.Source;
        _mediaArt.Source = artwork;
        _coverCard.Show(artwork);
        if (_introIsSong && _dropTime >= 0) _songIntroWindow?.ShowCover(artwork);
        if (GlassSettings.Cyber)
        {
            // the block swap is a cyber effect: nothing of it plays while the dock is dozed
            if (!FxAsleep) PlayCoverSwap();
            return;
        }

        _mediaArt.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private void BuildWeather()
    {
        _weatherIcon.Margin = new Thickness(0, 0, 6, 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(_weatherTemp);
        text.Children.Add(_weatherPlace);
        _weatherIconHost.Children.Add(_weatherIcon);
        _weather.Children.Add(_weatherIconHost);
        _weather.Children.Add(text);
    }

    private void BuildSettings()
    {
        _settingsGlyph.Source = ThemeGlyphs.Render("settings", StartGlyph, GlyphColor, DpiScale);
        _inkGlyphs.Add((_settingsGlyph, "settings", StartGlyph));
        _settingsGlyph.Effect = GlyphShadow;
        _quickSettings.ToolTip = Loc.T("Hızlı ayarlar");
        _quickSettings.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        _quickSettings.RenderTransform = scale;
        _quickSettings.Children.Add(_settingsGlyph);
        _quickSettings.Children.Add(_cyberSettings);
        _quickSettings.MouseEnter += (_, _) =>
        {
            AnimateGlyph(scale, _settingsGlyph, 1.12, 1);
            if (GlassSettings.Cyber) _cyberSettings.Engage(true);
        };
        _quickSettings.MouseLeave += (_, _) =>
        {
            AnimateGlyph(scale, _settingsGlyph, 1, 1);
            _cyberSettings.Engage(false);
        };
        _quickSettings.MouseLeftButtonUp += (_, _) =>
        {
            var center = _quickSettings.PointToScreen(new Point(StartWidth / 2, StartWidth / 2));
            QuickSettings.OpenAt((int)Math.Round(center.X));
        };
    }

    private void BuildShowDesktop()
    {
        _showDesktop.ToolTip = Loc.T("Masaüstünü göster");
        _desktopGlyph.Effect = _desktopBase.Effect = GlyphShadow;
        RenderOptions.SetBitmapScalingMode(_desktopGlyph, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(_desktopBase, BitmapScalingMode.HighQuality);
        _desktopGlyph.RenderTransform = _desktopDrop;
        _desktopWindows.Clip = new RectangleGeometry(new Rect(0, 0, StartGlyph, StartGlyph * DesktopLineRow / DesktopGridRows));
        _desktopWindows.Children.Add(_desktopGlyph);
        _showDesktop.Children.Add(_desktopWindows);
        _showDesktop.Children.Add(_desktopBase);
        _showDesktop.Children.Add(_desktopSlab);
        _showDesktop.Children.Add(_desktopEdgeBar);

        _showDesktop.MouseEnter += (_, _) => ShowDesktopHover(true);
        _showDesktop.MouseLeave += (_, _) => ShowDesktopHover(false);
        _showDesktop.MouseLeftButtonDown += (_, _) => _desktopSlab.Pressed(true);
        _showDesktop.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _desktopSlab.Pressed(false);
            DesktopController.ShowDesktop();
        };
        UpdateDesktopGlyph();
    }

    // the cursor over the button, or a drag held over it (DockWindow.DragDrop)
    private void ShowDesktopHover(bool on)
    {
        var duration = TimeSpan.FromMilliseconds(160);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        if (on)
        {
            // the windows go down into the line and the line lights up: what a click does
            _desktopDrop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(DesktopDropDistance, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
            });
            _desktopBase.BeginAnimation(OpacityProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
            _desktopEdgeBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
            _desktopSlab.Peek(true);
            return;
        }

        _desktopDrop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        _desktopBase.BeginAnimation(OpacityProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
        _desktopEdgeBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0.75, duration) { EasingFunction = ease });
        _desktopSlab.Peek(false);
        _desktopSlab.Pressed(false);
    }

    // far enough that the windows' top row passes the line, so nothing of them is left above it
    private static double DesktopDropDistance => StartGlyph * (DesktopLineRow - DesktopTopRow + 1) / DesktopGridRows;

    private void OnDesktopButtonSettingsChanged() => Dispatcher.BeginInvoke(UpdateDesktopGlyph);

    private void OnDesktopDpiChanged(object sender, DpiChangedEventArgs e) => UpdateDesktopGlyph();

    private void UpdateDesktopGlyph()
    {
        bool cyber = GlassSettings.Cyber;
        _desktopSlab.Visibility = cyber ? Visibility.Visible : Visibility.Collapsed;
        _desktopEdgeBar.Visibility = Visibility.Collapsed; // the hairline glyph draws its own one pixel rail
        _desktopWindows.Visibility = cyber ? Visibility.Collapsed : Visibility.Visible;
        _desktopBase.Visibility = cyber ? Visibility.Collapsed : Visibility.Visible;
        if (cyber)
        {
            var look = CyberLook.Current;
            var accent = CyberLook.Readable(look.Accent, look.Body);
            _desktopSlab.Paint(StartGlyphColor, accent, look.Body);
            _desktopEdgeBar.Background = Effects.Cyber.CyberFxLayer.Solid(accent);
            _desktopEdgeBar.Opacity = 0.75;
            return;
        }

        _desktopGlyph.Source = ThemeGlyphs.Render("show-desktop", StartGlyph, InkGlyphColor, DpiScale);
        _desktopBase.Source = ThemeGlyphs.Render("show-desktop-base", StartGlyph, InkGlyphColor, DpiScale);
    }

    // thin glyphs stand on whatever light runs through the glass: a tight dark edge keeps them apart from it
    private static readonly System.Windows.Media.Effects.DropShadowEffect GlyphShadow = MakeGlyphShadow();

    private static System.Windows.Media.Effects.DropShadowEffect MakeGlyphShadow()
    {
        var shadow = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 5, Opacity = 0.75 };
        shadow.Freeze();
        return shadow;
    }

    private double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private Image Glyph(string key, double size) => new()
    {
        Width = size,
        Height = size,
        IsHitTestVisible = false,
        Source = ThemeGlyphs.Render(key, size, GlyphColor, DpiScale),
    };

    private static Grid GlyphButton(Image glyph, double size, Action click)
    {
        var button = new Grid { Width = size, Height = size, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var scale = new ScaleTransform(1, 1);
        button.RenderTransformOrigin = new Point(0.5, 0.5);
        button.RenderTransform = scale;
        glyph.Effect = GlyphShadow;
        button.Children.Add(glyph);
        button.MouseEnter += (_, _) => AnimateGlyph(scale, glyph, 1.15, 1);
        button.MouseLeave += (_, _) => AnimateGlyph(scale, glyph, 1, 1);
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return button;
    }

    private static void AnimateGlyph(ScaleTransform scale, UIElement glyph, double to, double opacity)
    {
        var duration = TimeSpan.FromMilliseconds(160);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
        glyph.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, duration) { EasingFunction = ease });
    }

    private async Task TogglePlayAsync()
    {
        await MediaService.TogglePlayPauseAsync();
        await RefreshMediaAsync();
    }

    private async Task PollMediaAsync()
    {
        // nothing of the media section can be on screen while the dock is tucked away;
        // the first tick after it comes back refreshes it again
        if (!IsVisible || !_shown || _fullscreenHidden)
        {
            return;
        }

        await RefreshMediaAsync();
    }

    private async Task RefreshMediaAsync()
    {
        if (_mediaRefreshing)
        {
            return;
        }

        _mediaRefreshing = true;
        try
        {
            var media = await MediaService.GetAsync();
            var playing = media is not null && !string.IsNullOrWhiteSpace(media.Title) && media.Playing;
            if (media is not null && !string.IsNullOrWhiteSpace(media.Title))
            {
                // the poll runs every second - only touch what actually changed
                if (_mediaTrackTitle != media.Title)
                {
                    _mediaTitle.Text = _mediaTrackTitle = media.Title;
                    if (GlassSettings.Cyber) DecodeTitle(media.Title);
                    else SlideTrackIn();
                }

                if (_mediaArtist.Text != media.Artist)
                {
                    _mediaArtist.Text = media.Artist;
                }

                _mediaSource = media.Source;

                // MediaService hands back the same frozen bitmap for the same track
                if (!ReferenceEquals(_mediaArt.Source, media.Artwork))
                {
                    ShowCover(media.Artwork);
                }

                // sub-pixel progress moves are not worth invalidating the transform
                if (Math.Abs(_mediaProgress.ScaleX - media.Progress) > 0.001)
                {
                    _mediaProgress.ScaleX = media.Progress;
                }
            }

            if (playing != _mediaPlaying)
            {
                _mediaPlaying = _coverCard.Playing = playing;
                _playGlyph.Source = MediaGlyphSource(playing ? "pause" : "play", 22);
            }

            if (playing)
            {
                _lastPlaying = DateTime.Now;
                CancelCoverOut();
                if (_mediaTarget == 0 && _dropTime < 0)
                {
                    StartDrop();
                }
            }
            else if (_mediaTarget > 0 && (media is null || DateTime.Now - _lastPlaying > MediaLinger))
            {
                // a closed player leaves at once; a short pause from the dock itself should not
                if (GlassSettings.Cyber && !FxAsleep && IsVisible && _shown && _mediaReveal >= 0.3)
                {
                    PlayCoverOut();
                }
                else
                {
                    _mediaTarget = 0;
                    StartCubesOutro();
                    EnsureAnimation();
                }
            }
        }
        catch (Exception ex)
        {
            Log($"media section: {ex.Message}");
        }
        finally
        {
            _mediaRefreshing = false;
        }
    }

    private async Task RefreshWeatherAsync()
    {
        try
        {
            _weatherPlace.Text = WeatherService.Place;
            // --weather=<condition> shows that weather in a preview render without waiting on the network
            if (Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--weather=", StringComparison.OrdinalIgnoreCase)) is { } preview)
            {
                _weatherTemp.Text = "23°";
                _weatherPlace.Text = "Eskişehir";
                _weatherCondition = preview["--weather=".Length..];
                _weatherIcon.Source = WeatherGlyph(_weatherCondition);
                FitWeatherPlace();
                return;
            }

            var weather = await WeatherService.GetAsync();
            if (weather is null)
            {
                return;
            }

            _weatherTemp.Text = $"{Math.Round(weather.Temperature)}°";
            _weatherPlace.Text = weather.Location;
            _weatherCondition = weather.Night ? weather.Condition + WeatherGlyphs.Night : weather.Condition;
            _weatherIcon.Source = WeatherGlyph(_weatherCondition);
            FitWeatherPlace();
        }
        catch (Exception ex)
        {
            Log($"weather section: {ex.Message}");
        }
    }

    private void StartDrop()
    {
        // down a side the song is not shown, so nothing flies in to open it
        if (!IsVisible || !_shown || DockSettings.Vertical)
        {
            _mediaTarget = 1;
            EnsureAnimation();
            return;
        }

        if (GlassSettings.Cyber)
        {
            _mediaTarget = 1;
            // the cover wipe is a cyber effect: nothing of it plays while the dock is dozed
            if (!FxAsleep) PlayCoverIn();
            EnsureAnimation();
            return;
        }

        _introIsCubes = GlassSettings.Intro is NowPlayingIntro.Cubes or NowPlayingIntro.Dust;
        _introIsSong = SongIntro is not null;
        _dropImpact = _introIsCubes ? CubesIntroWindow.ImpactTime : LiquidDropWindow.ImpactTime;
        if (_introIsCubes)
        {
            _cubesOutro = false;
            _cubesIntroWindow ??= new CubesIntroWindow(!NoFx.Contains("exclude"));
            _cubesIntroWindow.Start(SlotOnScreen(), _mediaArt.Source, _mediaPlaying, SlotScale(), GlassSettings.Intro == NowPlayingIntro.Dust);
        }
        else if (SongIntro is { } part)
        {
            if (_songIntroWindow?.Part != part)
            {
                _songIntroWindow?.Close();
                _songIntroWindow = new SongIntroWindow(part, !NoFx.Contains("exclude"));
            }

            _dropImpact = _songIntroWindow.ImpactTime;
            _songIntroWindow.Start(SongPlace(), _mediaArt.Source, _appliedCover);
        }
        else
        {
            _dropWindow ??= new LiquidDropWindow(!NoFx.Contains("exclude"));
            _dropWindow.Start(RimOnScreen());
        }

        _dropTime = 0;
        EnsureAnimation();
    }

    /// <summary>Where the drop lands: the dock's top edge above the now-playing slot, in screen DIP.</summary>
    private Point RimOnScreen()
    {
        // the glass edge the eye reads sits a few DIP inside the capsule bounds
        var p = _clockLayer.PointToScreen(new Point(_dropX, RestTop + 7));
        return new Point(p.X / DpiScale, p.Y / DpiScale);
    }

    /// <summary>Where the cubes build the section: the middle of the now-playing slot, in screen DIP.</summary>
    private Point SlotOnScreen()
    {
        // _dropX centres the gap with its divider; the section itself sits half a divider gap to the left
        var p = _clockLayer.PointToScreen(new Point(_dropX - (ClockGap * Math.Max(0, _mediaReveal) / 2), RestTop + (RestBarHeight / 2)));
        return new Point(p.X / DpiScale, p.Y / DpiScale);
    }

    /// <summary>How large the sections are drawn on screen in DIP per layout DIP: below 1 while the dock is shrunk.</summary>
    private double SlotScale()
    {
        var a = _clockLayer.PointToScreen(new Point(0, 0));
        var b = _clockLayer.PointToScreen(new Point(100, 0));
        var scale = (b - a).Length / (100 * DpiScale);
        return scale > 0.1 && scale < 4 ? scale : 1;
    }

    /// <summary>The shader intro picked in the settings; null for the others, and when its shader does not run here.</summary>
    private static SongIntroPart? SongIntro
    {
        get
        {
            SongIntroPart? part = GlassSettings.Intro switch
            {
                NowPlayingIntro.Beam => SongIntroPart.Beam,
                NowPlayingIntro.Edge => SongIntroPart.Edge,
                NowPlayingIntro.Record => SongIntroPart.Record,
                _ => null,
            };
            return part is { } known && SongIntroEffect.IsAvailable(known) ? part : null;
        }
    }

    private SongIntroPlace SongPlace()
    {
        double open = Math.Max(0, _mediaReveal), middle = _dropX - (ClockGap * open / 2), full = MediaWidth - CoverBleed.Left - CoverBleed.Right;
        return new SongIntroPlace(SlotOnScreen(), SlotScale(), _capsuleLeft - middle, _capsuleLeft + _capsuleWidth - middle,
            RestBarHeight, full * open, full, DockSettings.Edge == DockEdge.Top);
    }

    /// <summary>With the cubes or dust intro the section breaks back into cubes or dust that scatter as it closes.</summary>
    private void StartCubesOutro()
    {
        if (GlassSettings.Intro is not (NowPlayingIntro.Cubes or NowPlayingIntro.Dust) || !IsVisible || !_shown || _mediaReveal < 0.3 || DockSettings.Vertical)
        {
            return;
        }

        _dropTime = -1;
        _introIsCubes = true;
        _introIsSong = false;
        _cubesIntroWindow ??= new CubesIntroWindow(!NoFx.Contains("exclude"));
        _cubesIntroWindow.StartOutro(SlotOnScreen(), _mediaArt.Source, _mediaPlaying, SlotScale(), GlassSettings.Intro == NowPlayingIntro.Dust);
        _cubesOutro = true;
    }

    /// <summary>Advances the drop and the now-playing width; called from the dock's frame loop.</summary>
    private void AnimateSections(double dt)
    {
        if (_dropTime >= 0)
        {
            _dropTime += dt;
            if (_dropTime >= _dropImpact && _mediaTarget == 0)
            {
                // impact: the dock opens up to take the drop in
                _mediaTarget = 1;
            }

            var advanced = _introIsSong ? _songIntroWindow?.Advance(dt, SongPlace()) ?? false : _introIsCubes
                ? _cubesIntroWindow?.Advance(dt, SlotOnScreen(), SlotScale()) ?? false
                : _dropWindow?.Advance(dt, RimOnScreen().X) ?? false;
            if (!advanced)
            {
                _dropTime = -1;
            }
        }

        if (_cubesOutro)
        {
            _cubesOutro = _cubesIntroWindow?.Advance(dt, SlotOnScreen(), SlotScale()) ?? false;
        }

        if (_metalEffect is not null)
        {
            // the metal rim lights up where the drop lands and the glints run off along it
            var age = _dropTime - _dropImpact;
            _metalEffect.FlashAge = _dropTime >= 0 && age >= 0 && !_introIsCubes && !_introIsSong ? age : -1;
            _metalEffect.FlashX = _dropX - _capsuleLeft;
        }

        // a soft spring: the opening overshoots a touch, like liquid settling
        if (GlassSettings.Cyber)
        {
            // the cyber themes slide open at a flat rate and stop dead
            _mediaRevealVel = 0;
            _mediaReveal += Math.Clamp(RevealTarget - _mediaReveal, -dt / CoverSlide, dt / CoverSlide);
        }
        else
        {
            _mediaReveal = Math.Max(0, Spring(_mediaReveal, ref _mediaRevealVel, RevealTarget, dt, 150, 17));
        }

        if (SectionsSettled)
        {
            _mediaReveal = RevealTarget;
            _mediaRevealVel = 0;
        }

        _restCapsuleWidth = TaskbarOn ? _capsuleWidth : LeadX + _restContent + TrailWidth(_mediaReveal);
        _restCapsuleLeft = TaskbarOn ? _capsuleLeft : (_windowWidth - _restCapsuleWidth) / 2;
    }

    /// <summary>Lays the sections out from the end of the icon row.</summary>
    private void PositionSections(double x)
    {
        var vertical = DockSettings.Vertical;
        // a side dock has no room across its bar for the song: it stays closed there
        var reveal = vertical ? 0 : Math.Max(0, _mediaReveal);
        var lineTop = RestTop + ((RestBarHeight - _sectionDivider.Height) / 2);
        // on the taskbar the group, the song with it, stands against the right edge
        if (TaskbarOn) x = BarRight - TrailWidth(reveal);
        _taskbarRightStart = x;

        _sectionsX = x + (ClockGap / 2);
        Canvas.SetLeft(_sectionDivider, _sectionsX);
        Canvas.SetTop(_sectionDivider, lineTop);
        x += ClockGap;

        // now playing grows from its centre; its content fades in once there is room for it
        var mediaSpan = (MediaWidth + ClockGap) * reveal;
        _taskbarMediaLeft = x + ((mediaSpan - ClockGap * reveal - MediaWidth) / 2);
        Canvas.SetLeft(_media, _taskbarMediaLeft);
        Canvas.SetTop(_media, RestTop + ((RestBarHeight - ArtSize) / 2));
        // while the cubes stand in for the section the real one stays hidden under them
        var veil = _introIsSong ? _songIntroWindow?.ContentVeil ?? 1 : _introIsCubes && _cubesIntroWindow is not null ? _cubesIntroWindow.ContentVeil : 1;
        _media.Opacity = GlassSettings.Cyber ? (reveal > 0.5 && !_coverGone ? 1 : 0) : Math.Clamp((reveal - 0.55) / 0.4, 0, 1) * veil;
        _coverCard.Laid = _dropTime >= 0 ? _introIsSong || _introIsCubes : _coverCard.Laid && reveal > 0.01;
        _coverCard.Open = CoverFxOn && _media.Opacity > 0;
        _media.IsHitTestVisible = reveal > 0.9;
        _media.Visibility = reveal > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        x += mediaSpan;
        Canvas.SetLeft(_mediaDivider, x - (ClockGap / 2));
        Canvas.SetTop(_mediaDivider, lineTop);
        _mediaDivider.Opacity = Math.Clamp(reveal, 0, 1);

        _dropX = x - (mediaSpan / 2);

        Canvas.SetLeft(_weather, x);
        Canvas.SetTop(_weather, RestTop + ((RestBarHeight - _weather.Height) / 2));
        if (!vertical) x += WeatherWidth;

        // the ^ for the background apps sits before the clock, as Windows has it
        Canvas.SetLeft(_tray, x);
        Canvas.SetTop(_tray, RestTop + ((RestBarHeight - StartWidth) / 2));
        x += TrayWidth;

        _clockX = x + (ClockGap / 2);
        Canvas.SetLeft(_clockDivider, _clockX - ((_clockDivider.Width - 1) / 2));
        Canvas.SetTop(_clockDivider, RestTop + ((RestBarHeight - _clockDivider.Height) / 2));
        x += ClockGap;
        if (vertical)
        {
            // the time is turned upright about its middle, so its middle sits in the middle of the short slot
            var height = _clock.ActualHeight > 0 ? _clock.ActualHeight : 24;
            Canvas.SetLeft(_clock, x + ((SideClockSlot - SideClockWidth) / 2));
            Canvas.SetTop(_clock, RestTop + ((RestBarHeight - height) / 2));
            x += SideClockSlot;
        }
        else
        {
            Canvas.SetLeft(_clock, x);
            Canvas.SetTop(_clock, RestTop + 6);
            x += ClockWidth;
        }

        Canvas.SetLeft(_settingsDivider, x + (StartGap / 2) - ((_settingsDivider.Width - 1) / 2));
        Canvas.SetTop(_settingsDivider, lineTop);
        Canvas.SetLeft(_barcodeTag, x + (StartGap / 2) - (_barcodeTag.Width / 2));
        Canvas.SetTop(_barcodeTag, lineTop);
        x += StartGap;
        Canvas.SetLeft(_quickSettings, x);
        Canvas.SetTop(_quickSettings, RestTop + ((RestBarHeight - StartWidth) / 2));
        x += StartWidth;

        Canvas.SetLeft(_desktopDivider, x + (DesktopGap / 2) - ((_desktopDivider.Width - 1) / 2));
        Canvas.SetTop(_desktopDivider, lineTop);
        x += DesktopGap;
        Canvas.SetLeft(_showDesktop, x);
        Canvas.SetTop(_showDesktop, RestTop + ((RestBarHeight - StartWidth) / 2));
    }
}
