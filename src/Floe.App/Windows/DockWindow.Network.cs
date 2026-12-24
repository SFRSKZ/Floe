using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Services;

namespace Floe.App.Windows;

/// <summary>The network under the ^: a left click opens the Windows quick settings, a right click the network settings.</summary>
public partial class DockWindow
{
    // wider than its slot: the gaps on both sides are its own, so the dock does not grow for it
    private const double NetworkWidth = 34;
    private const double NetworkHeight = 30;

    private readonly Grid _network = new() { Width = NetworkWidth, Height = NetworkHeight, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly NetworkGlyph _networkGlyph = new(NetworkWidth);
    private NetworkMonitor? _networkMonitor;

    private void InitializeNetwork()
    {
        _network.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        _network.RenderTransform = scale;
        _network.Children.Add(_networkGlyph);
        _network.MouseEnter += (_, _) => AnimateGlyph(scale, _networkGlyph, 1.1, 1);
        _network.MouseLeave += (_, _) => AnimateGlyph(scale, _networkGlyph, 1, 1);
        _network.MouseLeftButtonUp += (_, _) =>
        {
            var center = _network.PointToScreen(new Point(NetworkWidth / 2, NetworkHeight / 2));
            QuickSettings.OpenAt((int)Math.Round(center.X));
        };
        _networkGlyph.Awake = () => !_fullscreenHidden && !_trayHidden && !FxAsleep;
        _clockLayer.Children.Add(_network);

        // --net=<state> shows that state in a preview render; the still is taken with the burst halfway along the cable
        var args = Environment.GetCommandLineArgs();
        if (args.Any(a => a.StartsWith("--render=", StringComparison.OrdinalIgnoreCase)))
        {
            _networkGlyph.Still = 1.6;
            var name = args.FirstOrDefault(a => a.StartsWith("--net=", StringComparison.OrdinalIgnoreCase))?["--net=".Length..];
            ShowNetwork(NetworkState.Parse(name ?? "ethernet") ?? new NetworkState(NetworkLink.Ethernet, true, true));
            return;
        }

        _network.Visibility = Visibility.Hidden;
        _networkMonitor = new NetworkMonitor(state => Dispatcher.BeginInvoke(() =>
        {
            Log($"network: {state.Link} connected={state.Connected} online={state.Online} signal={state.Signal}");
            ShowNetwork(state);
        }));
        Closed += (_, _) => _networkMonitor?.Dispose();
    }

    private void ShowNetwork(NetworkState state)
    {
        _networkGlyph.State = state;
        _network.Visibility = Visibility.Visible;
        var title = state.Link == NetworkLink.Ethernet ? "Ethernet" : string.IsNullOrWhiteSpace(state.Name) ? "Wi-Fi" : state.Name;
        var detail = (state.Connected, state.Online) switch
        {
            (true, true) => Loc.T("İnternet erişimi"),
            (true, false) => Loc.T("İnternet yok"),
            _ => state.Link == NetworkLink.Ethernet ? Loc.T("Kablo takılı değil") : Loc.T("Bağlı değil"),
        };
        _network.ToolTip = title + Environment.NewLine + detail;
    }

    private void PaintNetwork()
    {
        var look = CyberLook.Current;
        if (Product.Br)
        {
            _networkGlyph.Paint(NetworkGlyphStyle.Br, CyberLook.Readable(look.Accent, look.Body), Color.FromRgb(0xFF, 0x4A, 0x2A), CyberLook.Readable(look.Strip, look.Body), look.Body);
        }
        else if (GlassSettings.Cyber)
        {
            _networkGlyph.Paint(NetworkGlyphStyle.Cyber, look.Ink, CyberLook.Readable(look.Accent, look.Body), look.Ink, look.Body);
        }
        else
        {
            var ink = LitPlateInk() ?? Colors.White;
            _networkGlyph.Paint(NetworkGlyphStyle.Glass, ink, Color.FromRgb(0xFF, 0xC5, 0x3D), ink, Colors.Black);
        }
    }

    private void OpenNetworkSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:network") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log($"network settings: {ex.Message}");
        }
    }
}
