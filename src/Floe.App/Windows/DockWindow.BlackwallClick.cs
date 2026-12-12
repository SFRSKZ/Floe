using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Floe.App.Effects.ActiveIcon;
using Floe.App.Services;

namespace Floe.App.Windows;

public partial class DockWindow
{
    private const string BlackwallStudy = "F16";
    private const double BlackwallSeconds = 0.8;

    private Image? _blackwallOverlay;
    private Image? _blackwallHidden;
    private readonly List<Image> _blackwallAside = new();

    /// <summary>
    /// The Blackwall click: a copy of the icon carrying the F16 study goes over it for 0.8 s (the hit tears it, the
    /// lattice burns it from the inside, sparks fly, it chars and comes back) while the icon itself, and any study on it,
    /// steps aside. False when it cannot play here (a card, the shader not available), so the caller falls back.
    /// </summary>
    private bool PlayBlackwallClick(IconSlot slot)
    {
        StopBlackwallClick();
        if (FxAsleep || slot.Card is not null || !ActiveIconEffect.IsStudyAvailable(BlackwallStudy)) return false;
        if (slot.Button.Content is not Grid { Children: [Image icon, ..] } grid || icon.Source is null) return false;

        // driven by the click, not its own clock: Age runs 0 .. 0.8 s once, Mode carries the seed of this click
        var effect = new ActiveIconEffect(IconBox)
        {
            Study = BlackwallStudy,
            Strength = 1,
            Mode = Random.Shared.Next(1, 997),
            Time = 0,
            Field = IconField.For(icon.Source, IconBox),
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

        var age = new DoubleAnimation(0, BlackwallSeconds, TimeSpan.FromSeconds(BlackwallSeconds / Math.Max(0.3, AuraSettings.ClickSpeed)));
        age.Completed += (_, _) =>
        {
            if (ReferenceEquals(_blackwallOverlay, overlay)) StopBlackwallClick();
        };
        effect.BeginAnimation(ActiveIconEffect.AgeProperty, age);
        return true;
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

        if (_blackwallHidden is { } icon) icon.Opacity = 1;
        _blackwallHidden = null;
        foreach (var aside in _blackwallAside)
        {
            if (aside.Visibility == Visibility.Hidden) aside.Visibility = Visibility.Visible;
        }

        _blackwallAside.Clear();
    }
}
