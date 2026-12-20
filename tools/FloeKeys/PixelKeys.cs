namespace Floe.Keys;

/// <summary>
/// 8-bit pictures on the keys, drawn on a 15x6 canvas (the AULA F75's grid; other boards are mapped onto it):
/// a walking critter that jumps on the beat, fireworks, a retro sunset, pixel rain in the strip colour and a scrolling
/// clock. They play one after another, or one alone; they also fill the board while no music plays.
/// </summary>
public sealed class PixelKeys
{
    public const int W = 15, H = 6;
    public static readonly string[] Names = { "figur", "fisek", "manzara", "yagmur", "saat", "ikon" };
    private const double Each = 20;                  // seconds per animation when they take turns

    private readonly RgbKeyboard _keys;
    private readonly float[,,] _img = new float[H, W, 3];
    private readonly float[,,] _trail = new float[H, W, 3];   // what fades from frame to frame (fireworks, rain)
    private readonly Random _dice = new(7);
    private readonly List<float[]> _sparks = new(), _drops = new();
    private float _kickWas;
    private double _lastBeat;
    private double _t;

    public PixelKeys(RgbKeyboard keys, string? only = null)
    {
        _keys = keys;
        Rgb = new byte[keys.Leds.Length * 3];
        Only = only is null ? -1 : Array.FindIndex(Names, n => n.Equals(only, StringComparison.OrdinalIgnoreCase));
    }

    public byte[] Rgb { get; }

    /// <summary>The one animation to play, or -1 for all in turn.</summary>
    public int Only { get; }

    public void Step(float dt, float kick, float level, (byte R, byte G, byte B) strip)
    {
        _t += dt;
        // a beat is the kick rising through a half after it had fallen away
        bool beat = kick > .5f && _kickWas <= .5f;
        _kickWas = kick;
        // no music: a calm made-up pulse of its own, so fireworks still go up and the rain still falls
        if (!beat && _t - _lastBeat > 1.4)
        {
            beat = true;
            kick = Math.Max(kick, .6f);
        }

        if (beat) _lastBeat = _t;
        level = Math.Max(level, .2f);
        int which = Only >= 0 ? Only : (int)(_t / Each) % Names.Length;
        Array.Clear(_img);
        switch (which)
        {
            case 0: Walker(kick, beat); break;
            case 1: Fireworks(dt, beat); break;
            case 2: Sunset(kick); break;
            case 3: Rain(dt, beat, level, strip); break;
            case 5: Icons((float)Math.Exp(-(_t - _lastBeat) * 5), strip); break;
            default: Clock(kick, level); break;
        }

        for (int r = 0; r < _keys.Rows; r++)
        {
            for (int c = 0; c < _keys.Columns; c++)
            {
                int led = _keys.At(r, c);
                if (led < 0) continue;
                int y = Math.Min(H - 1, r * H / _keys.Rows), x = Math.Min(W - 1, c * W / _keys.Columns);
                for (int i = 0; i < 3; i++) Rgb[(led * 3) + i] = (byte)(Math.Clamp(_img[y, x, i], 0, 1) * 255);
            }
        }
    }

    private void Put(int y, int x, float r, float g, float b)
    {
        if (y < 0 || y >= H || x < 0 || x >= W) return;
        _img[y, x, 0] = r;
        _img[y, x, 1] = g;
        _img[y, x, 2] = b;
    }

    private void Max(int y, int x, float r, float g, float b)
    {
        if (y < 0 || y >= H || x < 0 || x >= W) return;
        _trail[y, x, 0] = Math.Max(_trail[y, x, 0], r);
        _trail[y, x, 1] = Math.Max(_trail[y, x, 1], g);
        _trail[y, x, 2] = Math.Max(_trail[y, x, 2], b);
    }

    private void Fade(float keep)
    {
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int i = 0; i < 3; i++) _trail[y, x, i] *= keep;
    }

    private void ShowTrail()
    {
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int i = 0; i < 3; i++) _img[y, x, i] = Math.Max(_img[y, x, i], _trail[y, x, i]);
    }

    private static (float R, float G, float B) Hsv(double h, double s, double v)
    {
        h = ((h % 1) + 1) % 1;
        int i = (int)(h * 6);
        double f = (h * 6) - i, p = v * (1 - s), q = v * (1 - (f * s)), u = v * (1 - ((1 - f) * s));
        var (r, g, b) = i switch { 0 => (v, u, p), 1 => (q, v, p), 2 => (p, v, u), 3 => (p, q, v), 4 => (u, p, v), _ => (v, p, q) };
        return ((float)r, (float)g, (float)b);
    }

    // the critter, four rows tall, its two walking poses
    private static readonly string[][] Critter =
    {
        new[] { ".####.", "#.##.#", "######", ".#..#." },
        new[] { ".####.", "#.##.#", "######", "#....#" },
    };

    private void Walker(float kick, bool beat)
    {
        double t = _t;
        for (int i = 0; i < 6; i++)
        {
            int x = (int)(((i * 5.3) - (t * 1.2)) % W + W) % W;
            float tw = (float)(.5 + (.5 * Math.Sin((t * 3) + i)));
            Put(i % 2, x, .25f * tw, .25f * tw, .4f * tw);
        }

        for (int x = 0; x < W; x++)
        {
            bool light = (x + (int)(t * 6)) % 3 != 0;
            Put(5, x, light ? .05f : .02f, light ? .5f : .25f, light ? .1f : .05f);
        }

        int jump = kick > .35f ? (int)Math.Round(kick * 1.6f) : 0;
        var pose = Critter[(int)(t * 6) % 2];
        for (int sy = 0; sy < pose.Length; sy++)
        {
            for (int sx = 0; sx < pose[sy].Length; sx++)
            {
                if (pose[sy][sx] == '#' && sy + 1 - jump < 5) Put(sy + 1 - jump, 5 + sx, 1, .75f, .1f);
            }
        }

        int cx = (int)(W + 6 - (t * 6 % (W + 6)));
        float glint = (float)(.6 + (.4 * Math.Sin(t * 12)));
        Put(1, cx, glint, .9f * glint, .3f * glint);
    }

    private void Fireworks(float dt, bool beat)
    {
        Fade(MathF.Pow(.8f, dt * 30));
        if (beat)
        {
            float cx = 2 + ((float)_dice.NextDouble() * (W - 5)), cy = 1 + ((float)_dice.NextDouble() * 1.5f);
            var (r, g, b) = Hsv(_dice.NextDouble(), .8, 1);
            Max((int)cy, (int)cx, Math.Min(1, r * 1.3f), Math.Min(1, g * 1.3f), Math.Min(1, b * 1.3f));
            for (int a = 0; a < 6; a++)
            {
                double angle = (a / 6.0 * 2 * Math.PI) + (_dice.NextDouble() * .5);
                float speed = 3 + (2 * (float)_dice.NextDouble());
                _sparks.Add(new[] { cx, cy, (float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed * .6f, r, g, b, 1 });
            }
        }

        foreach (var s in _sparks)
        {
            s[0] += s[2] * dt;
            s[1] += s[3] * dt;
            s[3] += 6 * dt;
            s[2] *= MathF.Pow(.93f, dt * 30);
            s[7] -= dt * 1.15f;
            if (s[7] > 0) Max((int)MathF.Round(s[1]), (int)MathF.Round(s[0]), s[4] * s[7], s[5] * s[7], s[6] * s[7]);
        }

        _sparks.RemoveAll(s => s[7] <= 0);
        ShowTrail();
    }

    private void Sunset(float kick)
    {
        double t = _t;
        for (int y = 0; y < 3; y++) for (int x = 0; x < W; x++) Put(y, x, .15f + (y * .1f), 0, .25f - (y * .05f));
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < W; x++)
            {
                if (Math.Sqrt(Math.Pow((x - 7) / 1.25, 2) + Math.Pow(y - 3.0, 2)) >= 3) continue;
                var (r, g, b) = Hsv(.08 - (y * .03), .9, 1);
                float stripe = y == 1 && x % 2 == 0 ? .7f : 1;
                Put(y, x, r * stripe, g * stripe, b * stripe);
            }
        }

        for (int x = 0; x < W; x++)
        {
            double h = Math.Sin((x + (t * 2)) * .7) + Math.Sin(((x + (t * 2)) * .23) + 1);
            if (h > .9) Put(2, x, .25f, 0, .35f);
        }

        for (int y = 3; y < H; y++) for (int x = 0; x < W; x++) Put(y, x, .05f, 0, .08f);
        int line = 3 + (int)(t * 1.5 % 1 * 3);
        for (int x = 0; x < W; x++) Put(line, x, .5f + (.5f * kick), (.5f + (.5f * kick)) * .1f, (.5f + (.5f * kick)) * .8f);
        foreach (int x in new[] { 1, 4, 7, 10, 13 })
        {
            for (int y = 4; y < H; y++)
            {
                int xx = (int)Math.Round(7 + ((x - 7) * (1 + ((y - 3) * .45))));
                if (xx >= 0 && xx < W) Put(y, xx, Math.Max(_img[y, xx, 0], .6f), Math.Max(_img[y, xx, 1], .05f), Math.Max(_img[y, xx, 2], .5f));
            }
        }
    }

    private void Rain(float dt, bool beat, float level, (byte R, byte G, byte B) strip)
    {
        Fade(MathF.Pow(.55f, dt * 30));
        float r = strip.R / 255f, g = strip.G / 255f, b = strip.B / 255f;
        if (_dice.NextDouble() < Math.Min(.9, level * 1.4) * dt * 30) _drops.Add(new[] { _dice.Next(W), 0f, 9 + (5 * (float)_dice.NextDouble()) });
        if (beat) for (int i = 0; i < 3; i++) _drops.Add(new[] { _dice.Next(W), 0f, 14f });
        foreach (var d in _drops)
        {
            d[1] += d[2] * dt;
            int x = (int)d[0], y = (int)d[1];
            if (y >= H - 1)
            {
                Max(H - 1, x - 1, r * .6f, g * .6f, b * .6f);
                Max(H - 1, x + 1, r * .6f, g * .6f, b * .6f);
                Max(H - 1, x, r, g, b);
                d[1] = float.MaxValue;
            }
            else
            {
                Max(y, x, r, g, b);
            }
        }

        _drops.RemoveAll(d => d[1] == float.MaxValue);
        ShowTrail();
    }

    // icons six rows tall: a heart, a note, a star, a bolt; the colour beside each (the bolt takes the strip's)
    private static readonly (string[] Rows, float R, float G, float B)[] IconSet =
    {
        (new[] { ".##.##.", "#######", "#######", ".#####.", "..###..", "...#..." }, 1f, .08f, .2f),
        (new[] { "...###", "...#.#", "...#..", ".###..", "####..", ".##..." }, .2f, .85f, 1f),
        (new[] { "...#...", "..###..", "#######", ".#####.", ".##.##.", "#.....#" }, 1f, .85f, .1f),
        (new[] { "...##", "..##.", ".####", "..##.", ".##..", ".#..." }, -1f, 0, 0),
    };

    private void Icons(float kick, (byte R, byte G, byte B) strip)
    {
        const double Slot = 3.5, Move = .45;
        int index = (int)(_t / Slot) % IconSet.Length;
        double at = _t % Slot;
        var (rows, r, g, b) = IconSet[index];
        if (r < 0) (r, g, b) = (strip.R / 255f, strip.G / 255f, strip.B / 255f);
        int width = rows[0].Length, home = (W - width) / 2;
        // slides in from the right, rests in the middle, slides out to the left
        int x0 = at < Move ? home + (int)((W - home) * (1 - (at / Move)))
            : at > Slot - Move ? home - (int)((home + width) * ((at - (Slot - Move)) / Move)) : home;
        // it beats with the kick: dim between hits, full on them
        float beat = .35f + (.65f * kick);
        for (int y = 0; y < rows.Length && y < H; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (rows[y][x] == '#') Put(y, x0 + x, r * beat, g * beat, b * beat);
            }
        }
    }

    // 3x5 digits, row by row
    private static readonly Dictionary<char, string> Font = new()
    {
        ['0'] = "111101101101111", ['1'] = "010110010010111", ['2'] = "111001111100111", ['3'] = "111001111001111",
        ['4'] = "101101111001001", ['5'] = "111100111001111", ['6'] = "111100111101111", ['7'] = "111001010010010",
        ['8'] = "111101111101111", ['9'] = "111101111001111",
    };

    private void Clock(float kick, float level)
    {
        string text = DateTime.Now.ToString("HH:mm");
        var columns = new List<bool[]>();
        foreach (char ch in text + "   ")
        {
            if (ch == ':') columns.Add(new[] { false, true, false, true, false });
            else if (Font.TryGetValue(ch, out var glyph))
            {
                for (int x = 0; x < 3; x++) columns.Add(Enumerable.Range(0, 5).Select(y => glyph[(y * 3) + x] == '1').ToArray());
            }
            else
            {
                columns.Add(new bool[5]);
            }

            columns.Add(new bool[5]);
        }

        int off = (int)(_t * 3);           // three columns a second: slow enough to read
        for (int x = 0; x < W; x++)
        {
            var column = columns[(x + off) % columns.Count];
            for (int y = 0; y < 5; y++)
            {
                if (!column[y]) continue;
                var (r, g, b) = Hsv(((x + off) / 30.0) + (_t * .1), .7, .6 + (.4 * kick));
                Put(y, x, r, g, b);
            }
        }

        var bar = Hsv(_t * .1, .6, .15 + (.5 * level));
        for (int x = 0; x < W; x++) Put(5, x, bar.R, bar.G, bar.B);
    }
}
