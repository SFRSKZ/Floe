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
using Floe.App.Services;
using Floe.App.ViewModels;
using Floe.Core.Interop;
using Floe.Core.Models;
using Floe.Core.Services;

namespace Floe.App.Windows;

public partial class DockWindow
{

    private void HideTimer_Tick(object? sender, EventArgs e)
    {
        // a dock the tray or a full-screen app took away is not on screen at all: nothing to slide
        if (!AutoHideOn || _hwnd == IntPtr.Zero || !IsVisible || _fullscreenHidden)
        {
            return;
        }

        if (!ScreenInput.TryGetWindowRect(_hwnd, out var rect))
        {
            return;
        }

        var (cursorX, cursorY) = ScreenInput.GetCursorPosition();

        if (!_shown)
        {
            if (CursorAtDockEdge(cursorX, cursorY, AppBarBounds))
            {
                ShowDock();
            }

            return;
        }

        // something is being done on the dock: a menu, the settings, a held icon, a window preview
        if (_menuOpen || _settingsOpen || _isDragging || Mouse.Captured is not null || _preview is { IsVisible: true })
        {
            _outsideTicks = 0;
            return;
        }

        var bar = DockHoverBounds(rect);
        var inside = cursorX >= bar.Left - 12 && cursorX <= bar.Right + 12
            && cursorY >= bar.Top - 12 && cursorY <= bar.Bottom + 12;
        if (inside)
        {
            _outsideTicks = 0;
            return;
        }

        _outsideTicks++;
        if (_outsideTicks >= 5)
        {
            HideDock();
        }
    }

    private void ShowDock()
    {
        if (_shown)
        {
            return;
        }

        _shown = true;
        UpdateEffectVisibility();
        if (TaskbarOn) PutDockUnderVisualizer();
        else _visualizerWindow?.PlaceBelowDock(UnderDock);
        _outsideTicks = 0;
        if (ParticleShow()) return;
        AnimateDockToEdge(shown: true);
    }

    private void HideDock()
    {
        if (!_shown)
        {
            return;
        }

        _shown = false;
        Log("autohide slid the dock away");
        UpdateEffectVisibility();
        if (ParticleHide()) return;
        AnimateDockToEdge(shown: false);
    }

    /// <summary>The dock slides away: asked for at startup (--autohide) or picked in the settings.</summary>
    private bool AutoHideOn => AutoHide || DockSettings.AutoHide;

    // follows the setting: the edge poll runs only while the dock may slide away, and a dock that may no longer
    // hide comes back
    private void ApplyAutoHide()
    {
        var on = AutoHideOn;
        if (on == _hideTimer.IsEnabled)
        {
            return;
        }

        Log($"autohide {(on ? "on" : "off")}");
        _outsideTicks = 0;
        if (on)
        {
            _hideTimer.Start();
        }
        else
        {
            _hideTimer.Stop();
            ShowDock();
        }

        // the reserved strip goes with the hiding, or an empty band would stay under every window
        Reposition();
    }

    private void AnimateDockToEdge(bool shown)
    {
        var horizontal = DockSettings.Edge is DockEdge.Bottom or DockEdge.Top;
        var animation = new System.Windows.Media.Animation.DoubleAnimation(EdgeOffset(shown), TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
        };
        BeginAnimation(horizontal ? TopProperty : LeftProperty, animation);
    }

    private double DockScale
    {
        get
        {
            var scale = ScreenInput.GetDpiScale(_hwnd);
            return scale > 0 ? scale : 1.0;
        }
    }

    private bool CursorOverDock()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (!ScreenInput.TryGetWindowRect(_hwnd, out var rect))
        {
            return false;
        }

        var (x, y) = ScreenInput.GetCursorPosition();
        var bar = DockHoverBounds(rect);
        return x >= bar.Left - 6 && x <= bar.Right + 6 && y >= bar.Top - 10 && y <= bar.Bottom + 6;
    }

    private void Reposition()
    {
        UpdateMonitor();
        FitTaskbarToMonitor();

        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);
        ApplyDockOrientation();
        EnsureAppBar();
        UpdateLayout();
        PositionWindowAtEdge(_shown);
        if (BenchTop is { } benchTop) Top = benchTop;
        if (BenchLeft is { } benchLeft) Left = benchLeft;
    }

    private void CenterOnMonitor()
    {
        if (_monitorInfo.Monitor.Right <= _monitorInfo.Monitor.Left) return;
        ApplyDockOrientation();
        UpdateLayout();
        PositionWindowAtEdge(_shown);
    }

    private void ApplyDockOrientation()
    {
        var edge = DockSettings.Edge;

        // this runs on every relayout, and a new transform would measure the whole dock again
        if (_orientedEdge != edge)
        {
            _orientedEdge = edge;
            // The whole stage (glass, icons, sections, the effect layers over them) is laid out as the bottom dock
            // and turned onto its edge, so its foot always meets the screen: mirrored for the top, a quarter turn
            // for a side. The dock still scales about the middle of that foot.
            Stage.LayoutTransform = EdgeTurn(edge);
        }

        // and every icon and every piece of text is turned back, so it reads upright on any edge
        ApplyUpright(edge);

        Root.Width = _windowWidth;
        Root.Height = WindowHeight;
        var vertical = edge is DockEdge.Left or DockEdge.Right;
        Width = vertical ? WindowHeight : _windowWidth;
        Height = vertical ? _windowWidth : WindowHeight;
    }

    private void PositionWindowAtEdge(bool shown)
    {
        var monitor = _monitorInfo.Monitor;
        if (monitor.Right <= monitor.Left || monitor.Bottom <= monitor.Top) return;

        var edge = DockSettings.Edge;
        var scale = DockScale;
        var vertical = edge is DockEdge.Left or DockEdge.Right;
        if (vertical)
        {
            Top = (monitor.Top / scale) + (((monitor.Bottom - monitor.Top) / scale - Height) / 2);
            Left = EdgeOffset(shown);
        }
        else
        {
            Left = (monitor.Left / scale) + (((monitor.Right - monitor.Left) / scale - Width) / 2);
            Top = EdgeOffset(shown);
        }
    }

    // Where the window stands across its edge. The bottom edge keeps the dock's own measures, so the free room under
    // the bar stays and the scale of a compact dock does not move it; the other edges keep a margin off the screen.
    private double EdgeOffset(bool shown)
    {
        var anchor = AppBarBounds;
        var bar = CapsuleWindowBounds();
        var scale = DockScale;
        var edge = DockSettings.Edge;
        if (edge == DockEdge.Bottom && TaskbarOn)
        {
            // the root scales about its bottom middle: the bar's bottom lands on the screen's edge, its top hides
            // TriggerShow above it when it slides away
            var edgeY = anchor.Bottom / scale;
            return shown
                ? edgeY - Height + (ShadowRoom * TaskbarScale)
                : edgeY - TriggerShow - Height + ((Height - RestTop) * TaskbarScale);
        }

        if (edge == DockEdge.Bottom)
        {
            var bottom = anchor.Bottom / scale;
            return shown ? bottom - Height - BottomMargin + Sink + DockDrop : bottom - TriggerShow - RestTop;
        }

        return (edge, shown) switch
        {
            (DockEdge.Top, true) => (anchor.Top / scale) - bar.Top + BottomMargin,
            (DockEdge.Top, false) => (anchor.Top / scale) + TriggerShow - bar.Bottom,
            (DockEdge.Left, true) => (anchor.Left / scale) - bar.Left + BottomMargin,
            (DockEdge.Left, false) => (anchor.Left / scale) + TriggerShow - bar.Right,
            (DockEdge.Right, true) => (anchor.Right / scale) - bar.Right - BottomMargin,
            _ => (anchor.Right / scale) - TriggerShow - bar.Left,
        };
    }

    // The capsule along the edge and the whole window across it: icons bulge out of the capsule on hover.
    private ScreenInput.Rect DockHoverBounds(ScreenInput.Rect window)
    {
        var bar = CapsuleScreenBounds();
        return DockSettings.Edge is DockEdge.Left or DockEdge.Right
            ? new ScreenInput.Rect { Left = window.Left, Right = window.Right, Top = bar.Top, Bottom = bar.Bottom }
            : new ScreenInput.Rect { Left = bar.Left, Right = bar.Right, Top = window.Top, Bottom = window.Bottom };
    }

    private bool CursorAtDockEdge(int cursorX, int cursorY, ScreenInput.Rect monitor)
    {
        var half = (int)Math.Ceiling((_capsuleWidth * DockScale) / 2) + 8;
        var centerX = monitor.Left + ((monitor.Right - monitor.Left) / 2);
        var centerY = monitor.Top + ((monitor.Bottom - monitor.Top) / 2);
        return DockSettings.Edge switch
        {
            DockEdge.Top => cursorY <= monitor.Top + TriggerPx && Math.Abs(cursorX - centerX) <= half,
            DockEdge.Left => cursorX <= monitor.Left + TriggerPx && Math.Abs(cursorY - centerY) <= half,
            DockEdge.Right => cursorX >= monitor.Right - TriggerPx && Math.Abs(cursorY - centerY) <= half,
            _ => cursorY >= monitor.Bottom - TriggerPx && Math.Abs(cursorX - centerX) <= half,
        };
    }

    private Rect CapsuleWindowBounds()
    {
        var geometry = _glass.Data;
        if (geometry is null || geometry.Bounds.IsEmpty)
        {
            return new Rect(_capsuleLeft, RestTop, _capsuleWidth, RestBarHeight);
        }

        try
        {
            return _glass.TransformToAncestor(this).TransformBounds(geometry.Bounds);
        }
        catch (InvalidOperationException)
        {
            return new Rect(_capsuleLeft, RestTop, _capsuleWidth, RestBarHeight);
        }
    }

    private ScreenInput.Rect CapsuleScreenBounds()
    {
        try
        {
            var bounds = CapsuleWindowBounds();
            var topLeft = PointToScreen(bounds.TopLeft);
            var bottomRight = PointToScreen(bounds.BottomRight);
            return new ScreenInput.Rect
            {
                Left = (int)Math.Floor(topLeft.X),
                Top = (int)Math.Floor(topLeft.Y),
                Right = (int)Math.Ceiling(bottomRight.X),
                Bottom = (int)Math.Ceiling(bottomRight.Y),
            };
        }
        catch (InvalidOperationException)
        {
            return _monitorInfo.Monitor;
        }
    }

    // Windows' taskbar is out of the way: hidden by the dock (as the preference in effect says) or by anyone else
    private static bool TaskbarGone => App.HidesTaskbar || TaskbarController.IsHidden();

    /// <summary>
    /// What the dock, its visualizer and its slide-in trigger stand on, in physical pixels: the strip the app bar
    /// holds, or without one the monitor down to Windows' taskbar while that one shows, so nothing is pinned to the
    /// screen's physical bottom underneath a visible taskbar.
    /// </summary>
    private ScreenInput.Rect AppBarBounds
        => DockFloor.Resolve(_monitorInfo.Monitor, _monitorInfo.Work, _appBar?.AppliedRect ?? default, TaskbarGone, DockSettings.Edge);

    /// <summary>The benchmark parks its dock here (DIP), off every screen, so it never covers the real one.</summary>
    internal static double? BenchLeft { get; set; }

    internal static double? BenchTop { get; set; }

    /// <summary>
    /// The fast dock, now the only one: a plain window DWM blends by its alpha instead of a layered one, so frames
    /// stay on the GPU; clicks off the glass pass through (DockWindow.ClickThrough.cs). FLOE_DWM_DOCK=0 brings back
    /// the old layered window. Read once, when the dock is built: a window cannot switch between the two.
    /// </summary>
    internal static bool DwmDock { get; private set; }

    private static bool WantsDwmDock() => Environment.GetEnvironmentVariable("FLOE_DWM_DOCK") != "0";

    private void UpdateMonitor()
    {
        _monitor = ScreenInput.GetMonitorForWindow(_hwnd);
        if (ScreenInput.TryGetMonitorInfo(_monitor, out var info))
        {
            _monitorInfo = info;
            return;
        }

        _monitorInfo = new ScreenInput.MonitorInfo
        {
            Monitor = new ScreenInput.Rect
            {
                Left = 0,
                Top = 0,
                Right = ScreenInput.PrimaryScreenWidth,
                Bottom = ScreenInput.PrimaryScreenHeight,
            },
        };
    }

    private void EnsureAppBar()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        if (ReserveScreenSpace && !AutoHideOn)
        {
            _appBar ??= new AppBar();
            ApplyAppBarPosition();
        }
        else
        {
            // a dock that slides away keeps no strip: windows use the whole screen and it comes up over them
            _appBar?.Remove();
        }
    }

    private void ApplyAppBarPosition()
    {
        if (_appBar is null || _hwnd == IntPtr.Zero || AutoHideOn)
        {
            return;
        }

        if (!_appBar.IsRegistered && !_appBar.Register(_hwnd))
        {
            return;
        }

        if (_monitorInfo.Monitor.Bottom <= _monitorInfo.Monitor.Top)
        {
            UpdateMonitor();
        }

        // Keep the reservation while a fullscreen app runs: fullscreen windows size to the
        // monitor rect anyway, and dropping it would re-layout every maximized window.
        // reserve up to the capsule's top as it rests: full size when the dock does not shrink, so maximized
        // windows end above it instead of under it
        var restTop = ((ShadowRoom + RestBarHeight) * CompactScale) + BottomMargin - Sink + 4 - DockDrop;
        // a dock that shrinks lets the windows come down to its small size, the visualizer strip having gone down with
        // it. Under the pointer both grow over the windows' foot: giving way each time would lay out every maximized
        // window anew at each pass of the pointer.
        var reserved = GlassSettings.Shrink
            ? ((ShadowRoom + RestBarHeight) * CompactScale) - DockSunk + 4
            : Math.Max((RestBarHeight + BottomMargin) * FullScale, restTop);
        var height = (int)Math.Round((TaskbarOn ? TaskbarHeight : reserved) * DockScale);
        _appBar.SetPosition(_monitorInfo.Monitor, height, DockSettings.Edge, TaskbarGone);
        if (IsLoaded)
        {
            UpdateLayout();
            PositionWindowAtEdge(_shown);
        }
    }

    private void OnDockSettingsChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnDockSettingsChanged));
            return;
        }

        // turning the full-screen hiding off brings a hidden dock back at once
        UpdateFullscreenState();
        ApplyTaskbarChange();
        ApplyAutoHide();

        // a new size: the dock grows or shrinks to it, and the visualizer strip follows
        _targetDockScale = IsMouseOver || _menuOpen ? FullScale : CompactScale;
        EnsureAnimation();
        ApplyVisualizerState();

        // the taskbar choice moves the reserved strip too, without a new edge
        if (_lastDockEdge == DockSettings.Edge)
        {
            ApplyAppBarPosition();
            return;
        }

        Log($"dock edge {_lastDockEdge} -> {DockSettings.Edge}");
        _lastDockEdge = DockSettings.Edge;
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);
        _tooltip.IsOpen = false;
        HidePreview();
        ApplyDockOrientation();
        if (_appBar is not null && _hwnd != IntPtr.Zero)
        {
            _appBar.Remove();
            _appBar.Register(_hwnd);
        }
        // a side has no song or weather: the row is laid out again, and the window takes its new length
        RebuildIcons();
        UpdateShape();
        Reposition();
        // the strip moves to the new edge now, not at the next poll
        ApplyVisualizerState();
    }


    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Window_PreviewMouseMove(this, e);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Window_MouseLeave(this, e);
    }

    private bool _snippingOverFullscreen;

    private void UpdateFullscreenState()
    {
        // the benchmark's dock stands off every screen: a full-screen app in front is no reason to hide it
        if (!IsLoaded || BenchLeft is not null)
        {
            return;
        }

        KeepTopmost();

        // ABN_FULLSCREENAPP is desktop-wide, so only honour it when the foreground app is on our monitor
        var fullscreen = DockSettings.HideOnFullscreen
            && (ScreenInput.IsForegroundFullscreen(_monitor)
                || (_appbarFullscreen && ScreenInput.GetForegroundMonitor() == _monitor && !ScreenInput.IsShellOverlayForeground()));
        if (!ScreenInput.IsForegroundFullscreen())
        {
            _appbarFullscreen = false;
        }

        if (fullscreen == _fullscreenHidden)
        {
            _snippingOverFullscreen = false;
            return;
        }

        // A full-screen game changing its display mode leaves no foreground window for a moment. Coming back
        // then puts the dock over the game in the middle of its switch: wait for a real window to take the front.
        if (!fullscreen && ScreenInput.GetForegroundHandle() == IntPtr.Zero)
        {
            return;
        }

        // The snipping frame lies over the full-screen app only while the picture is taken: the dock stays away, off
        // the game and out of the picture.
        if (!fullscreen && DockSettings.HideOnFullscreen && ScreenInput.IsSnippingFrameForeground(_monitor))
        {
            if (!_snippingOverFullscreen) Log("snipping frame over the full-screen app: the dock stays hidden");
            _snippingOverFullscreen = true;
            return;
        }

        _snippingOverFullscreen = false;
        _fullscreenHidden = fullscreen;
        CaptureReveal.Asleep = fullscreen;
        var foreground = ScreenInput.GetForegroundInfo();
        Log($"fullscreen hide={fullscreen} appbar={_appbarFullscreen} fg='{foreground.ProcessName}' title='{foreground.Title}'");

        if (fullscreen)
        {
            Hide();
        }
        else if (!_trayHidden)
        {
            // a dock put away from the tray stays away: leaving a full-screen app must not bring it back
            Show();
            Reposition();
            RefreshRunning();
        }

        // the display changes the game made while it ran are caught up on now that it has left
        if (!fullscreen && _displayRecoverPending) ScheduleDisplayRecover(TimeSpan.FromSeconds(1.5));
    }


    /// <summary>
    /// "Show desktop" (Win+D) raises the desktop window over the topmost band: the dock keeps its topmost bit but lies
    /// under the wallpaper. When the desktop takes the foreground, lift the dock again, and once more a moment later in
    /// case the shell raises the desktop after it has announced it.
    /// </summary>
    private void LiftOverDesktop()
    {
        if (!ScreenInput.IsDesktopForeground()) return;
        KeepTopmost(overDesktop: true);

        var again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        again.Tick += (_, _) =>
        {
            again.Stop();
            if (ScreenInput.IsDesktopForeground()) KeepTopmost(overDesktop: true);
        };
        again.Start();
    }

    /// <summary>
    /// Puts the dock back in the topmost band if it fell out. Placing a window under one that is not topmost takes it
    /// out of the band too, so a single misplaced z-order call left the dock behind every window until a restart.
    /// Checked on the fullscreen poll (once a second and on every foreground change); it costs one GetWindowLong.
    /// </summary>
    private void KeepTopmost(bool overDesktop = false)
    {
        if (_hwnd == IntPtr.Zero || !IsVisible || _fullscreenHidden) return;
        // the dock can also keep its topmost bit and still lie under an ordinary window: look at the real order too
        var active = ScreenInput.GetForegroundHandle();
        var covered = active != IntPtr.Zero && !WindowStyling.IsTopmost(active) && WindowStyling.IsAbove(active, _hwnd);
        if (!overDesktop && !covered && WindowStyling.IsTopmost(_hwnd)) return;

        var foreground = ScreenInput.GetForegroundInfo();
        var top = _visualizerWindow is { Showing: true } visualizer ? visualizer.TopHandle : IntPtr.Zero;
        Log($"{(overDesktop ? "desktop shown, lifting" : covered ? "covered by the active window, lifting" : "topmost lost, restoring")} fg='{foreground.ProcessName}' taskbar={TaskbarOn} vizTop={(top == IntPtr.Zero ? "none" : WindowStyling.IsTopmost(top) ? "topmost" : "not topmost")}");
        WindowStyling.BringToTop(_hwnd);
        _visualizerWindow?.PlaceBelowDock(UnderDock);
        if (TaskbarOn && top != IntPtr.Zero)
        {
            // on the taskbar the visualizer's top window lies over the dock
            WindowStyling.BringToTop(top);
            PutDockUnderVisualizer();
        }
    }
}
