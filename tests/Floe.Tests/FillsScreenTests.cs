using Floe.Core.Interop;
using Xunit;

namespace Floe.Tests;

public class FillsScreenTests
{
    private static readonly ScreenInput.Rect Monitor = R(0, 0, 3840, 2160);

    private static ScreenInput.Rect R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };

    [Fact]
    public void GameOnTheWholeMonitorIsFullScreen() => Assert.True(ScreenInput.FillsScreen(Monitor, Monitor, maximized: false));

    [Fact]
    public void MaximizedVideoWithoutAFrameIsFullScreen() => Assert.True(ScreenInput.FillsScreen(Monitor, Monitor, maximized: true));

    // what Chrome measures at 150 % while the dock slides away and nothing takes room
    [Fact]
    public void MaximizedWindowOverAFreeWorkAreaIsNot() => Assert.False(ScreenInput.FillsScreen(R(-11, -11, 3851, 2171), Monitor, maximized: true));

    [Fact]
    public void WindowAboveTheDockIsNot() => Assert.False(ScreenInput.FillsScreen(R(-11, -11, 3851, 2091), Monitor, maximized: true));
}
