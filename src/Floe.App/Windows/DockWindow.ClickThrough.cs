using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Windows;

public partial class DockWindow
{
    // A layered window lets clicks through wherever it draws nothing; a window DWM blends by its alpha takes every
    // click on its rectangle, the empty room above the capsule included, and WS_EX_TRANSPARENT does nothing for a
    // window that is not layered. So whenever the cursor is off the glass and off everything it draws to be clicked,
    // the DWM dock cuts its window down to a region round the bar (it is compact then, so nothing is drawn above
    // it), and takes the whole rectangle back the moment the cursor comes over them. Off the region the window
    // gets no mouse input at all, so the cursor is checked on a timer rather than from mouse events.

    private DispatcherTimer? _clickThroughTimer;
    private bool _clickThrough;
    private Int32Rect _clickRegion;
    private Int32Rect _decalRegion;
    private (Int32Rect Active, Int32Rect Click) _effectRegion;

    // the markings BuildCyberShape puts beside the bar, about 140 x 58, with room for the cross's corners as it turns: a
    // region cuts off whatever lies outside it
    private const double CyberDecalWidth = 140;
    private const double CyberDecalHeight = 58;
    private const double CyberDecalPad = 6;

    private void StartClickThrough()
    {
        if (!DwmDock || _clickThroughTimer is not null) return;
        _clickThroughTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        _clickThroughTimer.Tick += (_, _) => UpdateClickThrough();
        _clickThroughTimer.Start();
        UpdateClickThrough();
    }

    private void UpdateClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        if (_fullscreenHidden || _trayHidden || _dozeHidden || !IsVisible)
        {
            if (_clickThroughTimer is not null && _clickThroughTimer.Interval.TotalMilliseconds < 250)
            {
                _clickThroughTimer.Interval = TimeSpan.FromMilliseconds(250);
            }
            return;
        }
        // a drag, a held button or an open menu keep the window solid until they end
        bool solid = _isDragging || _menuOpen || Mouse.Captured is not null || CursorOverSolid();
        SetClickThrough(!solid);
    }

    private bool CursorOverSolid()
    {
        if (!ScreenInput.TryGetWindowRect(_hwnd, out var rect)) return false;
        var (x, y) = ScreenInput.GetCursorPosition();
        bool near = x >= rect.Left - 40 && x < rect.Right + 40 && y >= rect.Top - 40 && y < rect.Bottom + 40;
        // far from the dock a slow check is enough; near it, every frame, so the first click already lands
        _clickThroughTimer!.Interval = TimeSpan.FromMilliseconds(near ? 16 : 120);
        if (x < rect.Left || x >= rect.Right || y < rect.Top || y >= rect.Bottom) return false;

        Point point;
        try { point = PointFromScreen(new Point(x, y)); }
        catch (InvalidOperationException) { return false; } // not connected to a source yet
        return IsSolidAt(point);
    }

    // whether a point in window coordinates is on something the dock draws to be clicked
    private bool IsSolidAt(Point point)
    {
        // the glass, as drawn at the moment, but only the bar itself: the bulge it lifts toward the cursor is
        // decoration, and counting it let the dock swallow clicks meant for the window just above it
        var local = TranslatePoint(point, Root);
        if (local.Y >= RestTop - 2 && _glass.Data is { } shape && PresentationSource.FromVisual(_glass) is not null
            && shape.FillContains(TranslatePoint(point, _glass), 1, ToleranceType.Absolute)) return true;

        // the icons and buttons, magnified ones above the capsule included; the layer itself has no background
        if (IconLayer.InputHitTest(TranslatePoint(point, IconLayer)) is not null) return true;

        // the narrow gaps between magnified icons, so sliding along their tops does not drop the hover
        if (_currentBulge > 0.1 && HoverMaxScale > 1.01)
        {
            foreach (var slot in _slots)
            {
                var bounds = slot.Button.TransformToAncestor(Root).TransformBounds(new Rect(slot.Button.RenderSize));
                bounds.Inflate(6, 0);
                if (bounds.Contains(local)) return true;
            }
        }
        return false;
    }

    private void SetClickThrough(bool through)
    {
        if (!through)
        {
            if (!_clickThrough) return;
            _clickThrough = false;
            _clickRegion = default;
            _decalRegion = default;
            _effectRegion = default;
            WindowRegion.Clear(_hwnd);
            return;
        }

        // the bar as drawn now, a little room round it for its glow, down to the window's bottom for the shadow
        if (_glass.Data is not { } shape || PresentationSource.FromVisual(_glass) is null) return;
        var bar = _glass.TransformToAncestor(this).TransformBounds(shape.Bounds);
        var region = new Int32Rect(
            (int)Math.Floor((bar.Left - 16) * _dpi),
            (int)Math.Max(0, Math.Floor((bar.Top - 4 - FxRoomAbove) * _dpi)),
            0, 0);
        region.Width = (int)Math.Ceiling((bar.Right + 16) * _dpi) - region.X;
        region.Height = (int)Math.Ceiling(ActualHeight * _dpi) - region.Y;
        // the cyber markings join the region as their own rectangle, not as room right of the bar: the empty band
        // between the two keeps passing clicks on to whatever is under it
        var decal = GlassSettings.Cyber ? CyberDecalRegion() : default;
        // smoke that rises off an icon ended in a straight line at the bar's top, as if it had gone behind the window there
        var effects = (Active: EffectRegion(_activeFx?.Study is null ? null : _fxImage, region), Click: EffectRegion(_blackwallOverlay, region));
        if (_clickThrough && region == _clickRegion && decal == _decalRegion && effects == _effectRegion) return;
        _clickThrough = true;
        _clickRegion = region;
        _decalRegion = decal;
        _effectRegion = effects;
        var parts = new[] { region, decal, effects.Active, effects.Click }.Where(r => r.Width > 0 && r.Height > 0)
            .Select(r => (r.X, r.Y, r.X + r.Width, r.Y + r.Height)).ToArray();
        if (parts.Length > 1)
        {
            WindowRegion.SetRects(_hwnd, parts);
            return;
        }

        WindowRegion.SetRect(_hwnd, region.X, region.Y, region.X + region.Width, region.Y + region.Height);
    }

    // The room an icon's effect draws in above the bar, in the region's pixels. It would take the clicks meant for the
    // window under it, so it is given up while the cursor is close to it: the effect is cut short there, no click is lost.
    private Int32Rect EffectRegion(FrameworkElement? icon, Int32Rect bar)
    {
        const double pad = Effects.ActiveIcon.ActiveIconEffect.Pad;
        const int near = 28;
        if (icon is null || !icon.IsVisible || PresentationSource.FromVisual(icon) is null) return default;
        var room = icon.TransformToAncestor(this).TransformBounds(new Rect(-pad, -pad, icon.ActualWidth + (2 * pad), icon.ActualHeight + (2 * pad)));
        int left = (int)Math.Floor(room.Left * _dpi), top = (int)Math.Max(0, Math.Floor(room.Top * _dpi));
        int width = (int)Math.Ceiling(room.Right * _dpi) - left, height = bar.Y - top;
        if (width <= 0 || height <= 0 || !ScreenInput.TryGetWindowRect(_hwnd, out var window)) return default;
        var (x, y) = ScreenInput.GetCursorPosition();
        x -= window.Left;
        y -= window.Top;
        bool close = x >= left - near && x < left + width + near && y >= top - near && y < top + height + near;
        return close ? default : new Int32Rect(left, top, width, height);
    }

    // where the cyber decal is drawn, in the pixels the region works in, padded so no stroke on its edge is cut
    private Int32Rect CyberDecalRegion()
    {
        // a collapsed decal has no place: its stale offset used to leave a click-eating box at the window's left edge
        if (_cyberDecal.Visibility != Visibility.Visible || PresentationSource.FromVisual(_cyberDecal) is null) return default;
        var decal = _cyberDecal.TransformToAncestor(this).TransformBounds(new Rect(
            -CyberDecalPad,
            -CyberDecalPad,
            CyberDecalWidth + (2 * CyberDecalPad),
            CyberDecalHeight + (2 * CyberDecalPad)));
        return new Int32Rect(
            (int)Math.Floor(decal.Left * _dpi),
            (int)Math.Max(0, Math.Floor(decal.Top * _dpi)),
            (int)Math.Ceiling(decal.Width * _dpi),
            (int)Math.Ceiling(decal.Height * _dpi));
    }
}
