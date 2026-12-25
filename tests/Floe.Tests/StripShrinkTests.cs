using Floe.Core.Services;
using Xunit;

namespace Floe.Tests;

public class StripShrinkTests
{
    // the Cyber dock: 68 high on 24 of shadow room, its foot 8 under the screen's edge
    private static (float Share, float Scene) Of(double scale, double target, double full = 1) => StripShrink.Of(scale, target, full, 92, 8);

    [Fact]
    public void FullSizeDockKeepsTheWholeStrip() => Assert.Equal((1f, 1f), Of(1, 1));

    [Fact]
    public void SmallerSizeFromTheSettingsIsAFullStripToo() => Assert.Equal((1f, 1f), Of(.7, .7, .7));

    [Fact]
    public void RestingSmallDockLaysTheLookOutForItsOwnHeight()
    {
        var (share, scene) = Of(.62, .62);
        Assert.Equal(share, scene);
        Assert.Equal(49.04 / 84, share, 3);
    }

    [Fact]
    public void OnTheWayTheLookKeepsItsFullLayout()
    {
        var (share, scene) = Of(.8, .62);
        Assert.Equal(1f, scene);
        Assert.InRange(share, .584f, .999f);
        // the pointer is back: the same from the first frame on
        Assert.Equal(1f, Of(.62, 1).Scene);
    }

    [Fact]
    public void ShareNeverJumpsBetweenFrames()
    {
        float last = 1;
        for (double scale = 1; scale >= .62; scale -= .002)
        {
            float share = Of(scale, .62).Share;
            Assert.InRange(last - share, 0, .012f);
            last = share;
        }
    }

    [Fact]
    public void SpringOvershootStaysInTheStrip()
    {
        Assert.Equal(1f, Of(1.01, 1).Share);
        Assert.Equal((1f, 1f), Of(.9985, 1));
        Assert.Equal(Of(.62, .62), Of(.6185, .62));
    }
}
