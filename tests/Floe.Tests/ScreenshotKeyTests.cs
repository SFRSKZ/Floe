using Floe.Core.Interop;
using Xunit;

namespace Floe.Tests;

public class ScreenshotKeyTests
{
    private const uint PrintScreen = 0x2C, S = 0x53;

    [Theory]
    [InlineData(PrintScreen, false, false, true)]
    [InlineData(S, true, true, true)]
    [InlineData(S, true, false, false)]
    [InlineData(S, false, true, false)]
    [InlineData(S, false, false, false)]
    [InlineData(0x41u, true, true, false)]
    public void HoldsOnlyScreenshotKeys(uint key, bool win, bool shift, bool holds)
        => Assert.Equal(holds, ScreenshotKeyboard.Holds(key, win, shift, paused: false));

    // over a full-screen game the key belongs to Windows and the game alone
    [Theory]
    [InlineData(PrintScreen, false, false)]
    [InlineData(S, true, true)]
    public void HoldsNothingBehindAFullScreenApp(uint key, bool win, bool shift)
        => Assert.False(ScreenshotKeyboard.Holds(key, win, shift, paused: true));
}
