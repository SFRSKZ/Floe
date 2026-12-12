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

    // Any icon can be carried: a pinned one to a new place or off the dock (unpinned), a running one off the dock to
    // close the app. A plain click on either still opens or switches to it (see DragEnd).
    private void DragStart(IconSlot slot, MouseButtonEventArgs e)
    {
        _dragSlot = slot;
        _dragStart = e.GetPosition(Stage); // the stage's own coordinates: the bottom dock's, on any edge
        _isDragging = false;
        Log($"dragStart {slot.Item.Name}");
        _tooltip.IsOpen = false;
        slot.Button.CaptureMouse();
    }

    private void DragMove(MouseEventArgs e)
    {
        if (_dragSlot is null)
        {
            return;
        }

        var position = e.GetPosition(Stage);
        if (!_isDragging)
        {
            if (Math.Abs(position.X - _dragStart.X) < 6 && Math.Abs(position.Y - _dragStart.Y) < 6)
            {
                return;
            }

            _isDragging = true;
            _tooltipTimer.Stop();
            HidePreview();
        }

        e.Handled = true;
        _dragX = position.X;
        _dragY = position.Y;
        _dragOut = OutOfDock(position);
        var current = _pinnedList.IndexOf(_dragSlot.Item);
        var target = ComputeDropIndex(position.X);
        // out of the dock far enough to let go of it: no gap, the others close up. A running icon has no place among
        // the pinned ones, so it opens no gap either and stays where it is until it leaves
        _dragGap = _dragOut || current < 0 ? -1 : target > current ? target - 1 : target;
        Canvas.SetZIndex(_dragSlot.Button, 1000);
        // off the dock it travels in its own window, as the dock's window ends at its frame; on it, in the dock (the
        // cyber themes carry it in the fx layer)
        _dragSlot.Button.Opacity = GlassSettings.Cyber || _dragOut ? 0 : 0.9;
        SetFxGhost(_dragOut ? null : _dragSlot, e.GetPosition(Root));
        CarryOffDock(_dragOut ? _dragSlot : null);
        EnsureAnimation();
    }

    // The icon off the dock: shown on the cursor with what letting go will do, hidden again once it is back on.
    private void CarryOffDock(IconSlot? slot)
    {
        if (slot is null)
        {
            _dragGhost?.Hide();
            return;
        }

        _dragGhost ??= new DragGhostWindow();
        if (_dragGhost.IsVisible)
        {
            _dragGhost.Follow();
            return;
        }

        // the icon as large as the dock draws it on this screen, whichever edge it stands on
        var a = slot.Button.PointToScreen(new Point(0, 0));
        var b = slot.Button.PointToScreen(new Point(IconBox, IconBox));
        var size = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        var label = Loc.T(slot.Item.IsPinned ? "Kaldır" : "Kapat");
        _dragGhost.Present(CardIcon(slot.Item) ?? slot.Item.Icon, size, label);
    }

    // The mouse taken away mid-drag (a window that grabs it, a lock screen): the icon goes back, nothing is done.
    private void DragLost(IconSlot slot)
    {
        if (!ReferenceEquals(_dragSlot, slot))
        {
            return;
        }

        _dragSlot = null;
        _isDragging = false;
        _dragOut = false;
        _dragGap = -1;
        SetFxGhost(null, default);
        CarryOffDock(null);
        Canvas.SetZIndex(slot.Button, 0);
        slot.Button.Opacity = 1;
        RefreshRunning();
    }

    private void DragEnd(MouseButtonEventArgs e)
    {
        if (_dragSlot is null)
        {
            return;
        }

        var slot = _dragSlot;
        _dragSlot = null;
        SetFxGhost(null, default);
        CarryOffDock(null);
        _dragOut = false;
        slot.Button.ReleaseMouseCapture();
        Canvas.SetZIndex(slot.Button, 0);
        slot.Button.Opacity = 1;
        _dragGap = -1;

        if (!_isDragging)
        {
            ActivateItem(slot.Item);
            return;
        }

        _isDragging = false;
        var position = e.GetPosition(Stage);

        if (OutOfDock(position))
        {
            // pinned: off the dock (a running app stays as its running icon, a closed one is gone); running only:
            // the app is asked to close, as the menu's Close does, so it can still ask to save
            if (slot.Item.IsPinned)
            {
                Log($"dragged out, unpin {slot.Item.Name}");
                Unpin(slot.Item);
            }
            else
            {
                Log($"dragged out, close {slot.Item.Name}");
                CloseApp(slot.Item);
                RefreshRunning();
            }

            return;
        }

        var current = _pinnedList.IndexOf(slot.Item);
        var target = ComputeDropIndex(position.X);
        if (current >= 0 && target != current && target != current + 1)
        {
            _pinnedList.RemoveAt(current);
            if (target > current)
            {
                target--;
            }

            target = Math.Clamp(target, 0, _pinnedList.Count);
            _pinnedList.Insert(target, slot.Item);
            SavePinned();
        }

        RefreshRunning();
    }

    // An icon let go out of the dock comes off it: pulled down past the icons, or lifted a full icon above the bar
    // onto the desktop. In the stage's coordinates, so the same on any edge.
    private static bool OutOfDock(Point position) => position.Y > IconBottom + (IconBox * 0.5) || position.Y < RestTop - IconBox;

    private int ComputeDropIndex(double x)
    {
        var index = 0;
        var pinnedCount = Math.Min(_pinnedList.Count, _slots.Count);
        for (var i = 0; i < pinnedCount; i++)
        {
            if (x > RestCenter(_slots[i]))
            {
                index = i + 1;
            }
        }

        return index;
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effects = PreferredEffect(e);
        // one line per drag: whether the dock sees it at all, and what it carries
        Log($"dragEnter effects={e.Effects} allowed={e.AllowedEffects} formats={string.Join(",", e.Data.GetFormats())}");
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);

        // held over the show-desktop button, any drag puts the windows away so it can land on the desktop;
        // nothing drops on the button itself
        if (OverShowDesktop(e))
        {
            _desktopDragOvers++;
            DesktopDragHover(true);
            e.Effects = DragDropEffects.None;
            if (_dropIndex >= 0)
            {
                _springTimer?.Stop();
                _dropIndex = -1;
                UpdateDropRing();
            }

            e.Handled = true;
            return;
        }

        DesktopDragHover(false);
        e.Effects = PreferredEffect(e);
        if (e.Effects != DragDropEffects.None)
        {
            _targetBulge = MaxBulge;
            _targetDockScale = FullScale;
            EnsureAnimation();

            var index = TaskbarOn ? FindTaskbarIndexAt(e.GetPosition(IconLayer).X) : FindIndexAt(e.GetPosition(Stage).X);
            if (index != _dropIndex)
            {
                _dropIndex = index;
                UpdateDropRing();
                RestartSpringLoad();
            }
        }

        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        _springTimer?.Stop();
        _dropIndex = -1;
        UpdateDropRing();
        // a leave also bubbles up when the drag goes from one part of the button to the next, with a drag over the new
        // part right behind it: only a leave nothing follows (out of the window, let go, cancelled) ends the hover
        if (_desktopDragHover)
        {
            var seen = _desktopDragOvers;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_desktopDragOvers == seen) DesktopDragHover(false);
            });
        }
    }

    private const double DesktopDragHoldMs = 500;
    private DispatcherTimer? _desktopDragTimer;
    private bool _desktopDragHover;
    private int _desktopDragOvers;

    private bool OverShowDesktop(DragEventArgs e)
        => _showDesktop.IsVisible && new Rect(_showDesktop.RenderSize).Contains(e.GetPosition(_showDesktop));

    // the button lights as under the cursor; held there a moment, it does what a click does, once per stay
    private void DesktopDragHover(bool on)
    {
        if (on == _desktopDragHover) return;
        _desktopDragHover = on;
        ShowDesktopHover(on);
        if (_desktopDragTimer is null)
        {
            _desktopDragTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DesktopDragHoldMs) };
            _desktopDragTimer.Tick += (_, _) =>
            {
                _desktopDragTimer.Stop();
                if (!_desktopDragHover) return;
                Log("drag held over show desktop");
                _desktopSlab.Pressed(true);
                DesktopController.ShowDesktop();
            };
        }

        _desktopDragTimer.Stop();
        if (on) _desktopDragTimer.Start();
    }

    // Spring-loading: holding a dragged file over a running app's icon brings its window
    // forward, so the file can be dropped straight into that window.
    private void RestartSpringLoad()
    {
        _springTimer ??= CreateSpringTimer();
        _springTimer.Stop();
        if (_dropIndex >= 0)
        {
            _springTimer.Start();
        }
    }

    private DispatcherTimer CreateSpringTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_dropIndex < 0 || _dropIndex >= _slots.Count)
            {
                return;
            }

            var slot = _slots[_dropIndex];
            if (slot.Item.Windows.Count == 0)
            {
                return;
            }

            var hwnd = slot.Item.Windows[0];
            var activated = WindowActivator.Activate(hwnd);
            Log($"spring-load {slot.Item.Name} -> {hwnd} ok={activated}");
            Bounce(slot);
        };
        return timer;
    }

    private int FindIndexAt(double windowX)
    {
        var index = -1;
        var best = double.MaxValue;
        for (var i = 0; i < _slots.Count; i++)
        {
            var distance = Math.Abs(windowX - RestCenter(_slots[i]));
            if (distance < best && distance <= IconBox)
            {
                best = distance;
                index = i;
            }
        }

        return index;
    }

    // On the taskbar the icons are not where the dock's rest layout puts them (the row is centred on the bar, or
    // follows the start button), so the icon under a drag is found from where each one is drawn.
    private int FindTaskbarIndexAt(double x)
    {
        var index = -1;
        var best = double.MaxValue;
        for (var i = 0; i < _slots.Count; i++)
        {
            var distance = Math.Abs(x - _slots[i].Center);
            if (distance < best && distance <= IconBox)
            {
                best = distance;
                index = i;
            }
        }

        return index;
    }

    private void UpdateDropRing()
    {
        if (GlassSettings.Cyber)
        {
            _dropRing.Visibility = Visibility.Collapsed;
            MarkCyberSlot(CyberDropSlot);
            return;
        }

        if (_dropIndex < 0 || _dropIndex >= _slots.Count)
        {
            _dropRing.Visibility = Visibility.Collapsed;
            return;
        }

        var slot = _slots[_dropIndex];
        Canvas.SetLeft(_dropRing, slot.Center - (_dropRing.Width / 2));
        Canvas.SetTop(_dropRing, (IconBottom - (IconBox / 2)) - (_dropRing.Height / 2));
        _dropRing.Visibility = Visibility.Visible;
    }

    private static DragDropEffects PreferredEffect(DragEventArgs e)
    {
        if (!HasDroppableData(e.Data))
        {
            return DragDropEffects.None;
        }

        var allowed = e.AllowedEffects & (DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        if (allowed == DragDropEffects.None)
        {
            return DragDropEffects.None;
        }

        return (allowed & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : allowed;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;

        // let go on the show-desktop button: the drag only meant to reach the desktop, nothing is pinned
        if (OverShowDesktop(e))
        {
            DesktopDragHover(false);
            _springTimer?.Stop();
            _dropIndex = -1;
            UpdateDropRing();
            return;
        }

        var paths = new List<string>();

        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] fileDrop)
        {
            paths.AddRange(fileDrop);
        }

        if (paths.Count == 0)
        {
            var raw = e.Data.GetData("Shell IDList Array");
            var bytes = raw switch
            {
                byte[] b => b,
                System.IO.MemoryStream ms => ms.ToArray(),
                _ => null,
            };

            if (bytes is not null)
            {
                paths.AddRange(ShellDropHelper.ParseIdListArray(bytes));
            }
        }

        Log($"drop: count={paths.Count} index={_dropIndex} formats={string.Join(",", e.Data.GetFormats())}");

        var dropItem = _dropIndex >= 0 && _dropIndex < _slots.Count ? _slots[_dropIndex].Item : null;
        _springTimer?.Stop();
        _dropIndex = -1;
        UpdateDropRing();

        // dropped on a specific icon: open the files with that app
        if (dropItem is not null && paths.Count > 0)
        {
            var target = AppLauncher.ResolveTarget(dropItem.App);
            const string appsFolder = "shell:AppsFolder\\";
            if (target.StartsWith(appsFolder, StringComparison.OrdinalIgnoreCase))
            {
                var ok = StoreAppActivator.ActivateForFiles(target[appsFolder.Length..], paths);
                Log($"drop: store app {dropItem.Name} ok={ok}");
                return;
            }

            if (!string.IsNullOrWhiteSpace(target) && !target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var path in paths)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = target, Arguments = $"\"{path}\"", UseShellExecute = true });
                    }
                    catch
                    {
                        // ignore individual failures
                    }
                }

                return;
            }
        }

        foreach (var path in paths)
        {
            PinPath(path);
        }
    }

    private static string DeriveAumidName(string aumid)
    {
        var core = aumid.Split('!')[0];
        var parts = core.Split('.');
        var last = parts.Length > 0 ? parts[^1] : core;
        var underscore = last.IndexOf('_');
        if (underscore > 0)
        {
            last = last[..underscore];
        }

        return string.IsNullOrWhiteSpace(last) ? aumid : last;
    }

    private static bool HasDroppableData(System.Windows.IDataObject data)
        => data.GetDataPresent(DataFormats.FileDrop)
           || data.GetDataPresent("Shell IDList Array")
           || data.GetDataPresent("FileNameW");

    private void PinPath(string path)
    {
        DockApp? app = null;
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();

        if (ext == ".lnk")
        {
            app = ShortcutReader.Read(path);

            // Store apps resolve to a protected WindowsApps exe that cannot be launched/iconed
            // directly; use the shortcut itself instead.
            var resolved = app?.Target ?? string.Empty;
            if (app is null
                || string.IsNullOrWhiteSpace(resolved)
                || resolved.Contains("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase))
            {
                app = new DockApp { Name = System.IO.Path.GetFileNameWithoutExtension(path), Target = path, IconPath = path };
            }
        }
        else if (System.IO.File.Exists(path))
        {
            app = new DockApp
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(path),
                Target = path,
                IconPath = path,
            };
        }
        else if (path.Length > 0 && !path.Contains('\\') && !path.Contains('/') && !path.Contains(':'))
        {
            // Start menu / UWP drag yields an AppUserModelID
            var shellTarget = "shell:AppsFolder\\" + path;
            app = new DockApp
            {
                Name = DeriveAumidName(path),
                Target = shellTarget,
                IconPath = shellTarget,
            };
        }

        Log($"pinpath '{path}' target='{app?.Target}'");

        if (app is null || string.IsNullOrWhiteSpace(app.Target))
        {
            return;
        }

        var vm = new DockItemViewModel(app, isPinned: true);
        if (string.IsNullOrWhiteSpace(vm.App.Target) || _pinned.ContainsKey(vm.Key))
        {
            Log($"pinpath skipped proc='{vm.ProcessName}'");
            return;
        }

        _pinnedList.Add(vm);
        _pinned[vm.Key] = vm;
        SavePinned();
        RefreshRunning();
    }

}
