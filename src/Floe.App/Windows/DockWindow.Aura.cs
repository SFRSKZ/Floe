using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Floe.App.Effects.ActiveIcon;
using Floe.App.Effects.Cyber;
using Floe.App.Services;
using Floe.App.ViewModels;
using Floe.Core.Interop;
using Floe.Core.Models;
using Floe.Core.Services;

namespace Floe.App.Windows;

public partial class DockWindow
{
    private ActiveIconEffect? _activeFx;
    private Image? _fxImage;
    private AuraEffect _fxKind;
    private AuroraWindow? _aurora;
    private bool _auraPaused;
    private bool _visualizerStoppedByHide;
    private DockItemViewModel? _spectralItem;
    private ImageSource? _spectralIcon;
    private double _spectralIntensity = -1;
    private readonly List<SolidColorBrush> _spectralWispBrushes = new();

    private void UpdateEffectVisibility()
    {
        var visible = IsVisible && _shown && !_fullscreenHidden;
        Effects.Visualizer.DecorBeat.Paused = !visible;
        _activeFx?.SetVisible(visible && _fxImage is not null);
        SetGlassLoopVisible(visible);
        _coverCard.DockVisible = visible;
        _networkGlyph.DockVisible = visible;
        if (visible && AuraSettings.ActiveEffect == AuraEffect.Aurora && _activeIndex >= 0) _aurora?.Begin();
        else _aurora?.End();

        // the visualizer goes with the dock at once instead of playing alone until the next poll; it comes back
        // with the dock as it was, and the poll then follows the music again
        if (!visible && _visualizerRunning)
        {
            _visualizerRunning = false;
            _visualizerStoppedByHide = true;
            ApplyVisualizerState();
        }
        else if (visible && _visualizerStoppedByHide)
        {
            _visualizerStoppedByHide = false;
            if (GlassSettings.Visualizer)
            {
                _visualizerRunning = true;
                ApplyVisualizerState();
            }
        }

        if (visible)
        {
            // restart the glow / burst animations the hide stopped, through the normal path
            if (_auraPaused)
            {
                _auraPaused = false;
                UpdateAura();
            }

            return;
        }

        PauseAura();
    }

    /// <summary>Stops the aura's forever-running animations while the dock is off-screen or behind a fullscreen app.</summary>
    private void PauseAura()
    {
        _auraPaused = true;
        for (var k = 0; k < _auraEffects.Length; k++)
        {
            Effects.Visualizer.DecorBeat.End(_auraEffects[k], DropShadowEffect.DirectionProperty);
        }

        SetSpectralVisible(false);
    }

    private void SetAurora(bool on)
    {
        if (on)
        {
            _aurora ??= CreateAurora();
            _aurora.Begin();
        }
        else
        {
            _aurora?.End();
        }
    }

    private AuroraWindow CreateAurora()
    {
        var aurora = new AuroraWindow(_hwnd, AuroraAnchor, !NoFx.Contains("exclude"));
        Closed += (_, _) => aurora.Close();
        return aurora;
    }

    /// <summary>The active icon's centre in screen DIP and its on-screen scale, while the dock shows it.</summary>
    private (Point Center, double Scale)? AuroraAnchor()
    {
        if (!IsVisible || !_shown || _fullscreenHidden || _activeIndex < 0 || _activeIndex >= _slots.Count
            || AuraSettings.ActiveEffect != AuraEffect.Aurora
            || ((Grid)_slots[_activeIndex].Button.Content).Children[0] is not FrameworkElement icon
            || PresentationSource.FromVisual(icon) is null)
        {
            return null;
        }

        var middle = new Point(icon.ActualWidth / 2, icon.ActualHeight / 2);
        var center = icon.PointToScreen(middle);
        var edge = icon.PointToScreen(new Point(middle.X + 10, middle.Y));
        // a length, not an x: on a side edge the icon's own x runs down the screen
        return (new Point(center.X / DpiScale, center.Y / DpiScale), (edge - center).Length / DpiScale / 10);
    }

    private static readonly TimeSpan EffectHandover = TimeSpan.FromMilliseconds(320);

    /// <summary>Lets an effect that is leaving an icon thin out over its own last third of a second, then takes it off.</summary>
    private static void FadeOutIconEffect(Image image, ActiveIconEffect? effect)
    {
        if (effect is null)
        {
            image.Effect = null;
            return;
        }

        var fade = new DoubleAnimation(0, EffectHandover) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) =>
        {
            // only if the icon still wears this one: it may have been given a newer effect meanwhile
            if (ReferenceEquals(image.Effect, effect)) image.Effect = null;
            effect.Stop();
        };
        effect.BeginAnimation(ActiveIconEffect.StrengthProperty, fade);
    }

    /// <summary>Puts the neon / liquid glass effect on one icon image, or takes it off (null).</summary>
    private void SetIconEffect(Image? image, DockItemViewModel? item)
    {
        // a new effect on the same icon (a pick in the settings) starts afresh,
        // so the glass loop or the study's texture of the last one does not linger
        var kind = AuraSettings.ActiveEffect;
        if (_fxImage is not null && image is not null && kind != _fxKind) SetIconEffect(null, null);
        _fxKind = kind;
        if (!ReferenceEquals(image, _fxImage) && _fxImage is not null)
        {
            // the old icon's effect fades out while the next one fades in, so the light hands over with no gap
            FadeOutIconEffect(_fxImage, _activeFx);
            _activeFx = null;
            StopGlassLoop();
            var left = _fxImage.Parent as Grid;
            _fxImage = null;
            if (left is not null) SetRestGlassVisible(left, true);
        }

        if (image is null || item?.Icon is not { } icon)
        {
            _fxImage = null;
            StopGlassLoop();
            return;
        }

        _activeFx ??= new ActiveIconEffect(IconBox);
        _activeFx.Study = IconLab.StudyFor(AuraSettings.ActiveEffect);
        var colors = AuraSettings.GetColors(item);
        _activeFx.Mode = AuraSettings.ActiveEffect == AuraEffect.Glass ? (double)ActiveIconMode.Glass : (double)ActiveIconMode.Neon;
        if (colors.Length > 0)
        {
            _activeFx.ColorA = colors[0];
            _activeFx.ColorB = colors[1 % colors.Length];
        }
        _activeFx.Field = IconField.For(icon, IconBox);
        if (IconLab.StudyFor(kind) is { } study) _activeFx.Script = IconLab.BrushFor(study);
        if (!ReferenceEquals(image, _fxImage))
        {
            image.Effect = _activeFx;
            _fxImage = image;
            _activeFx.Start();
            if (AuraSettings.ActiveEffect == AuraEffect.Glass) StartGlassLoop(image, item);
            UpdateEffectVisibility();
        }

        // a study draws over the icon, so the resting glass's copy of the icon must not cover it
        if (image.Parent is Grid grid && !ReferenceEquals(_glassLoop?.Parent, grid)) SetRestGlassVisible(grid, !KeepsRestHidden(grid));
    }

    private readonly CyberLockMark _lockMark = new();
    private DockItemViewModel? _lockItem;

    // the lock sits in the slot itself, so it follows the icon as the dock magnifies; it snaps in only for a new app
    private void SetCyberLock(IconSlot? slot)
    {
        bool dimInactive = GlassSettings.Cyber && AuraSettings.CyberActive == CyberActiveStyle.FocusPop && slot is not null;
        foreach (var candidate in _slots)
        {
            if (ReferenceEquals(candidate, _dragSlot)) continue;
            double targetOpacity = dimInactive && !ReferenceEquals(candidate, slot) ? 0.55 : 1.0;
            if (Math.Abs(candidate.Button.Opacity - targetOpacity) > 0.01) candidate.Button.Opacity = targetOpacity;
        }

        var grid = slot?.Button.Content as Grid;
        if (!ReferenceEquals(_lockMark.Parent, grid))
        {
            (_lockMark.Parent as Panel)?.Children.Remove(_lockMark);
            grid?.Children.Add(_lockMark);
        }

        if (slot is null)
        {
            _lockItem = null;
            return;
        }

        if (ReferenceEquals(_lockItem, slot.Item))
        {
            _lockMark.Refresh();
            return;
        }

        _lockItem = slot.Item;
        _lockMark.Lock();
    }

    private void UpdateAura()
    {
        // its click is a study of its own: asked for here so the first click already has it
        if (ClickStudyFor(AuraSettings.ActiveEffect) is { } clickStudy) ActiveIconEffect.IsStudyAvailable(clickStudy);

        ApplyAura();
        UpdatePlateTags();
        UpdateLitPlate();
        // UpdateAura also runs while hidden (settings, foreground changes): keep the animations off then
        if (_auraPaused)
        {
            PauseAura();
        }
    }

    private void ApplyAura()
    {
        _activeIndex = -1;
        if (!string.IsNullOrEmpty(_activeProcess))
        {
            for (var i = 0; i < _slots.Count; i++)
            {
                var candidate = _slots[i].Item;
                if (candidate.IsRunning
                    && AppMatcher.Matches(candidate, _activeProcess, _activePath, _activeAppId))
                {
                    _activeIndex = i;
                    break;
                }
            }
        }

        // a Gölge Dünya click has already put the effect on the clicked icon: it stays there until that app is in front
        if (_wraithHold is { } held)
        {
            var at = _slots.IndexOf(held);
            if (at < 0 || at == _activeIndex || ClickStudyFor(AuraSettings.ActiveEffect) is null)
            {
                _wraithHold = null;
                _wraithHoldTimer?.Stop();
            }
            else
            {
                _activeIndex = at;
            }
        }

        // an app asking for attention is marked on its own icon (UpdateDots), the way Windows marks it; the effect
        // stays with the app in front
        _auraAttention = false;

        // the cyber themes lock on to the active icon instead: none of the glass edition's glows around it
        SetCyberLock(GlassSettings.Cyber && _activeIndex >= 0 && _activeIndex < _slots.Count ? _slots[_activeIndex] : null);
        // except the CP77 light studies (Blackwall lattice, barcode): those go onto the icon like the glass edition's
        bool cyberStudy = GlassSettings.Cyber && IconLab.StudyFor(AuraSettings.ActiveEffect) is { } cyber && ActiveIconEffect.IsStudyAvailable(cyber);
        if ((GlassSettings.Cyber && !cyberStudy) || _activeIndex < 0 || _slots[_activeIndex].Item.Icon is not { } icon)
        {
            SetIconEffect(null, null);
            SetAurora(false);
            _auraGrid.Visibility = Visibility.Collapsed;
            SetSpectralVisible(false);
            for (var k = 0; k < _auraEffects.Length; k++)
            {
                Effects.Visualizer.DecorBeat.End(_auraEffects[k], DropShadowEffect.DirectionProperty);
            }

            return;
        }

        var item = _slots[_activeIndex].Item;

        if (AuraSettings.ActiveEffect == AuraEffect.Aurora)
        {
            _auraGrid.Visibility = Visibility.Collapsed;
            SetSpectralVisible(false);
            for (var k = 0; k < _auraEffects.Length; k++)
            {
                Effects.Visualizer.DecorBeat.End(_auraEffects[k], DropShadowEffect.DirectionProperty);
            }

            SetIconEffect(null, null);
            SetAurora(true);
            return;
        }

        SetAurora(false);

        if ((AuraSettings.ActiveEffect is AuraEffect.Neon or AuraEffect.Glass && ActiveIconEffect.IsAvailable)
            || (IconLab.StudyFor(AuraSettings.ActiveEffect) is { } study && ActiveIconEffect.IsStudyAvailable(study)))
        {
            _auraGrid.Visibility = Visibility.Collapsed;
            SetSpectralVisible(false);
            for (var k = 0; k < _auraEffects.Length; k++)
            {
                Effects.Visualizer.DecorBeat.End(_auraEffects[k], DropShadowEffect.DirectionProperty);
            }

            SetIconEffect((Image)((Grid)_slots[_activeIndex].Button.Content).Children[0], item);
            return;
        }

        SetIconEffect(null, null);

        if (AuraSettings.ActiveEffect == AuraEffect.Burst)
        {
            _auraGrid.Visibility = Visibility.Collapsed;
            for (var k = 0; k < _auraEffects.Length; k++)
            {
                Effects.Visualizer.DecorBeat.End(_auraEffects[k], DropShadowEffect.DirectionProperty);
            }

            UpdateSpectral(item);
            PositionSpectral(_slots[_activeIndex]);
            SetSpectralVisible(true);
            return;
        }

        SetSpectralVisible(false);

        var colors = AuraSettings.GetColors(item);
        for (var k = 0; k < _auraImages.Length; k++)
        {
            _auraImages[k].Source = icon;
            _auraEffects[k].Color = colors[k % colors.Length];
            Effects.Visualizer.DecorBeat.Loop(_auraEffects[k], DropShadowEffect.DirectionProperty, _auraDirAnims[k]);
        }

        _auraGrid.Visibility = Visibility.Visible;
        PositionAura(_slots[_activeIndex]);
    }

    private void PositionAura(IconSlot slot)
    {
        Canvas.SetLeft(_auraGrid, Canvas.GetLeft(slot.Button));
        Canvas.SetTop(_auraGrid, Canvas.GetTop(slot.Button));
        if (_auraGrid.RenderTransform is ScaleTransform aura)
        {
            aura.ScaleX = slot.Scale.ScaleX;
            aura.ScaleY = slot.Scale.ScaleY;
        }
    }

    private void SetSpectralVisible(bool visible)
    {
        if (visible == (_spectralLayer.Visibility == Visibility.Visible))
        {
            return;
        }

        _spectralLayer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        if (visible)
        {
            Effects.Visualizer.DecorBeat.Loop(_spectralLayer, OpacityProperty, _auraAttention ? _spectralBreathFast : _spectralBreath);
            _spectralRim.Opacity = _auraAttention ? 1.0 : 0.82;
            Effects.Visualizer.DecorBeat.Loop(_spectralRim, Shape.StrokeDashOffsetProperty, _spectralDash);
            Effects.Visualizer.DecorBeat.Loop(_spectralWaveSpin, RotateTransform.AngleProperty, _spectralWaveAnim);
            for (var i = 0; i < _spectralWisps.Count; i++)
            {
                Effects.Visualizer.DecorBeat.Loop(_spectralWisps[i].Spin, RotateTransform.AngleProperty, _spectralWispSpins[i]);
            }
        }
        else
        {
            Effects.Visualizer.DecorBeat.End(_spectralLayer, OpacityProperty);
            Effects.Visualizer.DecorBeat.End(_spectralRim, Shape.StrokeDashOffsetProperty);
            Effects.Visualizer.DecorBeat.End(_spectralWaveSpin, RotateTransform.AngleProperty);
            for (var i = 0; i < _spectralWisps.Count; i++)
            {
                Effects.Visualizer.DecorBeat.End(_spectralWisps[i].Spin, RotateTransform.AngleProperty);
            }
        }
    }

    private static Color Spectral(Color color)
    {
        // ghostly: desaturate toward a pale blue-white (unseen-world tint)
        static byte Mix(byte value, byte target, double amount) => (byte)Math.Round(value + ((target - value) * amount));
        return Color.FromRgb(Mix(color.R, 0xBA, 0.58), Mix(color.G, 0xE8, 0.58), Mix(color.B, 0xF4, 0.58));
    }

    private void UpdateSpectral(DockItemViewModel item)
    {
        var k = AuraSettings.SpectralIntensity;
        // the foreground changes constantly; the spectral look only changes with the item, its icon or its intensity
        if (ReferenceEquals(item, _spectralItem) && ReferenceEquals(item.Icon, _spectralIcon) && k == _spectralIntensity)
        {
            return;
        }

        var colors = AuraSettings.GetColors(item);
        if (colors.Length == 0)
        {
            return;
        }

        _spectralItem = item;
        _spectralIcon = item.Icon;
        _spectralIntensity = k;

        var first = Spectral(colors[0]);
        var second = Spectral(colors[1 % colors.Length]);
        var third = Spectral(colors[2 % colors.Length]);

        // soft radial distortion around the icon edges
        _spectralHaloBrush.GradientStops[0].Color = Color.FromArgb(0x00, first.R, first.G, first.B);
        _spectralHaloBrush.GradientStops[1].Color = Color.FromArgb(Alpha(0x3E, k), first.R, first.G, first.B);
        _spectralHaloBrush.GradientStops[2].Color = Color.FromArgb(0x00, second.R, second.G, second.B);

        // irregular shimmering outline (slight refraction)
        _spectralRimBrush.GradientStops.Clear();
        _spectralRimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0xB4, k), first.R, first.G, first.B), 0.0));
        _spectralRimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0x44, k), second.R, second.G, second.B), 0.45));
        _spectralRimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0xB4, k), third.R, third.G, third.B), 1.0));

        // flowing wave-like energy around the perimeter
        _spectralWaveBrush.GradientStops.Clear();
        _spectralWaveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, second.R, second.G, second.B), 0.0));
        _spectralWaveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0x70, k), third.R, third.G, third.B), 0.5));
        _spectralWaveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, first.R, first.G, first.B), 1.0));

        // faint smoky wisps: one brush each, recoloured in place
        for (var i = 0; i < _spectralWisps.Count; i++)
        {
            if (i >= _spectralWispBrushes.Count)
            {
                var brush = new SolidColorBrush();
                _spectralWisps[i].Wisp.Fill = brush;
                _spectralWispBrushes.Add(brush);
            }

            var color = Spectral(colors[i % colors.Length]);
            _spectralWispBrushes[i].Color = Color.FromArgb(Alpha(0x50, k), color.R, color.G, color.B);
        }
    }

    private static byte Alpha(int alpha, double intensity) => (byte)Math.Clamp(alpha * intensity, 0, 255);

    private void PositionSpectral(IconSlot slot)
    {
        var centerX = slot.Center;
        var centerY = IconBottom - (IconBox / 2);

        Canvas.SetLeft(_spectralHalo, centerX - (_spectralHalo.Width / 2));
        Canvas.SetTop(_spectralHalo, centerY - (_spectralHalo.Height / 2));
        Canvas.SetLeft(_spectralRim, centerX - (_spectralRim.Width / 2));
        Canvas.SetTop(_spectralRim, centerY - (_spectralRim.Height / 2));
        Canvas.SetLeft(_spectralWave, centerX - (_spectralWave.Width / 2));
        Canvas.SetTop(_spectralWave, centerY - (_spectralWave.Height / 2));

        const double orbit = 30;
        foreach (var (wisp, _) in _spectralWisps)
        {
            Canvas.SetLeft(wisp, centerX - (wisp.Width / 2));
            Canvas.SetTop(wisp, centerY - orbit - (wisp.Height / 2));
        }
    }

    // a study finished compiling on a worker thread: re-run the aura if it is the one the theme asks for
    private void OnStudyCompiled(string id, PixelShader? shader)
    {
        if (shader is null || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            // the dock may have closed while the worker was compiling
            if (IsLoaded && IconLab.StudyFor(AuraSettings.ActiveEffect) == id) UpdateAura();
        }));
    }

    private void OnAuraSettingsChanged()
    {
        // palettes and per-item colours live in the settings: the spectral cache is stale now
        _spectralItem = null;
        foreach (var slot in _slots) ApplyRestGlass(slot, rebuild: true);
        UpdateAura();
    }

}
