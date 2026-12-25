using System.Diagnostics;
using System.Net.NetworkInformation;
using Windows.Networking.Connectivity;

namespace Floe.App.Services;

public enum NetworkLink
{
    Ethernet,
    Wifi,
}

/// <summary>
/// What the dock shows of the network: the kind of link, whether it is up, whether it reaches the internet, and for
/// Wi-Fi the signal in four steps (0 on a cable or when nothing is connected).
/// </summary>
public sealed record NetworkState(NetworkLink Link, bool Connected, bool Online, int Signal = 0, string? Name = null)
{
    /// <summary>Windows counts 0 to 5 bars; a connected link always shows at least one step.</summary>
    public static int Steps(int bars) => Math.Clamp((int)Math.Ceiling(bars * 4 / 5.0), 1, 4);

    /// <summary>With nothing connected: the link that was lost, else the cable where there is a port for one.</summary>
    public static NetworkState Down(NetworkLink? last, bool wired) =>
        new(last ?? (wired ? NetworkLink.Ethernet : NetworkLink.Wifi), false, false);

    /// <summary>A state by its preview name (<c>--net=</c>); null when there is none like it.</summary>
    public static NetworkState? Parse(string name) => name.ToLowerInvariant() switch
    {
        "ethernet" => new(NetworkLink.Ethernet, true, true),
        "ethernet-offline" => new(NetworkLink.Ethernet, true, false),
        "cut" => new(NetworkLink.Ethernet, false, false),
        "wifi4" => new(NetworkLink.Wifi, true, true, 4),
        "wifi3" => new(NetworkLink.Wifi, true, true, 3),
        "wifi2" => new(NetworkLink.Wifi, true, true, 2),
        "wifi1" => new(NetworkLink.Wifi, true, true, 1),
        "wifi-offline" => new(NetworkLink.Wifi, true, false, 4),
        "wifi-off" => new(NetworkLink.Wifi, false, false),
        _ => null,
    };
}

/// <summary>Follows the connection Windows uses. Windows reports the changes; only the Wi-Fi signal is asked for, slowly.</summary>
public sealed class NetworkMonitor : IDisposable
{
    private const uint EthernetType = 6;
    private static readonly TimeSpan SignalEvery = TimeSpan.FromSeconds(20);

    private readonly object _gate = new();
    private readonly Action<NetworkState> _changed;
    private readonly Timer _timer;
    private NetworkState? _state;
    private NetworkLink? _last;
    private bool _disposed;

    /// <param name="changed">Called off the UI thread, once at the start and then on every change.</param>
    public NetworkMonitor(Action<NetworkState> changed)
    {
        _changed = changed;
        _timer = new Timer(_ => Refresh());
        NetworkInformation.NetworkStatusChanged += OnStatusChanged;
        _timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        NetworkInformation.NetworkStatusChanged -= OnStatusChanged;
        _timer.Dispose();
    }

    // a plugged cable raises several of these in a row: read once they settle
    private void OnStatusChanged(object sender) => Schedule(TimeSpan.FromMilliseconds(250));

    private void Schedule(TimeSpan due)
    {
        lock (_gate)
        {
            if (!_disposed) _timer.Change(due, Timeout.InfiniteTimeSpan);
        }
    }

    private void Refresh()
    {
        try
        {
            NetworkState state;
            lock (_gate)
            {
                if (_disposed) return;
                state = Read(_last);
                if (state.Connected) _last = state.Link;
                if (state.Connected && state.Link == NetworkLink.Wifi) _timer.Change(SignalEvery, Timeout.InfiniteTimeSpan);
                if (state == _state) return;
                _state = state;
            }
            _changed(state);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Floe.Network] {ex.Message}");
        }
    }

    private static NetworkState Read(NetworkLink? last)
    {
        var up = NetworkInformation.GetConnectionProfiles()
            .Where(p => p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)
            .ToList();
        var internet = NetworkInformation.GetInternetConnectionProfile();
        // a VPN rides on the cable or the Wi-Fi: that one is shown
        var link = internet is not null && LinkOf(internet) is not null
            ? internet
            : up.Where(p => LinkOf(p) is not null).MaxBy(p => p.GetNetworkConnectivityLevel());
        if (link is null || LinkOf(link) is not { } kind) return NetworkState.Down(last, HasWiredPort());

        var online = up.Append(link).Any(p => p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess);
        return kind == NetworkLink.Wifi
            ? new NetworkState(kind, true, online, NetworkState.Steps(link.GetSignalBars() ?? 5), link.ProfileName)
            : new NetworkState(kind, true, online);
    }

    private static NetworkLink? LinkOf(ConnectionProfile profile) =>
        profile.IsWlanConnectionProfile ? NetworkLink.Wifi
        : profile.NetworkAdapter?.IanaInterfaceType == EthernetType ? NetworkLink.Ethernet
        : null;

    private static bool HasWiredPort() => NetworkInterface.GetAllNetworkInterfaces()
        .Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet);
}
