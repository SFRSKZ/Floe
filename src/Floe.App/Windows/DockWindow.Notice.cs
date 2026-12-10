using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Floe.App.Services;
using Floe.App.ViewModels;
using Floe.Core.Interop;
using Floe.Core.Models;

namespace Floe.App.Windows;

// The glass edition's small moves, taken from the cyber dock in its own language: a card that names the app asking
// for attention, the minute rolling in, the seconds rising along the clock's divider and a new track sliding in.
public partial class DockWindow
{
    private Popup? _notice;
    private Image? _noticeIcon;
    private TextBlock? _noticeName;
    private Border? _noticeCard;
    private TranslateTransform? _noticeLift;
    private System.Windows.Threading.DispatcherTimer? _noticeTimer;

    private static readonly Duration Soft = new(TimeSpan.FromMilliseconds(320));
    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>A glass card rises over the dock's first icon with the name of the app that asks for attention.</summary>
    private void ShowGlassNotice(DockItemViewModel item)
    {
        if (!IsVisible || !_shown || _fullscreenHidden || _slots.Count == 0) return;
        if (_notice is null)
        {
            _noticeIcon = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(_noticeIcon, BitmapScalingMode.HighQuality);
            _noticeName = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI"), MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis };
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(new TextBlock { Text = Loc.T("Yeni bildirim"), Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)), FontSize = 10.5, FontFamily = new FontFamily("Segoe UI") });
            lines.Children.Add(_noticeName);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_noticeIcon);
            row.Children.Add(lines);
            _noticeLift = new TranslateTransform();
            // the tooltip's glass card, a size up
            _noticeCard = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x1B, 0x1C, 0x22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 7, 14, 7),
                Child = row,
                RenderTransform = _noticeLift,
            };
            _notice = new Popup
            {
                AllowsTransparency = true, Placement = PlacementMode.Top, StaysOpen = true, IsHitTestVisible = false,
                VerticalOffset = -14, Child = _noticeCard,
            };
            _noticeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
            _noticeTimer.Tick += (_, _) => HideGlassNotice();
            Closed += (_, _) => { _noticeTimer.Stop(); _notice.IsOpen = false; };
        }

        _noticeIcon!.Source = item.Icon;
        _noticeName!.Text = item.Name;
        if (DockSettings.Edge != DockEdge.Bottom) ShowUprightPopup(_notice, DockAnchor(_slots[0].Center), 14);
        else
        {
            _notice.Placement = PlacementMode.Top;
            _notice.HorizontalOffset = 0;
            _notice.VerticalOffset = -14;
            _notice.PlacementTarget = _slots[0].Button;
            _notice.IsOpen = true;
        }

        _noticeCard!.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Soft) { EasingFunction = EaseOut });
        _noticeLift!.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, Soft) { EasingFunction = EaseOut });
        _noticeTimer!.Stop();
        _noticeTimer.Start();
    }

    private void HideGlassNotice()
    {
        _noticeTimer?.Stop();
        if (_notice is not { IsOpen: true }) return;
        var fade = new DoubleAnimation(0, Soft) { EasingFunction = EaseOut };
        fade.Completed += (_, _) => { if (_noticeCard!.Opacity < .01) _notice.IsOpen = false; };
        _noticeCard!.BeginAnimation(OpacityProperty, fade);
        _noticeLift!.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, Soft) { EasingFunction = EaseOut });
    }

    /// <summary>The new minute rises into place instead of switching.</summary>
    private void RollClock()
    {
        if (_clockTime.RenderTransform is not TranslateTransform lift)
        {
            lift = new TranslateTransform();
            _clockTime.RenderTransform = lift;
        }

        lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, Soft) { EasingFunction = EaseOut });
        _clockTime.BeginAnimation(OpacityProperty, new DoubleAnimation(.15, 1, Soft) { EasingFunction = EaseOut });
    }

    private LinearGradientBrush? _secondsFill;

    /// <summary>The divider beside the clock fills from the bottom as the minute runs, and drains when it turns.</summary>
    private void ShowGlassSeconds(DateTime now)
    {
        if (_secondsFill is null)
        {
            var lit = Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF);
            var dim = Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF);
            _secondsFill = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
            _secondsFill.GradientStops.Add(new GradientStop(lit, 0));
            _secondsFill.GradientStops.Add(new GradientStop(lit, 0));
            _secondsFill.GradientStops.Add(new GradientStop(dim, 0));
            _secondsFill.GradientStops.Add(new GradientStop(dim, 1));
        }

        // a theme change paints the divider again; take it back
        if (!ReferenceEquals(_clockDivider.Fill, _secondsFill)) _clockDivider.Fill = _secondsFill;

        double to = (now.Second + 1) / 60.0;
        double from = now.Second / 60.0;
        // one second's sweep, so it climbs smoothly; the turn of the minute drops it back to empty
        foreach (var stop in new[] { _secondsFill.GradientStops[1], _secondsFill.GradientStops[2] })
            stop.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(from, to, TimeSpan.FromSeconds(1)));
    }

    // the cyber themes paint their own divider, so only the brush is let go
    private void ClearGlassSeconds() => _secondsFill = null;

    /// <summary>A new track's title and artist slide in from the side.</summary>
    private void SlideTrackIn()
    {
        foreach (var text in new[] { _mediaTitle, _mediaArtist })
        {
            if (text.RenderTransform is not TranslateTransform shift)
            {
                shift = new TranslateTransform();
                text.RenderTransform = shift;
            }

            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(12, 0, Soft) { EasingFunction = EaseOut });
            text.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Soft) { EasingFunction = EaseOut });
        }
    }

    // Windows' own notification mark: an app that flashes its taskbar button gets its icon marked, and the mark
    // stays until the app is brought forward or closed. Several apps can be marked at once.
    private readonly HashSet<string> _attention = new(StringComparer.OrdinalIgnoreCase);
    private int _shellHookMessage;
    private const int ShellFlash = 0x8006; // HSHELL_FLASH
    private static readonly Color AttentionAmber = Color.FromRgb(0xFF, 0xA9, 0x3A);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterShellHookWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool DeregisterShellHookWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    /// <summary>Listens for the same flash the taskbar turns orange on.</summary>
    private void WatchFlashes()
    {
        _shellHookMessage = RegisterWindowMessage("SHELLHOOK");
        if (_shellHookMessage == 0 || !RegisterShellHookWindow(_hwnd))
        {
            _shellHookMessage = 0;
            Log("shell hook unavailable: no flash marks");
            return;
        }

        var hwnd = _hwnd;
        Closed += (_, _) => DeregisterShellHookWindow(hwnd);
    }

    private bool HandleShellHook(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (_shellHookMessage == 0 || msg != _shellHookMessage) return false;
        if (wParam.ToInt64() == ShellFlash) MarkAttention(lParam);
        return true;
    }

    private void MarkAttention(IntPtr hwnd)
    {
        var info = ScreenInput.GetWindowInfo(hwnd);
        if (string.IsNullOrEmpty(info.ProcessName)) return;
        foreach (var slot in _slots)
        {
            var item = slot.Item;
            if (!item.IsRunning || !AppMatcher.Matches(item, info.ProcessName, info.Path, info.AppId)) continue;
            // the app in front is already being looked at; Windows does not mark it either
            if (AppMatcher.Matches(item, _activeProcess, _activePath, _activeAppId)) return;
            if (_attention.Add(item.Key))
            {
                Log($"flash {item.Name}");
                UpdateDots();
            }

            return;
        }
    }

    /// <summary>
    /// The mark itself: an amber plate behind the icon that blinks a few times and then stays, and the running dot
    /// grown into an amber bar, like a flashing taskbar button.
    /// </summary>
    private void ShowAttention(IconSlot slot, bool on)
    {
        var tint = GlassSettings.Cyber ? CyberLook.Current.Strip : AttentionAmber;
        if (!on)
        {
            if (slot.Attention is { } plate)
            {
                plate.BeginAnimation(OpacityProperty, null);
                plate.Visibility = Visibility.Collapsed;
            }

            slot.Dot.Width = 4;
            slot.Dot.Fill = _runningDotBrush;
            return;
        }

        slot.Dot.Width = 14;
        slot.Dot.Fill = new SolidColorBrush(tint);
        if (slot.Attention is null && slot.Button.Content is Grid grid)
        {
            slot.Attention = new Border
            {
                Margin = new Thickness(-4),
                CornerRadius = new CornerRadius(10),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            Panel.SetZIndex(slot.Attention, -10);
            grid.Children.Add(slot.Attention);
        }

        if (slot.Attention is not { } mark || mark.Visibility == Visibility.Visible) return;
        mark.Background = new SolidColorBrush(Color.FromArgb(0x4D, tint.R, tint.G, tint.B));
        mark.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, tint.R, tint.G, tint.B));
        mark.BorderThickness = new Thickness(1);
        mark.Visibility = Visibility.Visible;
        var blink = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
        for (var i = 0; i < 3; i++)
        {
            blink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds((i * 900) + 300))));
            blink.KeyFrames.Add(new LinearDoubleKeyFrame(0.2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds((i * 900) + 750))));
        }

        blink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3000))));
        mark.Opacity = 0;
        mark.BeginAnimation(OpacityProperty, blink);
    }
}
