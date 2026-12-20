using Floe.Core.Keys;

namespace Floe.Keys;

/// <summary>
/// Floe's 8-bit pictures (<see cref="PixelPictures"/>, 15x6) on the keys: each key takes the canvas cell over it, so a
/// board with another grid still shows the whole picture.
/// </summary>
public sealed class PixelKeys
{
    private readonly RgbKeyboard _keys;

    public PixelKeys(RgbKeyboard keys)
    {
        _keys = keys;
        Rgb = new byte[keys.Leds.Length * 3];
    }

    public byte[] Rgb { get; }

    public PixelPictures Pictures { get; } = new();

    public void Step(float dt, float kick, float level, (byte R, byte G, byte B) strip)
    {
        Pictures.Step(dt, kick, level, strip);
        var img = Pictures.Image;
        for (int r = 0; r < _keys.Rows; r++)
        {
            for (int c = 0; c < _keys.Columns; c++)
            {
                int led = _keys.At(r, c);
                if (led < 0) continue;
                int y = Math.Min(PixelPictures.H - 1, r * PixelPictures.H / _keys.Rows);
                int x = Math.Min(PixelPictures.W - 1, c * PixelPictures.W / _keys.Columns);
                for (int i = 0; i < 3; i++) Rgb[(led * 3) + i] = (byte)(Math.Clamp(img[y, x, i], 0, 1) * 255);
            }
        }
    }
}
