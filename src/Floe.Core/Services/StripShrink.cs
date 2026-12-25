namespace Floe.Core.Services;

/// <summary>
/// How much of its height the visualizer strip keeps while the dock is smaller than its full size, so the light shrinks
/// with the dock and grows with it.
/// </summary>
public static class StripShrink
{
    // closer to its size than this the dock counts as arrived: the springs come to rest a hair before it
    private const double Arrived = .004;

    /// <summary>
    /// Share: the part of the strip's height the picture takes now, from the screen's edge. Scene: the part the look
    /// itself is laid out for; it changes only when the dock has come to rest or sets off, and in between the picture is
    /// drawn at the one height and stretched to the other.
    /// </summary>
    /// <param name="scale">The dock's scale as it stands.</param>
    /// <param name="target">The scale it is on its way to.</param>
    /// <param name="full">Its full scale, the one the strip's height is made for.</param>
    /// <param name="height">From the dock's foot, the point it scales about, to its far side at scale 1.</param>
    /// <param name="sunk">How far that foot lies beyond the screen's edge.</param>
    public static (float Share, float Scene) Of(double scale, double target, double full, double height, double sunk)
    {
        double whole = (height * full) - sunk;
        if (whole <= 0) return (1, 1);
        double Share(double at) => Math.Clamp(((height * at) - sunk) / whole, .1, 1);

        if (target < full - Arrived && Math.Abs(scale - target) < Arrived)
        {
            var rest = (float)Share(target);
            return (rest, rest);
        }

        return (Math.Abs(scale - full) < Arrived ? 1 : (float)Share(scale), 1);
    }
}
