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

    private readonly DispatcherTimer _previewHideTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _previewHideHooked;

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        var moveStart = Stopwatch.GetTimestamp();
        try
        {
            MouseMoveCore(e);
        }
        finally
        {
            PerfMoves++;
            PerfMoveMs += (Stopwatch.GetTimestamp() - moveStart) * 1000.0 / Stopwatch.Frequency;
        }
    }

    private void MouseMoveCore(MouseEventArgs e)
    {
        if (_isDragging)
        {
            return;
        }

        var position = e.GetPosition(Root);
        if (!IsOverHoverArea(position))
        {
            if (_targetBulge != 0 || _hoveredIndex != -1)
            {
                LeaveHover();
            }
            return;
        }

        // the taskbar's root is wider than its window and starts left of 0: the icons there would all read as x = 0
        _targetHoverX = TaskbarOn ? Math.Clamp(position.X, BarLeft, BarRight) : Math.Min(_windowWidth, Math.Max(0, position.X));
        _targetBulge = MaxBulge;
        _targetDockScale = FullScale;
        SetIconsDimmed(false);
        EnsureAnimation();
        UpdateHoveredIcon();
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        LeaveHover();
    }

    private bool IsOverHoverArea(Point position)
    {
        var active = _targetBulge > 0;
        var margin = (active ? 12.0 : 6.0) / _dockScale;
        var left = _capsuleLeft - margin;
        var right = _capsuleLeft + _capsuleWidth + margin;
        var top = active
            ? Math.Max(0, RestTop - (EffectiveBulge * BulgeProfile(position.X - _currentHoverX)))
            : RestTop;

        if (position.X >= left && position.X <= right
            && position.Y >= top - margin && position.Y <= RestTop + RestBarHeight + margin)
        {
            return true;
        }

        if (active && HoverMaxScale > 1.01)
        {
            foreach (var slot in _slots)
            {
                var bounds = slot.Button.TransformToAncestor(Root).TransformBounds(new Rect(slot.Button.RenderSize));
                bounds.Inflate(margin, margin);
                if (bounds.Contains(position)) return true;
            }
        }

        return false;
    }

    private void LeaveHover()
    {
        if (_menuOpen)
        {
            return;
        }

        _targetBulge = 0;
        _targetDockScale = CompactScale;
        SetIconsDimmed(true);
        _hoveredIndex = -1;
        _tooltipTimer.Stop();
        _tooltip.IsOpen = false;

        // the preview may still be under the cursor just above the dock
        StartPreviewHideTimer();
        EnsureAnimation();
    }

    private int FindHoveredIndex()
    {
        var index = -1;
        var best = double.MaxValue;
        for (var i = 0; i < _slots.Count; i++)
        {
            var distance = Math.Abs(_currentHoverX - RestCenter(_slots[i]));
            if (distance < best && distance <= IconBox)
            {
                best = distance;
                index = i;
            }
        }

        return index;
    }

    private void UpdateHoveredIcon()
    {
        var index = FindHoveredIndex();
        if (index == _hoveredIndex)
        {
            return;
        }

        _hoveredIndex = index;
        _tooltip.IsOpen = false;
        HidePreview();
        _tooltipTimer.Stop();

        if (index >= 0 && _iconMenu?.IsVisible != true)
        {
            _tooltipTimer.Start();
        }
    }

    private void HidePreview()
    {
        _previewHideTimer.Stop();
        _preview?.Close3();
    }

    // ticks the cursor has been off both the dock and the preview
    private int _previewAway;

    private void StartPreviewHideTimer()
    {
        if (_preview?.IsVisible != true)
        {
            return;
        }

        _previewAway = 0;
        _previewHideTimer.Start();
    }

    // Runs for as long as the preview is up: a single look used to stop for good when the cursor happened to be
    // over the dock, and the preview then stayed open after the cursor left.
    private void FinishPreviewHide()
    {
        if (_preview?.IsVisible != true)
        {
            _previewHideTimer.Stop();
            return;
        }

        if (_menuOpen || CursorOverDock() || _preview.IsCursorOver)
        {
            _previewAway = 0;
            return;
        }

        // the way up from the icon to the preview crosses the gap between them
        if (++_previewAway < 3) return;
        HidePreview();
    }

    // high enough above the icon to clear the cyber scan frame round the lifted icon
    private double PreviewGap => GlassSettings.Cyber ? 34 : 18;

    private void ShowPreview(IconSlot slot)
    {
        if (_preview is null)
        {
            var preview = new PreviewWindow();
            _preview = preview;
            // something closed it (Alt+F4 on it, the shell closing windows): the next hover makes a new one instead of
            // calling Show on a closed window, which threw on the timer
            preview.Closed += (_, _) =>
            {
                if (ReferenceEquals(_preview, preview)) _preview = null;
            };
            _preview.MouseLeave += (_, _) => StartPreviewHideTimer();
            _preview.WindowActivated += HidePreview;
            _preview.SourcesGone += HidePreview;
            _preview.SourcesChanged += () =>
            {
                if (_previewSlot is { } shown) PlacePopover(preview, DockAnchor(shown.Center), SettingsWindow.GetWorkArea(this), PreviewGap);
            };
            // the timer outlives a closed preview: hooked once, or a remade preview would count away twice as fast
            if (!_previewHideHooked)
            {
                _previewHideHooked = true;
                _previewHideTimer.Tick += (_, _) => FinishPreviewHide();
            }
        }

        _previewSlot = slot;
        _preview.Show();
        _preview.ShowFor(slot.Item.Windows);

        PlacePopover(_preview, DockAnchor(slot.Center), SettingsWindow.GetWorkArea(this), PreviewGap);
        StartPreviewHideTimer();
    }

    private void ShowTooltip()
    {
        _tooltipTimer.Stop();
        if (_hoveredIndex < 0 || _hoveredIndex >= _slots.Count || _iconMenu?.IsVisible == true || _dragSlot is not null)
        {
            return;
        }

        var slot = _slots[_hoveredIndex];

        if (slot.Item.Windows.Count > 0)
        {
            ShowPreview(slot);
            return;
        }

        if (GlassSettings.Cyber) return; // the scan card names it

        _tooltipText.Text = slot.Item.Name;
        if (DockSettings.Edge != DockEdge.Bottom)
        {
            // a popup tied to a turned icon would turn its text with it: off the bottom edge it is placed on the screen
            ShowUprightPopup(_tooltip, DockAnchor(slot.Center), 10);
            return;
        }

        _tooltip.Placement = PlacementMode.Top;
        _tooltip.VerticalOffset = -10;
        _tooltip.PlacementTarget = slot.Button;
        _tooltip.IsOpen = true;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_tooltip.Child is FrameworkElement child)
            {
                _tooltip.HorizontalOffset = -(child.ActualWidth - slot.Button.ActualWidth) / 2;
            }
        });
    }

    /// <summary>The benchmark's cursor: hovers window x as a mouse move would, without the tooltip.</summary>
    internal void BenchHover(double x)
    {
        _targetHoverX = Math.Min(_windowWidth, Math.Max(0, x));
        _targetBulge = MaxBulge;
        _targetDockScale = FullScale;
        SetIconsDimmed(false);
        EnsureAnimation();
    }

    internal double BenchWidth => _windowWidth;

    public void PreviewHover(double capsuleX)
    {
        _dockScale = _targetDockScale = 1;
        _rootScale.ScaleX = 1;
        _rootScale.ScaleY = 1;
        _currentHoverX = _targetHoverX = _restCapsuleLeft + Math.Min(_capsuleWidth, Math.Max(0, capsuleX));
        _currentBulge = _targetBulge = MaxBulge;
        var scales = ComputeScales(_currentHoverX);
        UpdateCapsule(scales);
        ApplyLayout(scales);
        UpdateShape();
        // --cube-time=S plays the Tron cube mound for S seconds, so a still shows it flowing and scattering
        var cubeTime = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--cube-time=", StringComparison.OrdinalIgnoreCase))?["--cube-time=".Length..];
        if (double.TryParse(cubeTime, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
        {
            for (var t = 0.0; t < seconds; t += 1.0 / 60) UpdateTronCubes(1.0 / 60);
        }

        _hoveredIndex = FindHoveredIndex();
        if (_hoveredIndex >= 0)
        {
            _currentGlowColor = _targetGlowColor = _slots[_hoveredIndex].Item.Glow;
        }

        UpdateGlow();
    }

    public void PreviewAura(string processName)
    {
        _activeProcess = processName;
        UpdateAura();
        _lockMark.Settle();
        UpdateLayout(); // the still render is taken before the next layout pass would place the lock
        Log($"preview aura idx={_activeIndex} effect={AuraSettings.ActiveEffect}");
    }

}
