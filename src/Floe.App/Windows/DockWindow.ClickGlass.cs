using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Floe.App.Effects.ActiveIcon;
using Floe.App.Services;
using Floe.App.ViewModels;

namespace Floe.App.Windows;

public partial class DockWindow
{
    private void PlayClickGlass(DockItemViewModel item)
    {
        // the cubes take the click's place in either theme
        if (AuraSettings.ClickCubes && AuraSettings.ClickEffect && !NoFx.Contains("click", StringComparison.OrdinalIgnoreCase))
        {
            if (_slots.FirstOrDefault(s => ReferenceEquals(s.Item, item)) is { } hit) PlayClickCubes(hit);
            return;
        }

        // the glass profile can pick one of the CP77 clicks in place of its drop
        if (GlassSettings.Cyber || AuraSettings.GlassCyberClick)
        {
            if (AuraSettings.ClickEffect && !NoFx.Contains("click", StringComparison.OrdinalIgnoreCase)) PlayCyberClick(item);
            return;
        }

        // Gölge Dünya and Işık Motoru bring their own click; while the shader is still compiling the glass drop plays
        if (ClickStudyFor(AuraSettings.ActiveEffect) is { } clickStudy && Performance.RichClick && AuraSettings.ClickEffect
            && !NoFx.Contains("click", StringComparison.OrdinalIgnoreCase)
            && _slots.FirstOrDefault(s => ReferenceEquals(s.Item, item)) is { } wraith
            && PlayStudyClick(wraith, clickStudy, WraithSeconds))
        {
            Log($"click {clickStudy} {item.Name}");
            BlendStudyClick(wraith, item);
            return;
        }

        if (!Performance.RichClick || !AuraSettings.ClickEffect || NoFx.Contains("click", StringComparison.OrdinalIgnoreCase)
            || !ClickGlassEffect.IsAvailable
            || _slots.FirstOrDefault(s => ReferenceEquals(s.Item, item)) is not { } slot
            || slot.Button.Content is not Grid grid || grid.Children[0] is not Image icon
            || icon.Source is null) return;

        // a repeated click replaces the previous drop; the parent carries scale and bounce
        foreach (var previous in grid.Children.OfType<Image>().Where(i => i.Effect is ClickGlassEffect && !ReferenceEquals(i, _glassLoop) && !IsRestGlass(i)).ToArray())
            grid.Children.Remove(previous);

        // the resting glass steps aside while the click plays; the click ends in the same glass and hands back to it
        SetRestGlassVisible(grid, false);

        // the active icon's looping drop fades out while the click plays (a cut between two lit
        // glasses reads as a flicker), and picks up after it
        var loop = grid.Children.Contains(_glassLoop!) ? _glassLoop : null;
        if (loop is not null) FadeGlassLoop(loop, 0, GlassHandOverMs);

        var effect = new ClickGlassEffect(IconBox, paint: AuraSettings.ClickPaint && ClickGlassEffect.IsPaintAvailable)
        {
            Screen = AuraSettings.ClickScreen ? 1 : 0, // the LED-screen glass, when picked in the settings
            Field = IconField.For(icon.Source, IconBox, solid: true),
            Tone = (double)AuraSettings.ClickTone,
            Palette = (double)AuraSettings.ClickPalette,
        };
        if (AuraSettings.ClickPalette == ClickPalette.Icon && AuraSettings.GetColors(item) is { Length: > 0 } colors)
        {
            effect.ColorA = colors[0];
            effect.ColorB = colors[1 % colors.Length];
        }

        var overlay = new Image
        {
            Source = icon.Source, Width = icon.Width, Height = icon.Height,
            Stretch = icon.Stretch, Margin = icon.Margin,
            HorizontalAlignment = icon.HorizontalAlignment, VerticalAlignment = icon.VerticalAlignment,
            RenderTransform = icon.RenderTransform, RenderTransformOrigin = icon.RenderTransformOrigin,
            IsHitTestVisible = false, Effect = effect,
        };
        RenderOptions.SetBitmapScalingMode(overlay, BitmapScalingMode.HighQuality);

        // over an active icon's study the drop sits on the icon it dresses, so the study would stay lit
        // behind the glass: the click bites it into the icon instead, and it re-forms after the drop
        if (ReferenceEquals(icon, _fxImage) && _activeFx is not null && IconLab.StudyFor(AuraSettings.ActiveEffect) is not null)
        {
            BiteStudy(slot);
            Log($"click bit the study {AuraSettings.ActiveEffect}");
        }

        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1050 / AuraSettings.ClickSpeed));
        animation.Completed += (_, _) =>
        {
            // the finished drop and the glass that stays cross-fade instead of cutting over
            FadeOutGlass(overlay, GlassReturnMs);
            if (!KeepsRestHidden(grid)) SetRestGlassVisible(grid, true);
            // only the loop still on the grid comes back: a newer click's cut must stand
            if (loop is not null && ReferenceEquals(loop, _glassLoop))
            {
                ResumeGlassLoop();
                loop.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(GlassReturnMs))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                });
            }
        };
        overlay.Unloaded += (_, _) =>
        {
            effect.BeginAnimation(ClickGlassEffect.ProgressProperty, null);
            overlay.Effect = null;
        };
        grid.Children.Add(overlay);
        effect.BeginAnimation(ClickGlassEffect.ProgressProperty, animation);
    }

    private const double BiteMs = 1100;

    /// <summary>
    /// The click bites the study: its light is pulled into the icon as the glass lands (the shader's Pull),
    /// the icon takes the hit with a short jolt, and the wisps re-form on their own once the bite is over.
    /// </summary>
    private void BiteStudy(IconSlot slot)
    {
        if (_activeFx is not { } fx) return;
        var bite = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(BiteMs) };
        bite.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        bite.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(470))));
        bite.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(BiteMs)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        fx.BeginAnimation(ActiveIconEffect.PullProperty, bite);

        // a damped sideways jolt of the icon, hardest right as the light goes in
        var jolt = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(340) };
        var hard = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(-3.6, KeyTime.FromPercent(0.10), hard));
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(3.0, KeyTime.FromPercent(0.26), hard));
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(-2.1, KeyTime.FromPercent(0.44), hard));
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(1.3, KeyTime.FromPercent(0.62), hard));
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(-0.6, KeyTime.FromPercent(0.80), hard));
        jolt.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1.00)));
        slot.Shake.BeginAnimation(TranslateTransform.XProperty, jolt);
    }

    // the resting glass draws the icon over again, so it steps aside where the active icon has a loop or a study
    // that must stay on top of the icon
    private bool KeepsRestHidden(Grid grid) => ReferenceEquals(_glassLoop?.Parent, grid)
        || (ReferenceEquals(_fxImage?.Parent, grid) && IconLab.StudyFor(AuraSettings.ActiveEffect) is not null);

    // The active icon keeps the click's glass going: a wave runs in from the edge to the middle, where the
    // drop opens again and swells out to the edge, over and over (ClickGlassEffect.LoopAt).

    private Image? _glassLoop;
    private ClickGlassEffect? _glassLoopEffect;

    private void StartGlassLoop(Image icon, DockItemViewModel item)
    {
        StopGlassLoop();
        if (!ClickGlassEffect.IsAvailable || icon.Source is null || icon.Parent is not Grid grid) return;

        var effect = new ClickGlassEffect(IconBox)
        {
            Sharp = 1, // the glass stays on the icon, so it may light it but never bend it
            Field = IconField.For(icon.Source, IconBox, solid: true),
            Tone = (double)AuraSettings.ClickTone,
            Palette = (double)AuraSettings.ClickPalette,
        };
        if (AuraSettings.ClickPalette == ClickPalette.Icon && AuraSettings.GetColors(item) is { Length: > 0 } colors)
        {
            effect.ColorA = colors[0];
            effect.ColorB = colors[1 % colors.Length];
        }

        var overlay = new Image
        {
            Source = icon.Source, Width = icon.Width, Height = icon.Height,
            Stretch = icon.Stretch, Margin = icon.Margin,
            HorizontalAlignment = icon.HorizontalAlignment, VerticalAlignment = icon.VerticalAlignment,
            RenderTransform = icon.RenderTransform, RenderTransformOrigin = icon.RenderTransformOrigin,
            IsHitTestVisible = false, Effect = effect, Opacity = 0,
        };
        RenderOptions.SetBitmapScalingMode(overlay, BitmapScalingMode.HighQuality);
        SetRestGlassVisible(grid, false);
        grid.Children.Add(overlay);
        _glassLoop = overlay;
        _glassLoopEffect = effect;
        RunGlassLoop();
        overlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)));
    }

    private double _glassLoopPhase;

    private void RunGlassLoop()
    {
        _glassLoopPhase = 0;
        if (_glassLoopEffect is null) return;
        Effects.Visualizer.DecorBeat.Loop(_glassLoopEffect, ClickGlassEffect.LoopTimeProperty,
            new DoubleAnimation(0, ClickGlassEffect.LoopSeconds, TimeSpan.FromSeconds(ClickGlassEffect.LoopSeconds)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    // carries the loop on from where it was (out for a click, or the dock hid) instead of jumping to its start
    private void ResumeGlassLoop()
    {
        if (_glassLoopEffect is not { } effect) return;
        var at = Math.Max(0, _glassLoopPhase % ClickGlassEffect.LoopSeconds);
        Effects.Visualizer.DecorBeat.Loop(effect, ClickGlassEffect.LoopTimeProperty,
            new DoubleAnimation(at, ClickGlassEffect.LoopSeconds, TimeSpan.FromSeconds(ClickGlassEffect.LoopSeconds - at)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    // the loop's glass fades in or out; its wave keeps running while it fades, and its clock stops once it is out
    private void FadeGlassLoop(Image loop, double to, double ms)
    {
        var fade = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        if (to <= 0.001)
        {
            fade.Completed += (_, _) =>
            {
                if (!ReferenceEquals(loop, _glassLoop) || loop.Opacity > 0.001) return;
                _glassLoopPhase = _glassLoopEffect?.LoopTime ?? 0;
                if (_glassLoopEffect is not null) Effects.Visualizer.DecorBeat.End(_glassLoopEffect, ClickGlassEffect.LoopTimeProperty);
            };
        }

        loop.BeginAnimation(OpacityProperty, fade);
    }

    private void StopGlassLoop()
    {
        if (_glassLoop?.Parent is Grid grid)
        {
            // the loop keeps running while it fades, so it does not freeze mid-wave on its way out
            var leaving = _glassLoop;
            var leavingEffect = _glassLoopEffect;
            FadeOutGlass(leaving, GlassReturnMs, () =>
            {
                if (leavingEffect is not null) Effects.Visualizer.DecorBeat.End(leavingEffect, ClickGlassEffect.LoopTimeProperty);
                leaving.Effect = null;
                // the glass that stays comes back only once the loop is gone: both lit at once read as a double icon
                if (!grid.Children.OfType<Image>().Any(i => ReferenceEquals(i, _glassLoop))) SetRestGlassVisible(grid, true);
            });
        }
        else
        {
            if (_glassLoopEffect is not null) Effects.Visualizer.DecorBeat.End(_glassLoopEffect, ClickGlassEffect.LoopTimeProperty);
            if (_glassLoop is not null) _glassLoop.Effect = null;
        }

        _glassLoop = null;
        _glassLoopEffect = null;
    }

    // a hidden dock pauses the loop so it costs no frames
    private void SetGlassLoopVisible(bool visible)
    {
        if (_glassLoop is null) return;
        _glassLoop.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        if (visible)
        {
            ResumeGlassLoop();
        }
        else
        {
            _glassLoopPhase = _glassLoopEffect?.LoopTime ?? 0;
            if (_glassLoopEffect is not null) Effects.Visualizer.DecorBeat.End(_glassLoopEffect, ClickGlassEffect.LoopTimeProperty);
        }
    }

    // At rest every icon sits in the glass a click leaves behind: the drop held where it has settled into the
    // icon's shape, lighting its edge without bending the icon (the active icon's loop takes its place).

    private const string RestGlassTag = "rest-glass";

    private static bool IsRestGlass(Image image) => Equals(image.Tag, RestGlassTag);

    private void ApplyRestGlass(IconSlot slot, bool rebuild = false)
    {
        if (slot.Button.Content is not Grid grid || grid.Children[0] is not Image icon) return;
        var current = grid.Children.OfType<Image>().FirstOrDefault(IsRestGlass);
        if (current is not null && rebuild)
        {
            grid.Children.Remove(current);
            current.Effect = null;
            current = null;
        }

        var wanted = AuraSettings.RestGlass && !GlassSettings.Cyber && ClickGlassEffect.IsAvailable && icon.Source is not null
            && !NoFx.Contains("rest", StringComparison.OrdinalIgnoreCase);
        if (!wanted)
        {
            if (current is null) return;
            grid.Children.Remove(current);
            current.Effect = null;
            return;
        }

        if (current is not null) return;
        var effect = new ClickGlassEffect(IconBox)
        {
            Progress = .30, // where the click's drop has settled into the icon's shape
            Sharp = 1,
            Field = IconField.For(icon.Source!, IconBox, solid: true),
            Tone = (double)AuraSettings.ClickTone,
            Palette = (double)AuraSettings.ClickPalette,
        };
        if (AuraSettings.ClickPalette == ClickPalette.Icon && AuraSettings.GetColors(slot.Item) is { Length: > 0 } colors)
        {
            effect.ColorA = colors[0];
            effect.ColorB = colors[1 % colors.Length];
        }

        var overlay = new Image
        {
            Source = icon.Source, Width = icon.Width, Height = icon.Height,
            Stretch = icon.Stretch, Margin = icon.Margin,
            HorizontalAlignment = icon.HorizontalAlignment, VerticalAlignment = icon.VerticalAlignment,
            RenderTransform = icon.RenderTransform, RenderTransformOrigin = icon.RenderTransformOrigin,
            IsHitTestVisible = false, Effect = effect, Tag = RestGlassTag,
            Visibility = KeepsRestHidden(grid) ? Visibility.Hidden : Visibility.Visible,
        };
        RenderOptions.SetBitmapScalingMode(overlay, BitmapScalingMode.HighQuality);
        grid.Children.Insert(1, overlay);
    }

    // how long the glass layers take to hand over to each other: a cut between two lit glasses reads as a flicker
    private const double GlassHandOverMs = 140, GlassReturnMs = 420;

    private static void SetRestGlassVisible(Grid grid, bool visible)
    {
        foreach (var rest in grid.Children.OfType<Image>().Where(IsRestGlass))
        {
            if (visible)
            {
                if (rest.Visibility == Visibility.Visible && rest.Opacity >= 0.999) continue;
                var from = rest.Visibility == Visibility.Visible ? rest.Opacity : 0;
                rest.Visibility = Visibility.Visible;
                rest.BeginAnimation(OpacityProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(GlassReturnMs))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                });
            }
            else
            {
                if (rest.Visibility != Visibility.Visible) continue;
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(GlassHandOverMs));
                fade.Completed += (_, _) =>
                {
                    // hidden once faded (it costs no frames), unless it was asked back meanwhile
                    if (rest.Opacity <= 0.001) rest.Visibility = Visibility.Hidden;
                };
                rest.BeginAnimation(OpacityProperty, fade);
            }
        }
    }

    /// <summary>Fades a glass overlay out and takes it off its grid once gone.</summary>
    private static void FadeOutGlass(Image overlay, double ms, Action? removed = null)
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        fade.Completed += (_, _) =>
        {
            (overlay.Parent as Grid)?.Children.Remove(overlay);
            removed?.Invoke();
        };
        overlay.BeginAnimation(OpacityProperty, fade);
    }
}
