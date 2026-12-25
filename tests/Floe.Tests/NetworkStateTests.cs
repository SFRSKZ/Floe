using Floe.App.Services;
using Xunit;

namespace Floe.Tests;

public class NetworkStateTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(5, 4)]
    public void SignalBarsBecomeFourSteps(int bars, int steps) => Assert.Equal(steps, NetworkState.Steps(bars));

    [Theory]
    [InlineData(null, true, NetworkLink.Ethernet)]
    [InlineData(null, false, NetworkLink.Wifi)]
    [InlineData(NetworkLink.Wifi, true, NetworkLink.Wifi)]
    [InlineData(NetworkLink.Ethernet, false, NetworkLink.Ethernet)]
    public void ALostLinkKeepsItsPicture(NetworkLink? last, bool wired, NetworkLink shown)
    {
        var state = NetworkState.Down(last, wired);
        Assert.Equal(shown, state.Link);
        Assert.False(state.Connected);
        Assert.False(state.Online);
    }

    [Fact]
    public void UnknownPreviewNameIsRefused() => Assert.Null(NetworkState.Parse("nope"));
}
