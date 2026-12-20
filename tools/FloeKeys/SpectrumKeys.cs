namespace Floe.Keys;

/// <summary>
/// Spectrum columns on a key grid: one band per column, bass on the left. A column jumps up with its band and falls
/// back smoothly; a cap marks where it last peaked and sinks after a short hold. The bars run from the accent at the
/// bottom row to the strip colour at the top, and a kick lifts the whole board for a moment.
/// </summary>
public sealed class SpectrumKeys
{
    private const float Fall = 3.2f;       // bar height lost per second
    private const float CapHold = .28f;    // seconds a cap waits at its peak
    private const float CapFall = 1.4f;    // then sinks this much per second
    private const float Floor = .045f;     // the board's resting glow, as a share of the accent
    private const float KickGlow = .35f;
    private const float KickDecay = .12f;  // seconds

    private readonly RgbKeyboard _keys;
    private readonly float[] _height, _cap, _capAge;
    private float _kick;

    public SpectrumKeys(RgbKeyboard keys)
    {
        _keys = keys;
        _height = new float[keys.Columns];
        _cap = new float[keys.Columns];
        _capAge = new float[keys.Columns];
        Rgb = new byte[keys.Leds.Length * 3];
    }

    public byte[] Rgb { get; }

    public void Step(ReadOnlySpan<float> bands, float kick, float dt, (byte R, byte G, byte B) accent, (byte R, byte G, byte B) strip)
    {
        int rows = _keys.Rows, columns = _keys.Columns;
        _kick = Math.Max(kick, _kick * MathF.Exp(-dt / KickDecay));
        float glow = Floor + (KickGlow * _kick);
        for (int i = 0; i < Rgb.Length; i += 3) Put(i / 3, accent, glow);

        for (int c = 0; c < columns; c++)
        {
            float v = c < bands.Length ? Math.Clamp(bands[c], 0, 1) : 0;
            _height[c] = Math.Max(v, _height[c] - (Fall * dt));
            if (_height[c] >= _cap[c])
            {
                _cap[c] = _height[c];
                _capAge[c] = 0;
            }
            else if ((_capAge[c] += dt) > CapHold)
            {
                _cap[c] = Math.Max(_height[c], _cap[c] - (CapFall * dt));
            }

            float lit = _height[c] * rows;
            for (int k = 0; k < rows; k++)
            {
                float fill = Math.Clamp(lit - k, 0, 1);
                int led = _keys.At(rows - 1 - k, c);
                if (led < 0 || fill <= 0) continue;
                Put(led, Mix(accent, strip, k / (float)Math.Max(1, rows - 1)), Math.Max(glow, fill));
            }

            int capRow = Math.Min(rows - 1, (int)(_cap[c] * rows));
            if (_cap[c] > .1f && capRow >= (int)MathF.Ceiling(lit))
            {
                int led = _keys.At(rows - 1 - capRow, c);
                if (led >= 0) Put(led, Mix(strip, (255, 255, 255), .35f), .85f);
            }
        }
    }

    private void Put(int led, (byte R, byte G, byte B) colour, float brightness)
    {
        // LEDs are linear in light, eyes are not: ease the low end so the fades look even
        float b = MathF.Pow(Math.Clamp(brightness, 0, 1), 1.8f);
        Rgb[led * 3] = (byte)(colour.R * b);
        Rgb[(led * 3) + 1] = (byte)(colour.G * b);
        Rgb[(led * 3) + 2] = (byte)(colour.B * b);
    }

    private static (byte R, byte G, byte B) Mix((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, float t) =>
        ((byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));
}
