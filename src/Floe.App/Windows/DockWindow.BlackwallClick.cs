using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Floe.App.Effects.ActiveIcon;
using Floe.App.Services;
using Floe.App.ViewModels;
using Floe.Core.Interop;

namespace Floe.App.Windows;

public partial class DockWindow
{
    private const string BlackwallStudy = "F16";
    private const double BlackwallSeconds = 0.8;
    // the Gölge Dünya click (IconLab F18), played in place of the glass drop while that effect is picked
    private const double WraithSeconds = 0.9;

    /// <summary>The click a study of the active effect brings with it (the Gölge Dünya and Işık Motoru effects), else null.</summary>
    private static string? ClickStudyFor(AuraEffect effect) => effect switch
    {
        AuraEffect.Wraith => $"F18.{(int)AuraSettings.WraithSmoke}",
        AuraEffect.LightCycle => "F19",
        AuraEffect.WarmMass => "F20",
        AuraEffect.LightLayers => "F21",
        _ => null,
    };

    private Image? _blackwallOverlay;
    private Image? _blackwallHidden;
    private readonly List<Image> _blackwallAside = new();

    /// <summary>
    /// The Blackwall click: a copy of the icon carrying the F16 study goes over it for 0.8 s (the hit tears it, the
    /// lattice burns it from the inside, sparks fly, it chars and comes back) while the icon itself, and any study on it,
    /// steps aside. False when it cannot play here (a card, the shader not available), so the caller falls back.
    /// </summary>
    private bool PlayBlackwallClick(IconSlot slot) => PlayStudyClick(slot, BlackwallStudy, BlackwallSeconds);

    /// <summary>A one-shot study as the click: the overlay described above, carrying <paramref name="study"/>.</summary>
    private bool PlayStudyClick(IconSlot slot, string study, double seconds)
    {
        StopBlackwallClick();
        if (FxAsleep || slot.Card is not null || !ActiveIconEffect.IsStudyAvailable(study)) return false;
        if (slot.Button.Content is not Grid { Children: [Image icon, ..] } grid || icon.Source is null) return false;

        // driven by the click, not its own clock: Age runs 0 .. seconds once, Mode carries the seed of this click
        var effect = new ActiveIconEffect(IconBox)
        {
            Study = study,
            Strength = 1,
            Mode = Random.Shared.Next(1, 997),
            Time = 0,
            Field = IconField.For(icon.Source, IconBox),
            Script = IconLab.BrushFor(study),
        };
        var overlay = new Image
        {
            Source = icon.Source, Width = icon.Width, Height = icon.Height,
            Stretch = icon.Stretch, Margin = icon.Margin,
            HorizontalAlignment = icon.HorizontalAlignment, VerticalAlignment = icon.VerticalAlignment,
            RenderTransform = icon.RenderTransform, RenderTransformOrigin = icon.RenderTransformOrigin,
            IsHitTestVisible = false, Effect = effect,
        };
        RenderOptions.SetBitmapScalingMode(overlay, BitmapScalingMode.HighQuality);
        // the glass dock's resting glass and the active icon's glass loop draw the icon again: they step aside too
        // (the CP77 dock keeps what it showed before)
        foreach (var other in grid.Children.OfType<Image>().Where(i => !GlassSettings.Cyber && !ReferenceEquals(i, icon) && i.Visibility == Visibility.Visible).ToArray())
        {
            other.Visibility = Visibility.Hidden;
            _blackwallAside.Add(other);
        }

        grid.Children.Add(overlay);
        // the torn rows would show the icon underneath through their gaps
        icon.Opacity = 0;
        _blackwallOverlay = overlay;
        _blackwallHidden = icon;

        var age = new DoubleAnimation(0, seconds, TimeSpan.FromSeconds(seconds / Math.Max(0.3, AuraSettings.ClickSpeed)));
        age.Completed += (_, _) =>
        {
            if (ReferenceEquals(_blackwallOverlay, overlay)) StopBlackwallClick();
        };
        effect.BeginAnimation(ActiveIconEffect.AgeProperty, age);
        return true;
    }

    // the icon the effect is held on after a Gölge Dünya click, until its app is really in front
    private IconSlot? _wraithHold;
    private System.Windows.Threading.DispatcherTimer? _wraithHoldTimer;

    /// <summary>
    /// Weaves the click of Gölge Dünya or Işık Motoru and the active effect into one move: the effect is on the icon from the click on
    /// (not only once the app is in front), its wisps are drawn in as the click gathers, and they are already growing
    /// back while the click's shreds are still drifting, the two cross-fading with no bare icon between them.
    /// </summary>
    private void BlendStudyClick(IconSlot slot, DockItemViewModel item)
    {
        if (_blackwallOverlay is not { } overlay || _blackwallHidden is not { } icon) return;
        // the click's clouds run on the active effect's own clock, so the two are one field
        if (overlay.Effect is ActiveIconEffect clicked && _activeFx is { } running) clicked.Time = running.Time;
        var life = WraithSeconds / Math.Max(0.3, AuraSettings.ClickSpeed);
        var soft = new SineEase { EasingMode = EasingMode.EaseInOut };
        KeyTime At(double share) => KeyTime.FromTimeSpan(TimeSpan.FromSeconds(life * share));

        // the smoke is the icon until it has gathered again: the icon under it must not show before that
        bool smoke = AuraSettings.ActiveEffect == AuraEffect.Wraith;
        double hold = smoke ? 0.90 : 0.60, back = smoke ? 0.88 : 0.55;
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, At(0)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, At(0.12), soft));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(hold)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, At(1.0), soft));
        overlay.BeginAnimation(OpacityProperty, fade);

        // the icon under it (and the wisps on it) stays until the click covers it, and is back before the click leaves
        var under = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, Duration = TimeSpan.FromSeconds(life) };
        under.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(0)));
        under.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, At(0.12)));
        under.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(back)));
        icon.Opacity = 1;
        icon.BeginAnimation(OpacityProperty, under);

        // an app already in front is being put away: there is no effect to hand over to
        if (WindowActivator.ForegroundAmong(item.Windows) != IntPtr.Zero && !ReferenceEquals(icon, _fxImage)) return;
        var fresh = !ReferenceEquals(icon, _fxImage);
        if (WindowActivator.ForegroundAmong(item.Windows) == IntPtr.Zero) HoldWraith(slot);
        if (!ReferenceEquals(icon, _fxImage) || _activeFx is null) return;

        var pull = new DoubleAnimationUsingKeyFrames();
        pull.KeyFrames.Add(new DiscreteDoubleKeyFrame(fresh ? 1 : 0, At(0)));
        pull.KeyFrames.Add(new EasingDoubleKeyFrame(1, At(0.18), new CubicEase { EasingMode = EasingMode.EaseIn }));
        pull.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(smoke ? 0.80 : 0.42)));
        pull.KeyFrames.Add(new EasingDoubleKeyFrame(0, At(smoke ? 1.5 : 1.15), soft));
        _activeFx.BeginAnimation(ActiveIconEffect.PullProperty, pull);
    }

    private void HoldWraith(IconSlot slot)
    {
        _wraithHold = slot;
        if (_wraithHoldTimer is null)
        {
            _wraithHoldTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            // the app never came (it failed to start, or takes very long): the effect goes back where it belongs
            _wraithHoldTimer.Tick += (_, _) =>
            {
                _wraithHoldTimer!.Stop();
                _wraithHold = null;
                UpdateAura();
            };
        }

        _wraithHoldTimer.Stop();
        _wraithHoldTimer.Start();
        UpdateAura();
    }

    private void StopBlackwallClick()
    {
        if (_blackwallOverlay is { } overlay)
        {
            _blackwallOverlay = null;
            (overlay.Effect as ActiveIconEffect)?.BeginAnimation(ActiveIconEffect.AgeProperty, null);
            overlay.Effect = null;
            (overlay.Parent as Panel)?.Children.Remove(overlay);
        }

        if (_blackwallHidden is { } icon)
        {
            icon.BeginAnimation(OpacityProperty, null);
            icon.Opacity = 1;
        }

        _blackwallHidden = null;
        foreach (var aside in _blackwallAside)
        {
            if (aside.Visibility == Visibility.Hidden) aside.Visibility = Visibility.Visible;
        }

        _blackwallAside.Clear();
        // the effect may have moved onto this icon during the click: its resting glass must not come back over it
        if (_fxImage?.Parent is Grid dressed && IconLab.StudyFor(AuraSettings.ActiveEffect) is not null)
        {
            SetRestGlassVisible(dressed, !KeepsRestHidden(dressed));
        }
    }
}
