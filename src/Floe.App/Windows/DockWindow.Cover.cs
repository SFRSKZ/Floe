using System.Windows;
using Floe.App.Effects.Cover;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>The crystal and record looks of the glass dock's song card (see <see cref="CoverCard"/>).</summary>
public partial class DockWindow
{
    private readonly CoverCard _coverCard = new() { Visibility = Visibility.Collapsed };
    private CoverStyle _appliedCover;

    /// <summary>One of the drawn looks shows the cover; a card without its shaders falls back to the classic one.</summary>
    private static bool CoverFxOn => !GlassSettings.Cyber && GlassSettings.Cover != CoverStyle.Classic && !NoFx.Contains("cover") && CoverEffect.IsAvailable;

    private void InitializeCover()
    {
        GlassSettings.Changed += OnCoverSettingChanged;
        Closed += (_, _) =>
        {
            GlassSettings.Changed -= OnCoverSettingChanged;
            _coverCard.Open = false;
        };
        ApplyCyberMedia();
    }

    private void OnCoverSettingChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (_appliedCover == (CoverFxOn ? GlassSettings.Cover : CoverStyle.Classic)) return;
        ApplyCyberMedia();
        // the card's width changed: the window and the dock are measured again from it
        RebuildIcons();
        EnsureAnimation();
    });

    private void ApplyCoverCard()
    {
        _appliedCover = CoverFxOn ? GlassSettings.Cover : CoverStyle.Classic;
        _coverCard.ButtonsAt = MediaWidth - CoverBleed.Left - (MediaButton * 3 * MediaButtonScale) - 4;
        _coverCard.Look = _appliedCover;
        CubesIntroVisual.SlotWidth = MediaWidth;
        CubesIntroVisual.Cover = _appliedCover;
    }
}
