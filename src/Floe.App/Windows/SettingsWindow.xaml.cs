using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.Chromatic;
using Floe.App.Effects.MetalRim;
using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Models;
using Floe.Core.Services;

namespace Floe.App.Windows;

public partial class SettingsWindow : Window
{
    private readonly List<(Border Row, Grid Shell, int Index)> _rows = new();

    private bool _closing;

    public SettingsWindow()
    {
        InitializeComponent();
        Title = Product.Name + " " + Loc.T("Ayarları");
        // the CP77 profile hides the glass themes' looks; the glass profile offers the CP77 looks and desktop scenes too
        if (Product.Cp77)
        {
            // the plugins are the glass themes' web looks; the cyber theme plays its own strips
            VisualizerLookPlugin.Visibility = Visibility.Collapsed;
            PluginOptions.Visibility = Visibility.Collapsed;
            foreach (var replaced in new UIElement[] { DockColorToggle, DockColorPicker })
            {
                replaced.Visibility = Visibility.Collapsed;
            }

            TabLook.Content = "Stüdyo";
            ClickSoundToggle.Content = "Tıklama sesi";
            // the particle sleep belongs to the glass dock
            DerezzStyleTitle.Visibility = Visibility.Collapsed;
            DerezzStyleRow.Visibility = Visibility.Collapsed;
            VisualizerLookHologram.Visibility = Visibility.Collapsed;
            VisualizerLookStardust.Visibility = Visibility.Collapsed;
            VisualizerLookDustWave.Visibility = Visibility.Collapsed;
            VisualizerLookDustMilk.Visibility = Visibility.Collapsed;
            VisualizerLookFireflies.Visibility = Visibility.Collapsed;
            VisualizerLookFerrofluid.Visibility = Visibility.Collapsed;
            // the Cyber themes bring their own colours, surface and click, so these would do nothing here
            foreach (var unused in new UIElement[]
            {
                EffectTitle, EffectRow, ColorModeTitle, ColorModeRow, PaletteList, ClickScreenToggle, ClickPaintToggle,
                ClickPaletteTitle, ClickPaletteRow,
                SurfaceTitle, SurfaceRow, RimTitle, RimRow, BulgeTitle, BulgeRow, IntroTitle, IntroRow, DerezzCellTitle, DerezzCellRow,
            })
            {
                unused.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            FilmGrainGap.Visibility = Visibility.Collapsed;
            // the glass sound is gone; the CP77 click keeps its own sound
            ClickSoundToggle.Visibility = Visibility.Collapsed;
            FilmGrainToggle.Visibility = Visibility.Collapsed;
        }
        if (Product.Br) DressBr();
        ApplyChrome();
        GlassSettings.Changed += ApplyChromeOnUi;
        Closed += (_, _) => GlassSettings.Changed -= ApplyChromeOnUi;

        // the caller positions the window right after Show()/UpdateLayout(); keep it transparent
        // until the first dispatcher pass so it never flashes at the default position
        Opacity = 0;
        Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Opacity = 1);
        // a click anywhere else closes it, like a popover
        Deactivated += (_, _) =>
        {
            if (!_closing) Close();
        };
        Closing += (_, _) => _closing = true;

        BuildPaletteRows();
        InitializeWeatherCity();
        LanguageAuto.IsChecked = GlassSettings.Language == AppLanguage.Auto;
        LanguageTurkish.IsChecked = GlassSettings.Language == AppLanguage.Turkish;
        LanguageEnglish.IsChecked = GlassSettings.Language == AppLanguage.English;
        foreach (var (toggle, language) in new[] { (LanguageAuto, AppLanguage.Auto), (LanguageTurkish, AppLanguage.Turkish), (LanguageEnglish, AppLanguage.English) })
        {
            toggle.Checked += (_, _) =>
            {
                GlassSettings.SetLanguage(language);
                Loc.Apply(this);
            };
        }

        Loaded += (_, _) => Loc.Apply(this);
        ClickEffectToggle.IsChecked = AuraSettings.ClickEffect;
        ClickEffectToggle.Checked += (_, _) => AuraSettings.SetClickEffect(true);
        ClickEffectToggle.Unchecked += (_, _) => AuraSettings.SetClickEffect(false);
        ClickScreenToggle.IsChecked = AuraSettings.ClickScreen;
        ClickScreenToggle.Checked += (_, _) => AuraSettings.SetClickScreen(true);
        ClickScreenToggle.Unchecked += (_, _) => AuraSettings.SetClickScreen(false);
        ClickPaintToggle.IsChecked = AuraSettings.ClickPaint;
        ClickPaintToggle.Checked += (_, _) => AuraSettings.SetClickPaint(true);
        ClickPaintToggle.Unchecked += (_, _) => AuraSettings.SetClickPaint(false);
        ClickSoundToggle.IsChecked = AuraSettings.ClickSound;
        ClickSoundToggle.Checked += (_, _) =>
        {
            AuraSettings.SetClickSound(true);
            ClickSound.Play(AuraSettings.ClickTone);
        };
        ClickSoundToggle.Unchecked += (_, _) => AuraSettings.SetClickSound(false);
        ClickRainbow.IsChecked = AuraSettings.ClickPalette == ClickPalette.Rainbow;
        ClickClear.IsChecked = AuraSettings.ClickPalette == ClickPalette.Clear;
        ClickIcon.IsChecked = AuraSettings.ClickPalette == ClickPalette.Icon;
        ClickRainbow.Checked += (_, _) => AuraSettings.SetClickPalette(ClickPalette.Rainbow);
        ClickClear.Checked += (_, _) => AuraSettings.SetClickPalette(ClickPalette.Clear);
        ClickIcon.Checked += (_, _) => AuraSettings.SetClickPalette(ClickPalette.Icon);
        // the colour shapes the glass drop, the speed any click (CP77: its sound shows the panel too). The LED screen,
        // the oil paint and the colour change the glass drop itself, so they need it on and picked over the CP77 clicks.
        void ShowClickOptions()
        {
            var click = ClickEffectToggle.IsChecked == true;
            var drop = click && !Product.Cp77 && !AuraSettings.GlassCyberClick;
            ClickOptions.Visibility = click || (ClickSoundToggle.IsChecked == true && Product.Cp77) ? Visibility.Visible : Visibility.Collapsed;
            SetLive(drop, ClickScreenToggle, ClickPaintToggle, ClickPaletteTitle, ClickPaletteRow);
            SetLive(click, ClickSpeedTitle, ClickSpeedRow);
        }

        foreach (var toggle in new[] { ClickEffectToggle, ClickSoundToggle })
        {
            toggle.Checked += (_, _) => ShowClickOptions();
            toggle.Unchecked += (_, _) => ShowClickOptions();
        }

        BuildClickStyles(ShowClickOptions);
        ShowClickOptions();
        ClickSpeedSlider.Value = AuraSettings.ClickSpeed;
        ClickSpeedValue.Text = AuraSettings.ClickSpeed.ToString("0.0") + "x";
        ClickSpeedSlider.ValueChanged += (_, e) =>
        {
            AuraSettings.SetClickSpeed(e.NewValue);
            ClickSpeedValue.Text = AuraSettings.ClickSpeed.ToString("0.0") + "x";
        };

        EffectGlow.IsChecked = AuraSettings.Effect == AuraEffect.Glow;
        EffectBurst.IsChecked = AuraSettings.Effect == AuraEffect.Burst;
        EffectGlow.Checked += (_, _) => AuraSettings.SetEffect(AuraEffect.Glow);
        EffectBurst.Checked += (_, _) => AuraSettings.SetEffect(AuraEffect.Burst);
        EffectNeon.IsChecked = AuraSettings.Effect == AuraEffect.Neon;
        EffectGlass.IsChecked = AuraSettings.Effect == AuraEffect.Glass;
        EffectNeon.Checked += (_, _) => AuraSettings.SetEffect(AuraEffect.Neon);
        EffectGlass.Checked += (_, _) => AuraSettings.SetEffect(AuraEffect.Glass);
        EffectAurora.IsChecked = AuraSettings.Effect == AuraEffect.Aurora;
        EffectAurora.Checked += (_, _) => AuraSettings.SetEffect(AuraEffect.Aurora);
        foreach (var (button, effect) in new[]
        {
            (EffectRain, AuraEffect.Rain), (EffectLightCycle, AuraEffect.LightCycle), (EffectWraith, AuraEffect.Wraith), (EffectEsper, AuraEffect.Esper), (EffectMultiverse, AuraEffect.Multiverse),
            (EffectWarmMass, AuraEffect.WarmMass), (EffectLightLayers, AuraEffect.LightLayers),
        })
        {
            button.IsChecked = AuraSettings.Effect == effect;
            button.Checked += (_, _) => AuraSettings.SetEffect(effect);
        }

        foreach (var (button, smoke) in new[] { (WraithWind, SmokeStyle.Wind), (WraithRing, SmokeStyle.Ring), (WraithEye, SmokeStyle.Eye) })
        {
            button.IsChecked = AuraSettings.WraithSmoke == smoke;
            button.Checked += (_, _) => AuraSettings.SetWraithSmoke(smoke);
        }

        IntensitySlider.Value = AuraSettings.SpectralIntensity;
        IntensityValue.Text = AuraSettings.SpectralIntensity.ToString("0.0");
        IntensitySlider.ValueChanged += (_, e) =>
        {
            AuraSettings.SetSpectralIntensity(e.NewValue);
            IntensityValue.Text = AuraSettings.SpectralIntensity.ToString("0.0");
        };

        ModePalette.IsChecked = AuraSettings.Mode == AuraColorMode.Palette;
        ModeIcon.IsChecked = AuraSettings.Mode == AuraColorMode.Icon;
        ModePalette.Checked += (_, _) => AuraSettings.SetMode(AuraColorMode.Palette);
        ModeIcon.Checked += (_, _) => AuraSettings.SetMode(AuraColorMode.Icon);

        AuraSettings.Changed += RefreshRows;
        Closed += (_, _) => AuraSettings.Changed -= RefreshRows;

        BuildGlassControls();
        BuildPerformanceControls();
        BuildKeysControls();
        BuildVoiceControls();
        BuildDockControls();
        BuildTabs();
        PageScroller.ScrollChanged += OnPageScrolled;
        RefreshRows();
        AttachChromatic();
        _chromaticCyber = GlassSettings.Cyber; // the faces above are built for the theme this window opens in
        Loaded += (_, _) => _chromatic?.Start();
        Closed += (_, _) => _chromatic?.Dispose();

        // never taller than the screen: the pages scroll inside what is left under the tabs
        Loaded += (_, _) =>
        {
            var work = GetWorkArea(this);
            PageScroller.MaxHeight = Math.Max(200, work.Height - 24 - (ActualHeight - PageScroller.ActualHeight));
            PlayOpen();
        };

        // the window sits above the dock: keep its bottom edge put when a page changes its height
        SizeChanged += (_, e) =>
        {
            if (IsLoaded && e.HeightChanged && e.PreviousSize.Height > 0)
            {
                var work = GetWorkArea(this);
                Top = Math.Clamp(Top - (e.NewSize.Height - e.PreviousSize.Height),
                    work.Top, Math.Max(work.Top, work.Bottom - ActualHeight));
                Left = Math.Clamp(Left, work.Left, Math.Max(work.Left, work.Right - ActualWidth));
            }
        };

        // Esc closes the panel, like any popover
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    private static int _lastTab;

    // the panel settles in instead of snapping onto the screen
    private void PlayOpen()
    {
        if (!SystemParameters.ClientAreaAnimation || Content is not FrameworkElement root) return;
        var lift = new TranslateTransform(0, 7);
        root.RenderTransform = lift;
        root.Opacity = 0;
        root.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(7, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private ChromaticAnimator? _chromatic;
    private readonly List<(Border Rim, Func<bool> Strong)> _metalRims = new();
    private readonly List<Border> _chromaticFaces = new();
    // the theme the faces were last built for; the constructor builds them for the theme it opens in
    private bool _chromaticCyber;

    private static readonly bool NoMetal =
        (Environment.GetEnvironmentVariable("FLOE_NOFX") ?? "").Contains("metal");

    private void ApplyChromeOnUi() => Dispatcher.BeginInvoke(ApplyChrome);

    // the Blade Runner dock's settings: a square slab of black with faint screen pixels and an amber foot, the title in Michroma
    private void DressBr()
    {
        SettingsPanel.CornerRadius = 0;
        SettingsPanel.ReadingShade = 0.96;
        SettingsTitle.FontFamily = CyberLook.Title;
        SettingsTitle.FontSize = 13;
        SettingsTitle.FontWeight = FontWeights.Normal;
        SettingsTitle.Foreground = new SolidColorBrush(CyberLook.Current.Accent);
        // no dust here, which is hard to read over: only the dock's faint scanlines and a pale phosphor grille, a screen's pixels
        SettingsPanel.Children.Add(new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Fill = DockWindow.BrScanBrush() });
        var grille = new DrawingGroup();
        for (int i = 0; i < 3; i++)
        {
            var tint = i == 0 ? Color.FromArgb(0x0C, 0xFF, 0x30, 0x30) : i == 1 ? Color.FromArgb(0x0C, 0x30, 0xFF, 0x30) : Color.FromArgb(0x0C, 0x30, 0x60, 0xFF);
            grille.Children.Add(new GeometryDrawing(new SolidColorBrush(tint), null, new RectangleGeometry(new Rect(i, 0, 1, 3))));
        }

        var grilleBrush = new DrawingBrush(grille) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 3, 3), ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 3, 3) };
        grilleBrush.Freeze();
        SettingsPanel.Children.Add(new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Fill = grilleBrush });

        SettingsPanel.Children.Add(new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Fill = new SolidColorBrush(CyberLook.Current.Accent) });
    }

    // the toggles' colour and corners follow the theme, the cyber themes' hard yellow included
    private void ApplyChrome()
    {
        bool cyber = GlassSettings.Cyber;
        var accent = cyber
            ? (Product.Br ? CyberLook.Current.Accent : CyberLook.Current.Strip)
            : Color.FromRgb(0x5B, 0xC8, 0xFF);
        Resources["FloeAccent"] = new SolidColorBrush(accent);
        Resources["FloeAccentDim"] = new SolidColorBrush(Color.FromArgb(0x3D, accent.R, accent.G, accent.B));
        Resources["FloeAccentEdge"] = new SolidColorBrush(Color.FromArgb(0x8A, accent.R, accent.G, accent.B));
        Resources["FloeCorner"] = new CornerRadius(cyber ? 0 : 10);
        Resources["FloeFocusCorner"] = new CornerRadius(cyber ? 3 : 10);
        // the light cap over the glass faces; the cyber plates are flat and square, so it goes clear there
        Resources["FloeSheenBrush"] = cyber ? Brushes.Transparent : SheenBrush();
        var onAccent = cyber
            ? CyberLook.InkOn(accent)
            : (accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114) > 175
                ? Color.FromRgb(0x10, 0x14, 0x1B)
                : Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF);
        Resources["FloeOnAccent"] = new SolidColorBrush(onAccent);
        CloseButton.Foreground = (Brush)Resources["FloeOnAccent"];
        WeatherCityFind.Foreground = CloseButton.Foreground;
        PluginFolderButton.Foreground = CloseButton.Foreground;
        if (_studioReset is not null) _studioReset.Foreground = CloseButton.Foreground;
        RefreshChromatic();
        TintChromaticFaces();
        // the palette cards read their tone from FloeAccent, so they repaint with the new theme
        RefreshRows();
    }

    /// <summary>
    /// The light cap the glass faces wear: bright at the top, clear at the middle, a soft shade at the foot.
    /// Built fresh for each theme change, so the cyber plates can take it away and the glass themes bring it back.
    /// </summary>
    private static LinearGradientBrush SheenBrush()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.4));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0x00, 0x00, 0x00), 1.0));
        return brush;
    }

    // the shader faces wear the theme's accent, as the plain faces do; they were left Cam's blue in every theme
    private void TintChromaticFaces()
    {
        if (Resources["FloeAccent"] is not SolidColorBrush accent) return;
        foreach (var face in _chromaticFaces)
        {
            if (face.Effect is ChromaticEffect effect) effect.Tint = accent.Color;
        }
    }

    /// <summary>
    /// The shader faces belong to the glass themes; the cyber themes draw flat plates instead. A theme change while
    /// the window is open takes the faces off and stops their clock, or builds them again in the glass themes.
    /// </summary>
    private void RefreshChromatic()
    {
        bool cyber = GlassSettings.Cyber;
        if (cyber == _chromaticCyber) return;
        _chromaticCyber = cyber;
        if (cyber)
        {
            DetachChromatic();
            return;
        }

        AttachChromatic();
    }

    private void DetachChromatic()
    {
        foreach (var face in _chromaticFaces) face.Effect = null;
        _chromaticFaces.Clear();
        foreach (var (rim, _) in _metalRims) rim.Effect = null;
        _metalRims.Clear();
        _chromatic?.Dispose();
        _chromatic = null;
    }

    /// <summary>
    /// Puts the chromatic material on the selected toggles and the close button only:
    /// unchecked toggles keep the plain glass face. The same clock also runs the metal
    /// rims around every option (quiet until selected), which stop with the window.
    /// </summary>
    private void AttachChromatic()
    {
        if (GlassSettings.Cyber) return; // flat plates, no shader faces

        if (Content is not DependencyObject root)
        {
            return;
        }

        var faces = ChromaticEffect.IsAvailable && RenderCapability.IsPixelShaderVersionSupported(2, 0);
        var rims = !NoMetal && RenderCapability.IsPixelShaderVersionSupported(3, 0);
        if (!faces && !rims)
        {
            return;
        }

        _chromatic = new ChromaticAnimator();
        var used = false;
        foreach (var toggle in FindVisualChildren<RadioButton>(root))
        {
            // the chromatic face is the only shader here: the metal rim drifted off its border at
            // this panel's DPI (a rainbow square around the controls), the XAML edge light does the job
            used |= faces && AttachChromaticFace(toggle, () => toggle.IsChecked == true);
            // a new selection still settles while idle motion is off
            toggle.Checked -= OnToggleChecked;
            toggle.Checked += OnToggleChecked;
        }
        used |= faces && AttachChromaticFace(CloseButton, () => true);

        if (!used)
        {
            _chromatic.Dispose();
            _chromatic = null;
            return;
        }

        // a theme change while the window is open builds a fresh clock; the constructor's Loaded hook is past
        if (IsLoaded) _chromatic.Start();
    }

    private void OnToggleChecked(object sender, RoutedEventArgs e) => _chromatic?.Wake();

    private bool AttachChromaticFace(Control control, Func<bool> active)
    {
        control.ApplyTemplate();
        if (control.Template?.FindName("Chroma", control) is Border face)
        {
            _chromatic?.Add(face, control, active);
            _chromaticFaces.Add(face);
            if (face.Effect is ChromaticEffect effect && Resources["FloeAccent"] is SolidColorBrush accent) effect.Tint = accent.Color;
            return true;
        }

        return false;
    }

    private bool AttachMetalRim(Control control, Func<bool> strong)
    {
        control.ApplyTemplate();
        if (control.Template?.FindName("Rim", control) is Border rim && _chromatic?.AddRim(rim, strong) == true)
        {
            _metalRims.Add((rim, strong));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Diagnostic only: RenderTargetBitmap is software-only and skips ps_3_0, so the
    /// --rendersettings PNG gets its rims composited from the WARP renderer.
    /// </summary>
    internal void DrawMetalRims(DrawingContext context, Visual root)
    {
        foreach (var (rim, _) in _metalRims)
        {
            if (!rim.IsVisible || rim.ActualWidth < 1 || rim.ActualHeight < 1
                || rim.Effect is not MetalRimEffect live)
            {
                continue;
            }

            var rect = rim.TransformToAncestor(root).TransformBounds(new Rect(rim.RenderSize));
            var effect = MetalRimEffect.ApplyPreset("chromatic", true);
            effect.Thickness = live.Thickness;
            effect.Strength = live.Strength;
            effect.GlowGain = live.GlowGain;
            effect.CornerRadius = live.CornerRadius;
            effect.Size = rect.Size;
            effect.Time = 4;
            using var renderer = new MetalRimPreview.OffscreenRenderer(
                (int)Math.Ceiling(rect.Width), (int)Math.Ceiling(rect.Height));
            var bitmap = renderer.Render(effect);
            context.DrawImage(bitmap, new Rect(
                rect.X - MetalRimEffect.GlowPadding, rect.Y - MetalRimEffect.GlowPadding,
                bitmap.PixelWidth, bitmap.PixelHeight));
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                yield return match;
            }
            foreach (var nested in FindVisualChildren<T>(child))
            {
                yield return nested;
            }
        }
    }

    internal static Rect GetWorkArea(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!ScreenInput.TryGetMonitorInfo(ScreenInput.GetMonitorForWindow(hwnd), out var monitor))
        {
            return SystemParameters.WorkArea;
        }

        var dpi = VisualTreeHelper.GetDpi(window);
        var work = monitor.Work;
        return new Rect(work.Left / dpi.DpiScaleX, work.Top / dpi.DpiScaleY,
            (work.Right - work.Left) / dpi.DpiScaleX, (work.Bottom - work.Top) / dpi.DpiScaleY);
    }

    private readonly List<RadioButton> _tabSegments = new();
    private double _lensWidth;
    private bool _lensFirst = true;
    private bool _lensRetry;

    private void BuildTabs()
    {
        var tabs = new[] { TabLook, TabIcons, TabVisualizer, TabDesktop, TabDock, TabGeneral };
        var pages = new FrameworkElement[] { LookPage, IconsPage, VisualizerPage, DesktopPage, DockPage, GeneralPage };

        // the profile hides the tabs the other one owns; the bar drops them and narrows its segments to match,
        // so a hidden tab never leaves a hole where it used to sit
        _tabSegments.Clear();
        foreach (var tab in tabs)
        {
            if (tab.Visibility == Visibility.Collapsed) TabSegments.Children.Remove(tab);
            else _tabSegments.Add(tab);
        }

        TabSegments.Columns = Math.Max(1, _tabSegments.Count);

        foreach (var page in pages)
        {
            page.RenderTransform = new TranslateTransform();
            page.Opacity = 0;
        }

        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            var tab = tabs[i];
            tab.Checked += (_, _) =>
            {
                var previous = _lastTab;
                _lastTab = index;
                ShowPage(pages, previous, index);
                // the lens slides under the tab that was taken, where the bar still holds it
                var segment = _tabSegments.IndexOf(tab);
                if (segment >= 0) PlaceLens(segment, animate: true);
            };
        }

        var opened = tabs[Math.Clamp(_lastTab, 0, tabs.Length - 1)];
        opened.IsChecked = true;
        // the constructor has no layout yet; the loaded panel measures the segments and places the lens for real
        PlaceLens(Math.Max(0, _tabSegments.IndexOf(opened)), animate: false);
        Loaded += (_, _) => PlaceLens(Math.Max(0, _tabSegments.IndexOf(opened)), animate: false);
    }

    /// <summary>
    /// Puts the lens under one segment of the tab bar. The first placement is simply there; afterwards the lens
    /// travels and stretches to the new segment's width, like a pane of glass being dragged across the bar.
    /// </summary>
    private void PlaceLens(int index, bool animate)
    {
        if (index < 0 || index >= TabSegments.Children.Count || TabSegments.Children[index] is not FrameworkElement segment)
        {
            return;
        }

        // the constructor places the lens before the bar has been measured: wait for the layout pass once
        if (segment.ActualWidth < 0.5)
        {
            if (_lensRetry) return;
            _lensRetry = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _lensRetry = false;
                PlaceLens(_lensTabIndex, animate: false);
            }));
            _lensTabIndex = index;
            return;
        }

        _lensTabIndex = index;

        // a window that opens already showed which tab is on: nothing to slide from
        if (_lensFirst || !SystemParameters.ClientAreaAnimation) animate = false;

        var offset = segment.TranslatePoint(new Point(0, 0), TabSegments);
        var width = segment.ActualWidth;

        if (!animate)
        {
            TabLensShift.BeginAnimation(TranslateTransform.XProperty, null);
            TabLensShift.X = offset.X;
            TabLens.BeginAnimation(FrameworkElement.WidthProperty, null);
            TabLens.Width = width;
        }
        else
        {
            var duration = TimeSpan.FromMilliseconds(280);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TabLensShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offset.X, duration) { EasingFunction = ease });
            // the lens is wider than both segments in the middle of the way: it pulls itself across
            var stub = _lensWidth;
            var stretch = Math.Max(stub, width) * 1.15 + 6;
            var grow = new DoubleAnimationUsingKeyFrames { Duration = duration };
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(stub, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(stretch, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(112))) { EasingFunction = ease });
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(width, KeyTime.FromTimeSpan(duration)) { EasingFunction = ease });
            TabLens.BeginAnimation(FrameworkElement.WidthProperty, grow);
        }

        _lensWidth = width;
        _lensFirst = false;
    }

    private int _lensTabIndex;

    private bool _firstPage = true;

    // the hairline on the right shows how much of the page is in view and where
    private bool _scrollHintShown;

    private void OnPageScrolled(object sender, ScrollChangedEventArgs e)
    {
        var scrollable = PageScroller.ScrollableHeight;
        var show = scrollable > 0.5;
        if (show != _scrollHintShown)
        {
            _scrollHintShown = show;
            ScrollHint.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 0.35 : 0, TimeSpan.FromMilliseconds(show ? 180 : 260)));
        }

        if (!show) return;
        var track = PageScroller.ViewportHeight;
        var thumb = Math.Max(26, track * Math.Clamp(PageScroller.ViewportHeight / Math.Max(1, PageScroller.ExtentHeight), 0, 1));
        ScrollHint.Height = thumb;
        ScrollHintShift.Y = (PageScroller.VerticalOffset / scrollable) * Math.Max(0, track - thumb);
    }

    /// <summary>Swaps the page and plays a short fade with a slide from the direction the tabs moved.</summary>
    private void ShowPage(FrameworkElement[] pages, int previous, int index)
    {
        for (var k = 0; k < pages.Length; k++)
        {
            if (k != index) pages[k].Visibility = Visibility.Collapsed;
        }

        var page = pages[index];
        page.Visibility = Visibility.Visible;
        PageScroller.ScrollToTop();

        var slide = (TranslateTransform)page.RenderTransform;
        slide.BeginAnimation(TranslateTransform.XProperty, null);
        page.BeginAnimation(OpacityProperty, null);

        // the page the window opened on is simply there; only a change plays
        if (_firstPage)
        {
            _firstPage = false;
            slide.X = 0;
            page.Opacity = 1;
            return;
        }

        var direction = index == previous ? 0 : index > previous ? 1 : -1;
        slide.X = 9 * direction;
        page.Opacity = 0;
        page.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        slide.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(9 * direction, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private readonly List<(System.Windows.Controls.Primitives.ToggleButton Toggle, VisualizerStyle Look)> _lookToggles = new();

    // what each look's button said before the taskbar note took its place
    private readonly Dictionary<System.Windows.Controls.Primitives.ToggleButton, bool> _lookShown = new();

    /// <summary>
    /// A choice that depends on another one that is off: it stays readable where it is, but dims and takes no
    /// clicks, so it never looks like it took. The styles draw no disabled state of their own, hence the opacity.
    /// </summary>
    private static void SetLive(bool live, params UIElement[] parts)
    {
        foreach (var part in parts)
        {
            part.IsEnabled = live;
            part.Opacity = live ? 1 : 0.4;
        }
    }

    /// <summary>
    /// The click's style under its switch, shown while the click is on: the CP77 profile picks among its five clicks,
    /// the glass profile among its glass drop and the same five. <paramref name="changed"/> runs after each pick.
    /// </summary>
    private void BuildClickStyles(Action changed)
    {
        ClickEffectToggle.Content = "Tıklama efekti";
        if (ClickEffectToggle.Parent is not Panel clickParent) return;

        var row = new WrapPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = AuraSettings.ClickEffect ? Visibility.Visible : Visibility.Collapsed,
        };

        RadioButton Add(string label, bool picked, Action pick)
        {
            var option = new RadioButton
            {
                GroupName = "ClickStyle",
                Style = (Style)FindResource("ModeToggle"),
                Content = label,
                IsChecked = picked,
            };
            option.Checked += (_, _) =>
            {
                pick();
                changed();
            };
            row.Children.Add(option);
            return option;
        }

        var cyber = Product.Cp77;
        if (!cyber)
        {
            _ownClick = Add("Cam damla", !AuraSettings.GlassCyberClick, () => AuraSettings.SetGlassCyberClick(false));
            NameOwnClick();
        }

        var styles = new (CyberClickStyle Style, string Label)[]
        {
            (CyberClickStyle.Degauss, "Degauss"),
            (CyberClickStyle.Halation, "Parlama"),
            (CyberClickStyle.Glitch, "Relic glitch"),
            (CyberClickStyle.Datamosh, "Sütun akması"),
            (CyberClickStyle.BitCrush, "Bit crush"),
            (CyberClickStyle.Hex, "Hex dökümü"),
            (CyberClickStyle.Blackwall, "Blackwall"),
        };
        foreach (var (style, label) in styles)
        {
            if (style is CyberClickStyle.Degauss or CyberClickStyle.Halation && !Product.Br) continue;
            Add(label, (cyber || AuraSettings.GlassCyberClick) && AuraSettings.CyberClick == style, () =>
            {
                AuraSettings.SetCyberClick(style);
                if (!cyber) AuraSettings.SetGlassCyberClick(true);
            });
        }

        clickParent.Children.Insert(clickParent.Children.IndexOf(ClickEffectToggle) + 1, row);
        ClickEffectToggle.Checked += (_, _) => row.Visibility = Visibility.Visible;
        ClickEffectToggle.Unchecked += (_, _) => row.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// On the taskbar a look that does not fit the 48 DIP bar is not played, so it leaves the list there and comes
    /// back on the dock. Looks the profile never offers stay hidden either way.
    /// </summary>
    private void MarkTaskbarLooks()
    {
        var on = DockSettings.TaskbarOn;
        foreach (var (toggle, look) in _lookToggles)
        {
            if (!_lookShown.ContainsKey(toggle)) _lookShown[toggle] = toggle.Visibility == Visibility.Visible;
            var fits = !on || VisualizerWindow.FitsTaskbar(look);
            toggle.Visibility = fits && _lookShown[toggle] ? Visibility.Visible : Visibility.Collapsed;
        }

        // the taskbar layouts only exist on the bottom edge
        SetLive(DockSettings.Edge == DockEdge.Bottom, TaskbarTitle, TaskbarRow);
    }

    private void BuildDockControls()
    {
        EdgeBottom.IsChecked = DockSettings.Edge == DockEdge.Bottom;
        EdgeTop.IsChecked = DockSettings.Edge == DockEdge.Top;
        EdgeLeft.IsChecked = DockSettings.Edge == DockEdge.Left;
        EdgeRight.IsChecked = DockSettings.Edge == DockEdge.Right;
        // the taskbar only exists on the bottom edge, so the looks it cannot play are marked again
        EdgeBottom.Checked += (_, _) => { DockSettings.SetEdge(DockEdge.Bottom); MarkTaskbarLooks(); };
        EdgeTop.Checked += (_, _) => { DockSettings.SetEdge(DockEdge.Top); MarkTaskbarLooks(); };
        EdgeLeft.Checked += (_, _) => { DockSettings.SetEdge(DockEdge.Left); MarkTaskbarLooks(); };
        EdgeRight.Checked += (_, _) => { DockSettings.SetEdge(DockEdge.Right); MarkTaskbarLooks(); };
        TaskbarOff.IsChecked = DockSettings.Taskbar == TaskbarLayout.Off;
        TaskbarStrip.IsChecked = DockSettings.Taskbar == TaskbarLayout.Strip;
        TaskbarCrown.IsChecked = DockSettings.Taskbar == TaskbarLayout.Crown;
        TaskbarOff.Checked += (_, _) => { DockSettings.SetTaskbar(TaskbarLayout.Off); MarkTaskbarLooks(); };
        TaskbarStrip.Checked += (_, _) => { DockSettings.SetTaskbar(TaskbarLayout.Strip); MarkTaskbarLooks(); };
        TaskbarCrown.Checked += (_, _) => { DockSettings.SetTaskbar(TaskbarLayout.Crown); MarkTaskbarLooks(); };

        DockScaleSlider.Value = DockSettings.Scale;
        DockScaleValue.Text = $"{DockSettings.Scale * 100:0}%";
        DockScaleSlider.ValueChanged += (_, e) =>
        {
            DockSettings.SetScale(e.NewValue);
            DockScaleValue.Text = $"{DockSettings.Scale * 100:0}%";
        };

        void ShowFrost() => FrostRow.Visibility =
            GlassSettings.Surface == DockSurface.Classic && !GlassSettings.Cyber ? Visibility.Visible : Visibility.Collapsed;
        ShowFrost();
        GlassSettings.Changed += ShowFrost;
        Closed += (_, _) => GlassSettings.Changed -= ShowFrost;
        FrostSlider.Value = GlassSettings.Frost;
        FrostValue.Text = $"{GlassSettings.Frost:0.#}";
        FrostSlider.ValueChanged += (_, e) =>
        {
            GlassSettings.SetFrost(e.NewValue);
            FrostValue.Text = $"{GlassSettings.Frost:0.#}";
        };

        foreach (var (toggle, light) in new[]
        {
            (DockLightOff, Effects.Gpu.DockLight.Off),
            (DockLightLiquid, Effects.Gpu.DockLight.Liquid),
            (DockLightMasses, Effects.Gpu.DockLight.Masses),
            (DockLightFluted, Effects.Gpu.DockLight.Fluted),
            (DockLightNeon, Effects.Gpu.DockLight.Neon),
            (DockLightTube, Effects.Gpu.DockLight.Tube),
            (DockLightDunes, Effects.Gpu.DockLight.Dunes),
            (DockLightRoom, Effects.Gpu.DockLight.Room),
            (DockLightWires, Effects.Gpu.DockLight.Wires),
            (DockLightShadows, Effects.Gpu.DockLight.Shadows),
            (DockLightLayers, Effects.Gpu.DockLight.Layers),
            (DockLightEmbers, Effects.Gpu.DockLight.Embers),
            (DockLightBlinds, Effects.Gpu.DockLight.Blinds),
            (DockLightRim, Effects.Gpu.DockLight.Rim),
        })
        {
            toggle.IsChecked = GlassSettings.DockLight == light;
            toggle.Checked += (_, _) => GlassSettings.SetDockLight(light);
        }

        foreach (var (toggle, tint) in new[]
        {
            (NeonTintFlow, Effects.Gpu.NeonTint.Flow),
            (NeonTintPink, Effects.Gpu.NeonTint.Pink),
            (NeonTintRed, Effects.Gpu.NeonTint.Red),
            (NeonTintAmber, Effects.Gpu.NeonTint.Amber),
            (NeonTintGreen, Effects.Gpu.NeonTint.Green),
            (NeonTintCyan, Effects.Gpu.NeonTint.Cyan),
            (NeonTintBlue, Effects.Gpu.NeonTint.Blue),
            (NeonTintViolet, Effects.Gpu.NeonTint.Violet),
            (NeonTintWhite, Effects.Gpu.NeonTint.White),
        })
        {
            toggle.IsChecked = GlassSettings.NeonTint == tint;
            toggle.Checked += (_, _) => GlassSettings.SetNeonTint(tint);
        }

        foreach (var (toggle, smoke) in new (System.Windows.Controls.RadioButton, SmokeStyle?)[]
        {
            (EdgeSmokeOff, null), (EdgeSmokeWind, SmokeStyle.Wind), (EdgeSmokeRing, SmokeStyle.Ring), (EdgeSmokeEye, SmokeStyle.Eye),
        })
        {
            toggle.IsChecked = AuraSettings.EdgeSmoke == smoke;
            toggle.Checked += (_, _) => AuraSettings.SetEdgeSmoke(smoke);
        }

        // the lights that split white light stand behind one button; it goes back to the one last picked among them
        var prismatic = new[]
        {
            (Toggle: PrismaticPrism, Light: Effects.Gpu.DockLight.Prism),
            (Toggle: PrismaticBounce, Light: Effects.Gpu.DockLight.Bounce),
            (Toggle: PrismaticCrystal, Light: Effects.Gpu.DockLight.Crystal),
            (Toggle: PrismaticCaustic, Light: Effects.Gpu.DockLight.Caustic),
            (Toggle: PrismaticFilm, Light: Effects.Gpu.DockLight.Film),
            (Toggle: PrismaticColumns, Light: Effects.Gpu.DockLight.Columns),
            (Toggle: PrismaticDrops, Light: Effects.Gpu.DockLight.Drops),
        };
        DockLightPrismatic.IsChecked = Effects.Gpu.DockLightScene.Prismatic(GlassSettings.DockLight);
        foreach (var (toggle, light) in prismatic)
        {
            toggle.IsChecked = GlassSettings.DockLight == light;
            toggle.Checked += (_, _) => GlassSettings.SetDockLight(light);
        }

        DockLightPrismatic.Checked += (_, _) =>
        {
            var last = prismatic.FirstOrDefault(p => p.Toggle.IsChecked == true, prismatic[0]);
            last.Toggle.IsChecked = true;
            GlassSettings.SetDockLight(last.Light);
        };

        void ShowNeonTint()
        {
            NeonTintRow.Visibility = GlassSettings.DockLight == Effects.Gpu.DockLight.Tube ? Visibility.Visible : Visibility.Collapsed;
            PrismaticRow.Visibility = Effects.Gpu.DockLightScene.Prismatic(GlassSettings.DockLight) ? Visibility.Visible : Visibility.Collapsed;
        }

        ShowNeonTint();
        GlassSettings.Changed += ShowNeonTint;
        Closed += (_, _) => GlassSettings.Changed -= ShowNeonTint;

        void ShowRain() => RainRow.Visibility = DockLightRow.Visibility = EdgeSmokeRow.Visibility = GlassSettings.Cyber ? Visibility.Collapsed : Visibility.Visible;
        ShowRain();
        GlassSettings.Changed += ShowRain;
        Closed += (_, _) => GlassSettings.Changed -= ShowRain;
        RainSlider.Value = GlassSettings.Rain;
        RainValue.Text = GlassSettings.Rain <= 0 ? "kapalı" : $"{GlassSettings.Rain * 100:0}%";
        RainSlider.ValueChanged += (_, e) =>
        {
            GlassSettings.SetRain(e.NewValue);
            RainValue.Text = GlassSettings.Rain <= 0 ? "kapalı" : $"{GlassSettings.Rain * 100:0}%";
        };

        AiMessagesToggle.IsChecked = DockSettings.AiMessages;
        AiMessagesToggle.Checked += (_, _) => DockSettings.SetAiMessages(true);
        AiMessagesToggle.Unchecked += (_, _) => DockSettings.SetAiMessages(false);
        HideOnFullscreenToggle.IsChecked = DockSettings.HideOnFullscreen;
        HideOnFullscreenToggle.Checked += (_, _) => DockSettings.SetHideOnFullscreen(true);
        HideOnFullscreenToggle.Unchecked += (_, _) => DockSettings.SetHideOnFullscreen(false);
        AutoHideToggle.IsChecked = DockSettings.AutoHide;
        AutoHideToggle.Checked += (_, _) => DockSettings.SetAutoHide(true);
        AutoHideToggle.Unchecked += (_, _) => DockSettings.SetAutoHide(false);
        HideWindowsTaskbarToggle.IsChecked = DockSettings.HideWindowsTaskbar;
        HideWindowsTaskbarToggle.Checked += (_, _) => DockSettings.SetHideWindowsTaskbar(true);
        HideWindowsTaskbarToggle.Unchecked += (_, _) => DockSettings.SetHideWindowsTaskbar(false);
    }

    private void BuildGlassControls()
    {

        RimPlain.IsChecked = GlassSettings.Rim == RimStyle.Plain;
        RimSilver.IsChecked = GlassSettings.Rim == RimStyle.MetalSilver;
        RimGold.IsChecked = GlassSettings.Rim == RimStyle.MetalGold;
        RimChromatic.IsChecked = GlassSettings.Rim == RimStyle.MetalChromatic;

        RimPlain.Checked += (_, _) => GlassSettings.SetRim(RimStyle.Plain);
        RimSilver.Checked += (_, _) => GlassSettings.SetRim(RimStyle.MetalSilver);
        RimGold.Checked += (_, _) => GlassSettings.SetRim(RimStyle.MetalGold);
        RimChromatic.Checked += (_, _) => GlassSettings.SetRim(RimStyle.MetalChromatic);

        VisualizerThemeToggle.IsChecked = GlassSettings.VisualizerThemeColours;
        VisualizerThemeToggle.Checked += (_, _) => GlassSettings.SetVisualizerThemeColours(true);
        VisualizerThemeToggle.Unchecked += (_, _) => GlassSettings.SetVisualizerThemeColours(false);
        VisualizerThemeToggle.Visibility = Floe.Core.Services.Product.Cp77 ? Visibility.Visible : Visibility.Collapsed;
        VisualizerMilkToggle.IsChecked = GlassSettings.VisualizerMilkFlow;
        VisualizerMilkToggle.Checked += (_, _) => GlassSettings.SetVisualizerMilkFlow(true);
        VisualizerMilkToggle.Unchecked += (_, _) => GlassSettings.SetVisualizerMilkFlow(false);
        StrandWallpaperToggle.IsChecked = GlassSettings.StrandWallpaper;
        foreach (var (toggle, angle) in new[] { (StrandAngleAuto, 0), (StrandAngle1, 1), (StrandAngle2, 2), (StrandAngle3, 3), (StrandAngle4, 4) })
        {
            toggle.IsChecked = GlassSettings.StrandWallpaperAngle == angle;
            toggle.Checked += (_, _) =>
            {
                GlassSettings.SetStrandWallpaperAngle(angle);
                SetLive(angle == 0, StrandMotionTitle, StrandMotionRow);
            };
        }

        // the moves only play while the camera picks its own angles
        SetLive(GlassSettings.StrandWallpaperAngle == 0, StrandMotionTitle, StrandMotionRow);
        // the angle and the moves are the strand curtain's; the other scenes keep their own camera
        void ShowStrandRows()
        {
            var strands = GlassSettings.DesktopScene == "Strands" ? Visibility.Visible : Visibility.Collapsed;
            StrandAngleTitle.Visibility = strands;
            StrandAngleRow.Visibility = strands;
            StrandMotionTitle.Visibility = strands;
            StrandMotionRow.Visibility = strands;
        }

        foreach (var (toggle, scene) in new[] { (DesktopSceneStrands, "Strands"), (DesktopSceneBlackwall, "Blackwall"), (DesktopSceneRelic, "Relic") })
        {
            toggle.IsChecked = GlassSettings.DesktopScene == scene;
            toggle.Checked += (_, _) =>
            {
                GlassSettings.SetDesktopScene(scene);
                ShowStrandRows();
            };
        }

        ShowStrandRows();
        foreach (var (toggle, motion) in new[] { (StrandMotionGlide, StrandMotion.Glide), (StrandMotionFocus, StrandMotion.Focus),
            (StrandMotionFlight, StrandMotion.Flight), (StrandMotionDive, StrandMotion.Dive), (StrandMotionFocusFlight, StrandMotion.FocusFlight) })
        {
            toggle.IsChecked = GlassSettings.StrandWallpaperMotion == motion;
            toggle.Checked += (_, _) => GlassSettings.SetStrandWallpaperMotion(motion);
        }

        // with the scene off its choices stay readable but dimmed
        SetLive(GlassSettings.StrandWallpaper, DesktopOptions);
        StrandWallpaperToggle.Checked += (_, _) =>
        {
            GlassSettings.SetStrandWallpaper(true);
            SetLive(true, DesktopOptions);
        };
        StrandWallpaperToggle.Unchecked += (_, _) =>
        {
            GlassSettings.SetStrandWallpaper(false);
            SetLive(false, DesktopOptions);
        };
        SignalEqualizerToggle.IsChecked = GlassSettings.SignalEqualizer;
        SignalEqualizerToggle.Checked += (_, _) => GlassSettings.SetSignalEqualizer(true);
        SignalEqualizerToggle.Unchecked += (_, _) => GlassSettings.SetSignalEqualizer(false);
        GlyphNegativeToggle.IsChecked = GlassSettings.GlyphNegative;
        GlyphNegativeToggle.Checked += (_, _) => GlassSettings.SetGlyphNegative(true);
        GlyphNegativeToggle.Unchecked += (_, _) => GlassSettings.SetGlyphNegative(false);
        FilmGrainToggle.IsChecked = GlassSettings.FilmGrain;
        FilmGrainToggle.Checked += (_, _) => GlassSettings.SetFilmGrain(true);
        FilmGrainToggle.Unchecked += (_, _) => GlassSettings.SetFilmGrain(false);
        ShrinkToggle.IsChecked = GlassSettings.Shrink;
        ShrinkToggle.Checked += (_, _) => GlassSettings.SetShrink(true);
        ShrinkToggle.Unchecked += (_, _) => GlassSettings.SetShrink(false);

        SurfaceClassic.IsChecked = GlassSettings.Surface == DockSurface.Classic;
        SurfaceMica.IsChecked = GlassSettings.Surface == DockSurface.Mica;
        SurfaceFrost.IsChecked = GlassSettings.Surface == DockSurface.Frost;
        SurfaceGraphite.IsChecked = GlassSettings.Surface == DockSurface.Graphite;
        SurfaceFloating.IsChecked = GlassSettings.Surface == DockSurface.Floating;

        SurfaceClassic.Checked += (_, _) => GlassSettings.SetSurface(DockSurface.Classic);
        SurfaceMica.Checked += (_, _) => GlassSettings.SetSurface(DockSurface.Mica);
        SurfaceFrost.Checked += (_, _) => GlassSettings.SetSurface(DockSurface.Frost);
        SurfaceGraphite.Checked += (_, _) => GlassSettings.SetSurface(DockSurface.Graphite);
        SurfaceFloating.Checked += (_, _) => GlassSettings.SetSurface(DockSurface.Floating);

        BulgeSoft.IsChecked = GlassSettings.Bulge == BulgeStyle.Soft;
        BulgePedestal.IsChecked = GlassSettings.Bulge == BulgeStyle.Pedestal;
        BulgeFlat.IsChecked = GlassSettings.Bulge == BulgeStyle.Flat;

        BulgeSoft.Checked += (_, _) => GlassSettings.SetBulge(BulgeStyle.Soft);
        BulgePedestal.Checked += (_, _) => GlassSettings.SetBulge(BulgeStyle.Pedestal);
        BulgeFlat.Checked += (_, _) => GlassSettings.SetBulge(BulgeStyle.Flat);

        VisualizerToggle.IsChecked = GlassSettings.Visualizer;
        // a visualizer that is off has no style or colour to pick
        VisualizerBody.Visibility = GlassSettings.Visualizer ? Visibility.Visible : Visibility.Collapsed;
        VisualizerToggle.Checked += (_, _) =>
        {
            GlassSettings.SetVisualizer(true);
            VisualizerBody.Visibility = Visibility.Visible;
        };
        VisualizerToggle.Unchecked += (_, _) =>
        {
            GlassSettings.SetVisualizer(false);
            VisualizerBody.Visibility = Visibility.Collapsed;
        };

        // Between the glass theme and CP77 the whole settings profile changes, so that switch restarts Floe One.
        foreach (var (button, theme) in new[] { (ThemeNone, DockTheme.None) })
        {
            button.IsChecked = !Product.Cp77 && GlassSettings.Theme == theme;
            button.Checked += (_, _) =>
            {
                if (Product.Cp77)
                {
                    App.SwitchProfile(Floe.Core.Services.Profiles.Cam, theme.ToString());
                    return;
                }

                GlassSettings.SetTheme(theme);
            };
        }

        ThemeCp77.IsChecked = Floe.Core.Services.Profiles.Active == Floe.Core.Services.Profiles.Cyber;
        ThemeCp77.Checked += (_, _) =>
        {
            if (Floe.Core.Services.Profiles.Active != Floe.Core.Services.Profiles.Cyber) App.SwitchProfile(Floe.Core.Services.Profiles.Cyber, null);
        };
        ThemeBr.IsChecked = Product.Br;
        ThemeBr.Checked += (_, _) =>
        {
            if (!Product.Br) App.SwitchProfile(Floe.Core.Services.Profiles.Br, null);
        };

        if (Product.Cp77)
        {
            InitializeStudio();
        }
        else
        {
            InitializeDockColor();
        }

        AutoCycleToggle.IsChecked = GlassSettings.AutoCycle;
        SetLive(GlassSettings.AutoCycle, AutoCycleRow);
        AutoCycleToggle.Checked += (_, _) => { GlassSettings.SetAutoCycle(true); SetLive(true, AutoCycleRow); };
        AutoCycleToggle.Unchecked += (_, _) => { GlassSettings.SetAutoCycle(false); SetLive(false, AutoCycleRow); };
        foreach (var (button, seconds) in new[] { (AutoCycle30, 30), (AutoCycle60, 60), (AutoCycle180, 180), (AutoCycle300, 300) })
        {
            button.IsChecked = GlassSettings.AutoCycleSeconds == seconds;
            button.Checked += (_, _) => GlassSettings.SetAutoCycleSeconds(seconds);
        }

        // the Kiroshi standby HUD belongs to the cyber themes; elsewhere it would show nothing
        if (!GlassSettings.Cyber) IdleShowKiroshi.Visibility = Visibility.Collapsed;
        IdleShowAnimation.IsChecked = GlassSettings.IdleShow == IdleShow.Animation;
        IdleShowKiroshi.IsChecked = GlassSettings.IdleShow == IdleShow.Kiroshi;
        IdleShowOff.IsChecked = GlassSettings.IdleShow == IdleShow.Off;
        IdleShowAnimation.Checked += (_, _) => GlassSettings.SetIdleShow(IdleShow.Animation);
        IdleShowKiroshi.Checked += (_, _) => GlassSettings.SetIdleShow(IdleShow.Kiroshi);
        IdleShowOff.Checked += (_, _) => GlassSettings.SetIdleShow(IdleShow.Off);

        DerezzToggle.IsChecked = AuraSettings.Derezz;
        DerezzToggle.Checked += (_, _) =>
        {
            AuraSettings.SetDerezz(true);
            DerezzSpeedSlider.IsEnabled = true;
            DerezzCellSlider.IsEnabled = true;
            DerezzOptions.Visibility = Visibility.Visible;
        };
        DerezzToggle.Unchecked += (_, _) =>
        {
            AuraSettings.SetDerezz(false);
            DerezzSpeedSlider.IsEnabled = false;
            DerezzCellSlider.IsEnabled = false;
            DerezzOptions.Visibility = Visibility.Collapsed;
        };
        // the sleep's speed and cube size show only while the dock sleeps at all
        DerezzOptions.Visibility = AuraSettings.Derezz ? Visibility.Visible : Visibility.Collapsed;
        DerezzSpeedSlider.IsEnabled = AuraSettings.Derezz;
        DerezzSpeedSlider.Value = AuraSettings.DerezzSpeed;
        DerezzSpeedValue.Text = AuraSettings.DerezzSpeed.ToString("0.0") + "x";
        // Once the slider settles, the dock plays the effect at the new speed.
        var derezzPreview = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        derezzPreview.Tick += (_, _) =>
        {
            derezzPreview.Stop();
            AuraSettings.PreviewDerezz();
        };
        Closed += (_, _) => derezzPreview.Stop();
        DerezzSpeedSlider.ValueChanged += (_, e) =>
        {
            AuraSettings.SetDerezzSpeed(e.NewValue);
            DerezzSpeedValue.Text = AuraSettings.DerezzSpeed.ToString("0.0") + "x";
            derezzPreview.Stop();
            derezzPreview.Start();
        };
        // the cube size is the cube sleep's; the particles and the smoke have no cells
        void ShowDerezzCell() => SetLive(DerezzStyleClassic.IsChecked == true || Product.Cp77, DerezzCellTitle, DerezzCellRow);
        foreach (var (button, style) in new[]
        {
            (DerezzStyleClassic, SleepStyle.Cubes), (DerezzStyleParticles, SleepStyle.Particles),
            (DerezzStyleSmokeWind, SleepStyle.SmokeWind), (DerezzStyleSmokeRing, SleepStyle.SmokeRing), (DerezzStyleSmokeEye, SleepStyle.SmokeEye),
        })
        {
            button.IsChecked = AuraSettings.Sleep == style;
            button.Checked += (_, _) =>
            {
                AuraSettings.SetSleep(style);
                ShowDerezzCell();
                derezzPreview.Stop();
                derezzPreview.Start();
            };
        }
        ShowDerezzCell();
        DerezzCellSlider.IsEnabled = AuraSettings.Derezz;
        DerezzCellSlider.Value = AuraSettings.DerezzCell;
        DerezzCellValue.Text = AuraSettings.DerezzCell.ToString("0") + " px";
        DerezzCellSlider.ValueChanged += (_, e) =>
        {
            AuraSettings.SetDerezzCell(e.NewValue);
            DerezzCellValue.Text = AuraSettings.DerezzCell.ToString("0") + " px";
            derezzPreview.Stop();
            derezzPreview.Start();
        };

        VisualizerLookGlow.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Glow;
        VisualizerLookHologram.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Hologram;
        VisualizerLookGlow.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Glow);
        VisualizerLookHologram.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Hologram);
        VisualizerLookCubes.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Cubes;
        VisualizerLookCubes.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Cubes);
        VisualizerLookStardust.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Stardust;
        VisualizerLookStardust.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Stardust);
        VisualizerLookDustWave.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.DustWave;
        VisualizerLookDustWave.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.DustWave);
        VisualizerLookDustMilk.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.DustMilk;
        VisualizerLookDustMilk.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.DustMilk);
        VisualizerLookFireflies.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Fireflies;
        VisualizerLookFireflies.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Fireflies);
        VisualizerLookFerrofluid.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Ferrofluid;
        VisualizerLookFerrofluid.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Ferrofluid);
        VisualizerLookSilkContour.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.SilkContour;
        VisualizerLookSilkContour.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.SilkContour);
        VisualizerLookPlugin.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Plugin;
        VisualizerLookPlugin.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Plugin);
        BuildPluginChoices();
        PluginFolderButton.Click += (_, _) => VisualizerPlugins.OpenUserFolder();
        VisualizerLookPrism.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Prism;
        VisualizerLookPrism.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Prism);
        VisualizerLookWheat.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Wheat;
        VisualizerLookWheat.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Wheat);
        VisualizerLookRibbon.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Ribbon;
        VisualizerLookRibbon.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Ribbon);
        foreach (var (toggle, look) in new[] { (VisualizerLookSpectrogram, VisualizerStyle.Spectrogram), (VisualizerLookCyberSignal, VisualizerStyle.CyberSignal), (VisualizerLookCyberBlackwall, VisualizerStyle.CyberBlackwall), (VisualizerLookCyberGlyph, VisualizerStyle.CyberGlyph), (VisualizerLookCyberRain, VisualizerStyle.CyberRain), (VisualizerLookCyberSamurai, VisualizerStyle.CyberSamurai),
            (VisualizerLookCyberSandevistan, VisualizerStyle.CyberSandevistan), (VisualizerLookCyberBreach, VisualizerStyle.CyberBreach),
            (VisualizerLookCyberRift, VisualizerStyle.CyberRift),
            (VisualizerLookCyberZiggurat, VisualizerStyle.CyberZiggurat), (VisualizerLookCyberNetdive, VisualizerStyle.CyberNetdive),
            (VisualizerLookCyberRedline, VisualizerStyle.CyberRedline),
            (VisualizerLookCyberJaws, VisualizerStyle.CyberJaws),
            (VisualizerLookCyberArasakaOs, VisualizerStyle.CyberArasakaOs),
            (VisualizerLookCyberApogee, VisualizerStyle.CyberApogee),
            (VisualizerLookCyberCantoDaemon, VisualizerStyle.CyberCantoDaemon), (VisualizerLookCyberNightCity, VisualizerStyle.CyberNightCity),
            (VisualizerLookCyberTraumaTeam, VisualizerStyle.CyberTraumaTeam), (VisualizerLookCyberLiquidChrome, VisualizerStyle.CyberLiquidChrome),
            (VisualizerLookCyberDogtownFlir, VisualizerStyle.CyberDogtownFlir), (VisualizerLookCyberMonowire, VisualizerStyle.CyberMonowire), (VisualizerLookCyberStrands, VisualizerStyle.CyberStrands), (VisualizerLookCyberQuadra, VisualizerStyle.CyberQuadra), (VisualizerLookCyberPhosphor, VisualizerStyle.CyberPhosphor),  (VisualizerLookCyberAirlock, VisualizerStyle.CyberAirlock),
            (VisualizerLookCyberBrHorizon, VisualizerStyle.CyberBrHorizon), (VisualizerLookCyberBrLightBands, VisualizerStyle.CyberBrLightBands), (VisualizerLookCyberBrWarmColumns, VisualizerStyle.CyberBrWarmColumns), (VisualizerLookCyberBrFrostPanels, VisualizerStyle.CyberBrFrostPanels), (VisualizerLookCyberBrLedColumns, VisualizerStyle.CyberBrLedColumns), (VisualizerLookCyberBrBarcode, VisualizerStyle.CyberBrBarcode), (VisualizerLookCyberBrLances, VisualizerStyle.CyberBrLances), (VisualizerLookCyberBrGreenOrbs, VisualizerStyle.CyberBrGreenOrbs), (VisualizerLookCyberBrSmokeColumns, VisualizerStyle.CyberBrSmokeColumns), (VisualizerLookCyberBrScanColumns, VisualizerStyle.CyberBrScanColumns), (VisualizerLookCyberBrSolarFlare, VisualizerStyle.CyberBrSolarFlare) })
        {
            toggle.IsChecked = GlassSettings.VisualizerLook == look;
            toggle.Checked += (_, _) => GlassSettings.SetVisualizerLook(look);
        }

        VisualizerLookClouds.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.Clouds;
        VisualizerLookClouds.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.Clouds);
        VisualizerLookIonStorm.IsChecked = GlassSettings.VisualizerLook == VisualizerStyle.IonStorm;
        VisualizerLookIonStorm.Checked += (_, _) => GlassSettings.SetVisualizerLook(VisualizerStyle.IonStorm);

        _lookToggles.AddRange(new (System.Windows.Controls.Primitives.ToggleButton, VisualizerStyle)[]
        {
            (VisualizerLookGlow, VisualizerStyle.Glow), (VisualizerLookHologram, VisualizerStyle.Hologram), (VisualizerLookCubes, VisualizerStyle.Cubes),
            (VisualizerLookStardust, VisualizerStyle.Stardust), (VisualizerLookDustWave, VisualizerStyle.DustWave), (VisualizerLookDustMilk, VisualizerStyle.DustMilk),
            (VisualizerLookFireflies, VisualizerStyle.Fireflies), (VisualizerLookFerrofluid, VisualizerStyle.Ferrofluid),
            (VisualizerLookSilkContour, VisualizerStyle.SilkContour), (VisualizerLookPrism, VisualizerStyle.Prism),
            (VisualizerLookWheat, VisualizerStyle.Wheat), (VisualizerLookRibbon, VisualizerStyle.Ribbon), (VisualizerLookPlugin, VisualizerStyle.Plugin), (VisualizerLookClouds, VisualizerStyle.Clouds), (VisualizerLookIonStorm, VisualizerStyle.IonStorm),
            (VisualizerLookSpectrogram, VisualizerStyle.Spectrogram), (VisualizerLookCyberSignal, VisualizerStyle.CyberSignal), (VisualizerLookCyberBlackwall, VisualizerStyle.CyberBlackwall),
            (VisualizerLookCyberGlyph, VisualizerStyle.CyberGlyph), (VisualizerLookCyberRain, VisualizerStyle.CyberRain), (VisualizerLookCyberSamurai, VisualizerStyle.CyberSamurai),
            (VisualizerLookCyberSandevistan, VisualizerStyle.CyberSandevistan), (VisualizerLookCyberBreach, VisualizerStyle.CyberBreach),
            (VisualizerLookCyberRift, VisualizerStyle.CyberRift),
            (VisualizerLookCyberZiggurat, VisualizerStyle.CyberZiggurat), (VisualizerLookCyberNetdive, VisualizerStyle.CyberNetdive),
            (VisualizerLookCyberRedline, VisualizerStyle.CyberRedline),
            (VisualizerLookCyberJaws, VisualizerStyle.CyberJaws),
            (VisualizerLookCyberArasakaOs, VisualizerStyle.CyberArasakaOs),
            (VisualizerLookCyberApogee, VisualizerStyle.CyberApogee),
            (VisualizerLookCyberCantoDaemon, VisualizerStyle.CyberCantoDaemon), (VisualizerLookCyberNightCity, VisualizerStyle.CyberNightCity),
            (VisualizerLookCyberTraumaTeam, VisualizerStyle.CyberTraumaTeam), (VisualizerLookCyberLiquidChrome, VisualizerStyle.CyberLiquidChrome),
            (VisualizerLookCyberDogtownFlir, VisualizerStyle.CyberDogtownFlir), (VisualizerLookCyberMonowire, VisualizerStyle.CyberMonowire), (VisualizerLookCyberStrands, VisualizerStyle.CyberStrands), (VisualizerLookCyberQuadra, VisualizerStyle.CyberQuadra), (VisualizerLookCyberPhosphor, VisualizerStyle.CyberPhosphor),  (VisualizerLookCyberAirlock, VisualizerStyle.CyberAirlock),
            (VisualizerLookCyberBrHorizon, VisualizerStyle.CyberBrHorizon), (VisualizerLookCyberBrLightBands, VisualizerStyle.CyberBrLightBands), (VisualizerLookCyberBrWarmColumns, VisualizerStyle.CyberBrWarmColumns), (VisualizerLookCyberBrFrostPanels, VisualizerStyle.CyberBrFrostPanels), (VisualizerLookCyberBrLedColumns, VisualizerStyle.CyberBrLedColumns), (VisualizerLookCyberBrBarcode, VisualizerStyle.CyberBrBarcode), (VisualizerLookCyberBrLances, VisualizerStyle.CyberBrLances), (VisualizerLookCyberBrGreenOrbs, VisualizerStyle.CyberBrGreenOrbs), (VisualizerLookCyberBrSmokeColumns, VisualizerStyle.CyberBrSmokeColumns), (VisualizerLookCyberBrScanColumns, VisualizerStyle.CyberBrScanColumns), (VisualizerLookCyberBrSolarFlare, VisualizerStyle.CyberBrSolarFlare),
        });
        MarkTaskbarLooks();

        // each look shows only what it uses
        void ShowLookOptions()
        {
            SignalEqualizerToggle.Visibility = VisualizerLookCyberSignal.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            GlyphNegativeToggle.Visibility = VisualizerLookCyberGlyph.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            // the effect colour is the glass looks'; the CP77 looks bring their own colours
            var cyberPicked = _lookToggles.Any(t => t.Toggle.IsChecked == true && GlassSettings.IsCyberLook(t.Look));
            // the spectrogram is every profile's: in the glass one it can take the effect colours picked right below
            var spectrogram = VisualizerLookSpectrogram.IsChecked == true;
            LookOptions.Visibility = (cyberPicked && !spectrogram) || Floe.Core.Services.Product.Cp77 ? Visibility.Collapsed : Visibility.Visible;
            VisualizerThemeToggle.Visibility = spectrogram || Floe.Core.Services.Product.Cp77 ? Visibility.Visible : Visibility.Collapsed;
            // the plugin list belongs to the WebGL look, the MilkDrop flow to the Blade Runner looks: each shows with its owner
            if (!Floe.Core.Services.Product.Cp77)
            {
                PluginOptions.Visibility = VisualizerLookPlugin.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            }

            VisualizerMilkToggle.Visibility = _lookToggles.Any(t => t.Toggle.IsChecked == true && t.Look.ToString().StartsWith("CyberBr", StringComparison.Ordinal))
                ? Visibility.Visible : Visibility.Collapsed;
            RefitHeight();
        }

        foreach (var look in new[] { VisualizerLookGlow, VisualizerLookHologram, VisualizerLookCubes, VisualizerLookStardust, VisualizerLookDustWave, VisualizerLookDustMilk, VisualizerLookSilkContour, VisualizerLookPlugin, VisualizerLookClouds, VisualizerLookIonStorm, VisualizerLookPrism, VisualizerLookWheat, VisualizerLookRibbon, VisualizerLookFireflies, VisualizerLookFerrofluid,
            // the cyber looks too: Signal and Glyph each have a toggle that must come and go with them
            VisualizerLookSpectrogram, VisualizerLookCyberSignal, VisualizerLookCyberBlackwall, VisualizerLookCyberGlyph, VisualizerLookCyberRain, VisualizerLookCyberSamurai,
            VisualizerLookCyberSandevistan, VisualizerLookCyberBreach, VisualizerLookCyberRift, VisualizerLookCyberZiggurat, VisualizerLookCyberNetdive, VisualizerLookCyberRedline, VisualizerLookCyberJaws,
            VisualizerLookCyberArasakaOs, VisualizerLookCyberApogee, VisualizerLookCyberCantoDaemon, VisualizerLookCyberNightCity, VisualizerLookCyberTraumaTeam, VisualizerLookCyberLiquidChrome, VisualizerLookCyberDogtownFlir, VisualizerLookCyberMonowire, VisualizerLookCyberStrands, VisualizerLookCyberQuadra, VisualizerLookCyberPhosphor, VisualizerLookCyberAirlock,
            VisualizerLookCyberBrHorizon, VisualizerLookCyberBrLightBands, VisualizerLookCyberBrWarmColumns, VisualizerLookCyberBrFrostPanels, VisualizerLookCyberBrLedColumns, VisualizerLookCyberBrBarcode, VisualizerLookCyberBrLances, VisualizerLookCyberBrGreenOrbs, VisualizerLookCyberBrSmokeColumns, VisualizerLookCyberBrScanColumns, VisualizerLookCyberBrSolarFlare })
        {
            look.Checked += (_, _) => ShowLookOptions();
        }

        ShowLookOptions();

        CubeSizeSlider.Value = GlassSettings.CubeSize;
        CubeSizeValue.Text = GlassSettings.CubeSize.ToString("0") + " px";
        CubeSizeSlider.ValueChanged += (_, e) =>
        {
            GlassSettings.SetCubeSize(e.NewValue);
            CubeSizeValue.Text = GlassSettings.CubeSize.ToString("0") + " px";
        };

        HologramTintBlue.IsChecked = GlassSettings.HologramTint == HologramColor.Blue;
        HologramTintCyan.IsChecked = GlassSettings.HologramTint == HologramColor.Cyan;
        HologramTintViolet.IsChecked = GlassSettings.HologramTint == HologramColor.Violet;
        HologramTintPink.IsChecked = GlassSettings.HologramTint == HologramColor.Pink;
        HologramTintGold.IsChecked = GlassSettings.HologramTint == HologramColor.Gold;
        HologramTintGreen.IsChecked = GlassSettings.HologramTint == HologramColor.Green;
        HologramTintWhite.IsChecked = GlassSettings.HologramTint == HologramColor.White;
        HologramTintBlue.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Blue);
        HologramTintCyan.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Cyan);
        HologramTintViolet.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Violet);
        HologramTintPink.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Pink);
        HologramTintGold.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Gold);
        HologramTintGreen.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Green);
        HologramTintWhite.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.White);
        HologramTintCustom.IsChecked = GlassSettings.HologramTint == HologramColor.Custom;
        HologramTintCustom.Checked += (_, _) => GlassSettings.SetHologramTint(HologramColor.Custom);
        DustColorsCustom.IsChecked = GlassSettings.DustColors == DustPalette.Custom;
        DustColorsCustom.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Custom);
        InitializeCustomColors();
        DustColorsTint.IsChecked = GlassSettings.DustColors == DustPalette.Tint;
        DustColorsTint.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Tint);
        DustColorsSunset.IsChecked = GlassSettings.DustColors == DustPalette.Sunset;
        DustColorsSunset.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Sunset);
        DustColorsAurora.IsChecked = GlassSettings.DustColors == DustPalette.Aurora;
        DustColorsAurora.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Aurora);
        DustColorsOcean.IsChecked = GlassSettings.DustColors == DustPalette.Ocean;
        DustColorsOcean.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Ocean);
        DustColorsNeon.IsChecked = GlassSettings.DustColors == DustPalette.Neon;
        DustColorsNeon.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Neon);
        DustColorsRainbow.IsChecked = GlassSettings.DustColors == DustPalette.Rainbow;
        DustColorsRainbow.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Rainbow);
        DustColorsSilk.IsChecked = GlassSettings.DustColors == DustPalette.Silk;
        DustColorsSilk.Checked += (_, _) => GlassSettings.SetDustColors(DustPalette.Silk);

        IntroDrop.IsChecked = GlassSettings.Intro == NowPlayingIntro.Drop;
        IntroDrop.Checked += (_, _) => GlassSettings.SetIntro(NowPlayingIntro.Drop);
        IntroCubes.IsChecked = GlassSettings.Intro == NowPlayingIntro.Cubes;
        IntroCubes.Checked += (_, _) => GlassSettings.SetIntro(NowPlayingIntro.Cubes);
        IntroDust.IsChecked = GlassSettings.Intro == NowPlayingIntro.Dust;
        IntroDust.Checked += (_, _) => GlassSettings.SetIntro(NowPlayingIntro.Dust);

        // the colour sliders belong to a custom colour, the cube size to the cubes look: each shows with its owner.
        // The song intro's cubes keep their own size, so picking them does not bring the visualizer's slider.
        void ShowOwnedOptions()
        {
            CustomColorPanel.Visibility = HologramTintCustom.IsChecked == true || DustColorsCustom.IsChecked == true
                ? Visibility.Visible : Visibility.Collapsed;
            CubeSizePanel.Visibility = VisualizerLookCubes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            RefitHeight();
        }

        foreach (var owner in new[] { HologramTintCustom, DustColorsCustom, VisualizerLookCubes })
        {
            owner.Checked += (_, _) => ShowOwnedOptions();
            owner.Unchecked += (_, _) => ShowOwnedOptions();
        }

        ShowOwnedOptions();
    }

    /// <summary>
    /// The window is as tall as its page. When a section goes away the window has to follow it down: a bare layout pass
    /// leaves it at the height it had, so it measures again from scratch once the visibility change has settled.
    /// </summary>
    private void RefitHeight() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
    {
        if (!IsLoaded) return;
        InvalidateMeasure();
        var mode = SizeToContent;
        SizeToContent = SizeToContent.Manual;
        SizeToContent = mode;
        UpdateLayout();
    }));

    /// <summary>
    /// The dock picks the level itself in Auto; the status line shows what it settled on,
    /// including when it steps down or back up while the window is open.
    /// </summary>
    private void BuildPerformanceControls()
    {
        PerformanceAuto.IsChecked = Performance.Mode == PerformanceMode.Auto;
        PerformanceQuality.IsChecked = Performance.Mode == PerformanceMode.Quality;
        PerformanceSmooth.IsChecked = Performance.Mode == PerformanceMode.Smooth;
        PerformanceAuto.Checked += (_, _) => Performance.SetMode(PerformanceMode.Auto);
        PerformanceQuality.Checked += (_, _) => Performance.SetMode(PerformanceMode.Quality);
        PerformanceSmooth.Checked += (_, _) => Performance.SetMode(PerformanceMode.Smooth);

        UpdatePerformanceStatus();
        Performance.Changed += UpdatePerformanceStatus;
        Closed += (_, _) => Performance.Changed -= UpdatePerformanceStatus;
    }

    private void UpdatePerformanceStatus()
    {
        PerformanceStatus.Text = Performance.Level switch
        {
            PerformanceLevel.Full => Loc.T("Şu an: Tam"),
            PerformanceLevel.Balanced => Loc.T("Şu an: Dengeli"),
            _ => Loc.T("Şu an: Hafif"),
        };
    }

    private void BuildPaletteRows()
    {
        for (var i = 0; i < AuraSettings.Palettes.Count; i++)
        {
            var palette = AuraSettings.Palettes[i];
            var shell = new Grid
            {
                Margin = new Thickness(0, 0, 6, 6),
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            var scale = new ScaleTransform(1, 1);
            shell.RenderTransform = scale;
            var row = new Border
            {
                CornerRadius = new CornerRadius(GlassSettings.Cyber ? 0 : 10),
                Padding = new Thickness(10, 7, 10, 7),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
            };
            // the light cap over the card: bright at the top, a soft shade at the bottom
            var sheen = new Border
            {
                CornerRadius = row.CornerRadius,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0),
                    EndPoint = new Point(0.5, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.4),
                        new GradientStop(Color.FromArgb(0x14, 0x00, 0x00, 0x00), 1.0),
                    },
                },
            };
            shell.Children.Add(row);
            shell.Children.Add(sheen);

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var color in palette.Colors)
            {
                content.Children.Add(new Ellipse
                {
                    Width = 14,
                    Height = 14,
                    Margin = new Thickness(0, 0, 4, 0),
                    Fill = new SolidColorBrush(color),
                });
            }

            content.Children.Add(new TextBlock
            {
                Text = palette.Name,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                FontSize = 12.5,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });

            row.Child = content;

            var index = i;
            row.MouseLeftButtonUp += (_, _) =>
            {
                AuraSettings.SetPalette(index);
                _chromatic?.Wake();
            };

            // the card lifts under the pointer and gives a little when pressed
            shell.MouseEnter += (_, _) => ScaleCard(scale, 1.03, 120);
            shell.MouseLeave += (_, _) => ScaleCard(scale, 1.0, 110);
            shell.MouseLeftButtonDown += (_, _) => ScaleCard(scale, 0.97, 70);
            shell.MouseLeftButtonUp += (_, _) => ScaleCard(scale, shell.IsMouseOver ? 1.03 : 1.0, 110);

            _rows.Add((row, shell, index));
            PaletteList.Children.Add(shell);
        }
    }

    private static void ScaleCard(ScaleTransform scale, double to, int milliseconds)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = to;
            scale.ScaleY = to;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(milliseconds);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, duration) { EasingFunction = ease });
    }

    // the glass profile's own click; the unseen world plays its smoke in the drop's place, and is called so
    private RadioButton? _ownClick;

    private void NameOwnClick()
    {
        if (_ownClick is { } option) option.Content = Loc.T(AuraSettings.Effect == AuraEffect.Wraith ? "Duman" : "Cam damla");
    }

    private void RefreshRows()
    {
        ShowKeys();
        NameOwnClick();
        var spectral = AuraSettings.Effect == AuraEffect.Burst;
        IntensityPanel.Visibility = spectral && !Floe.Core.Services.Product.Cp77 ? Visibility.Visible : Visibility.Collapsed;

        WraithPanel.Visibility = AuraSettings.Effect == AuraEffect.Wraith && !Floe.Core.Services.Product.Cp77 ? Visibility.Visible : Visibility.Collapsed;

        var paletteActive = AuraSettings.Mode == AuraColorMode.Palette;

        // the accent lives on the window, so a theme change repaints from the current source
        var accent = Resources["FloeAccent"] is SolidColorBrush brush
            ? brush.Color
            : Color.FromRgb(0x5B, 0xC8, 0xFF);
        foreach (var (row, shell, index) in _rows)
        {
            var selected = paletteActive && index == AuraSettings.PaletteIndex;
            row.Background = new SolidColorBrush(selected
                ? Color.FromArgb(0x61, accent.R, accent.G, accent.B)
                : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            row.BorderBrush = new SolidColorBrush(selected
                ? Color.FromArgb(0xCC, accent.R, accent.G, accent.B)
                : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            // the selected card sits above its neighbours while it lifts on hover
            Panel.SetZIndex(shell, selected ? 1 : 0);
        }

        // only the glow, ghost, neon, liquid glass and aurora take the palette or the icon's colours; the film studies
        // paint their own, so the colour choice shows with the effects it can change
        var tintable = AuraSettings.Effect is AuraEffect.Glow or AuraEffect.Burst or AuraEffect.Neon or AuraEffect.Glass or AuraEffect.Aurora
            && !Floe.Core.Services.Product.Cp77;
        ColorModeTitle.Visibility = tintable ? Visibility.Visible : Visibility.Collapsed;
        ColorModeRow.Visibility = tintable ? Visibility.Visible : Visibility.Collapsed;
        PaletteList.Visibility = paletteActive && tintable ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildPluginChoices()
    {
        VisualizerPlugins.Reload();
        PluginChoices.Children.Clear();

        var plugins = VisualizerPlugins.Enabled;
        if (plugins.Count == 0)
        {
            PluginHint.Text = Loc.T("Henüz eklenti yok: klasöre bir görselleştirici koyun, Floe onu kendisi bulur.");
            return;
        }

        foreach (var plugin in plugins)
        {
            var radio = new RadioButton
            {
                GroupName = "VisualizerPlugin",
                Style = (Style)FindResource("ModeToggle"),
                Content = VisualizerPlugins.DisplayName(plugin),
                Tag = plugin.Id,
                IsChecked = string.Equals(GlassSettings.PluginId, plugin.Id, StringComparison.OrdinalIgnoreCase),
                Margin = new Thickness(0, 0, 8, 4),
            };
            radio.Checked += (sender, _) =>
            {
                if (sender is RadioButton { Tag: string id })
                {
                    VisualizerPlugins.Select(id);
                    // through the look's own button, so it lights up too instead of the old look staying checked
                    if (VisualizerLookPlugin.IsChecked == true) GlassSettings.SetVisualizerLook(VisualizerStyle.Plugin);
                    else VisualizerLookPlugin.IsChecked = true;
                }
            };
            PluginChoices.Children.Add(radio);
        }

        PluginHint.Text = string.Format(Loc.T("{0} eklenti bulundu."), plugins.Count);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
