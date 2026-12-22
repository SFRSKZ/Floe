namespace Floe.App.Effects.Gpu;

/// <summary>
/// The glass dock's outline as it stands this frame, in DIPs from the layer's top left corner: the capsule, and the swell
/// of its top edge under the pointer (height, middle, and the shape's spread and flat top).
/// </summary>
public sealed record DockOutline(float X, float Y, float Width, float Height, float Radius, float Swell = 0, float Middle = 0, float Spread = 34, float Flat = 0)
{
    /// <summary>The cbuffer's Box and Swell, eight floats in two places.</summary>
    internal void Put(float[] data, int box, int swell)
    {
        data[box] = X; data[box + 1] = Y; data[box + 2] = Width; data[box + 3] = Height;
        data[swell] = Swell; data[swell + 1] = Middle - X; data[swell + 2] = Math.Max(1, Spread); data[swell + 3] = Flat;
    }

    /// <summary>The whole target as a dock, for previews.</summary>
    internal static DockOutline Whole(GpuFrame frame, float radius) => new(0, 0, frame.Width / frame.PixelsPerDip, frame.Height / frame.PixelsPerDip, radius);

    /// <summary>Needs Box, Swell and Radius in the constants. Outline(p) is negative inside; p is measured from the capsule's corner.</summary>
    internal const string Hlsl = """

        float Outline(float2 p)
        {
            float away = max(abs(p.x - Swell.y) - Swell.w, 0) / Swell.z;
            float half_ = .5 * Box.w, rise = Swell.x * exp(-.5 * away * away);
            // above the middle the capsule is drawn out by the swell; measured on the undrawn one the sign stays exact
            if (p.y < half_) p.y = half_ - (half_ - p.y) * half_ / (half_ + rise);
            return SdfBox(p - .5 * Box.zw, .5 * Box.zw, Radius);
        }

        """;
}

/// <summary>A scene that is drawn inside the glass dock.</summary>
public interface IDockLight : IGpuScene
{
    /// <summary>Where the dock is; set from the UI thread, read on the render thread. Null fills the whole target.</summary>
    DockOutline? Dock { get; set; }

    /// <summary>Whether nothing in it moves to speak of, so it may be drawn seldom.</summary>
    bool Quiet { get; }
}
