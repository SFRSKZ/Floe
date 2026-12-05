namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 04 — the hanging columns (title sequence, after the smoke columns): a molten band along the top of the strip,
/// salmon-pink with hot beads, magenta at its lower edge, scratched with dust. Off it hang big soft flame shapes side by
/// side, almost touching, like candle flames turned upside down: salmon-red at the root, crimson, then magenta-violet,
/// blue, and cyan at the round tip, all soft-edged, the colours bleeding into each other, on black.
/// Each column moves on its own: its own band and its own rhythm, so neighbours hang at different lengths, and every
/// one keeps its shape, growing or shrinking the same in both axes. A faint slow wave runs along the band and a kick
/// sends a short clear one. The band glows with the level and flares on a kick. In silence the columns draw back into
/// the band.
/// </summary>
public sealed class BrHangingFlames : BrScene
{
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.5f, .04f, 1.2f, .08f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .08f, .15f, .04f);
    // MilkDrop mode: the flames sway from their roots like hanging things, further toward their tips, and grow a little with their band
    private const string Shape = """

        float2 Shape(float2 p)
        {
            float b = BandX(p.x);
            float y0 = Size.y * .14;
            float depth = saturate((p.y - y0) / (Size.y - y0));
            float swing = sin(Clock * 3.0 + p.x * .004) + .35 * sin(Clock * 5.3 + p.x * .011);
            return float2(swing * pow(depth, 1.5) * (b * 20.0 + Treble * 8.0), (y0 - p.y) * .3 * b);
        }

        """;


    public BrHangingFlames() : base(Body, Shape, 0, Hex(0xFF6A2A), Hex(0xFF5FA8), Hex(0x1C2EFF), Hex(0x6FA8FF), Hex(0xFFF0E0)) { }

    private const string Body = """
        // how big the column at strip position u (0 left, 1 right) is: its own band, its own slow breath, a faint slow
        // wave along the band and a short clear one on a kick
        float Amp(float u, float id, float k)
        {
            float live = smoothstep(.02, .1, Level);
            float e = BandW(saturate(u + (Hash(float2(id, 9.0)) - .5) * .3));
            float sp = 1.3 + 2.2 * Hash(float2(id, 4.0));
            float own = .5 + .5 * sin(Clock * sp + Hash(float2(id, 5.0)) * 6.2831);
            own *= .6 + .4 * Noise(float2(id * 1.7, Clock * 1.1));
            float front = 1.15 - frac(Clock * .06) * 1.4;
            float wave = exp(-pow((u - front) / .16, 2.0));
            float kw = exp(-pow((u - (1.05 - KickAge * .7)) / .07, 2.0)) * exp(-KickAge * 1.2);
            float a = .85 * e + .2 * Level + .45 * own * live + .2 * wave * live + .5 * kw;
            return saturate(a) * (.65 + .45 * Hash(float2(id, 7.0)));
        }

        float3 Scene(float2 p)
        {
            float3 w = Wing(p.x);
            if (w.y == 0) return (float3)0;
            float D = Dip / 1.5, H = Size.y;
            float side = w.y > 0 ? 400 : 0;
            float tk = floor(Clock * 12.0);
            float k = Kick();
            float L = WingPx(w.y);
            float s = w.z / D;
            float y = p.y / D, Hd = H / D;

            // the sound: each stretch of the strip is a slice of the spectrum
            float u = saturate(w.z / L);
            float b = saturate(BandW(u) * 1.3);

            // the band's lower edge, lumpy and swelling with the music, and how far down the field below runs
            float bandB = Hd * .24 + (Noise(float2(s / 45.0 + side, Clock * .15)) - .5) * (7.0 + 7.0 * b + 4.0 * k);
            float below = Hd - bandB;

            // ---- the hanging columns: big soft flame shapes hanging off the band side by side, almost touching, like
            // candle flames turned upside down; salmon-red at the root, crimson, then magenta-violet, blue, and cyan at
            // the round tip. Each keeps its shape and only grows or shrinks, the same in both axes, hanging from the band.
            float P = 25.0;
            float ci = floor(s / P);
            float3 col = 0;
            float sil = 0, hot = 0;
            [unroll] for (int n = -2; n <= 2; n++)
            {
                float id = ci + n;
                float xc = (id + .5) * P;
                float a = Amp(saturate(xc / max(L / D, 1.0)), id + side, k);
                float sz = (.35 + .65 * a) * smoothstep(0.0, .12, a);
                if (sz <= .01) continue;
                float Hc = below * .9 * sz;                     // its length down from the band
                float Wc = Hc * .46;                            // its width, always in the same proportion
                float t = (y - bandB) / Hc;                     // 0 at the band, 1 at the tip
                float bb = t < .32 ? .42 : .68;                 // a short round shoulder at the band, a long round tip below
                float pinch = 1.0 + .22 * smoothstep(.55, 1.0, t);
                float dx = s - xc;
                float rho = sqrt(pow(dx * pinch / (Wc * .5), 2.0) + pow((t - .32) / bb, 2.0));
                float f = smoothstep(1.12, .5, rho) * smoothstep(bandB - 2.5, bandB + 1.0, y);
                float tc = saturate(t);
                float3 fc = lerp(float3(1.0, .36, .22), float3(1.0, .1, .05), smoothstep(.04, .22, tc));
                fc = lerp(fc, float3(.75, .06, .55), smoothstep(.28, .5, tc));
                fc = lerp(fc, float3(.18, .16, 1.0), smoothstep(.5, .74, tc));
                fc = lerp(fc, float3(.06, .62, .95), smoothstep(.78, 1.02, tc));
                col += fc * f * (.38 + .45 * sz);
                sil = max(sil, f);
                hot = max(hot, sz * exp(-pow(dx / (P * .6), 2.0)));   // the band runs hot where a big column hangs
            }
            float3 c = col;

            // ---- the molten band: salmon-pink, hot beads, magenta along its lower edge ----
            float bt = saturate(y / max(bandB, 1));
            float inBand = smoothstep(bandB + 3.0, bandB - 3.0, y);
            float beads = .7 + .6 * pow(Noise(float2(s / 26.0 + side, Clock * .25)), 2.0);
            // measured on the take: salmon-red (linear 1 : .2 : .1), crimson toward the edge, dark magenta on it
            float3 bc = lerp(float3(1.0, .17, .09), float3(1.0, .34, .22), exp(-pow((bt - .4) / .3, 2)) * saturate(beads - .3));
            bc = lerp(bc, float3(.75, .02, .07), smoothstep(.62, .9, bt));
            bc = lerp(bc, float3(.3, .0, .1), smoothstep(.9, 1.05, bt));
            // dust and scratches on the band: dark specks and short bright hairs
            float2 g = floor(float2(s / 1.5, y / 1.5));
            float dark = step(.988, Hash(g + side));
            float hair = step(.992, Hash(floor(float2(s / 6.0, y / 1.2)) + tk)) * step(.5, Treble + k);
            float lvl = .1 + .7 * Level + .4 * k;
            c = lerp(c, bc * beads * lvl * (1 - .7 * dark) + float3(1, .85, .7) * hair * .5, inBand * (1 - sil));
            c += float3(1.0, .42, .06) * hot * exp(-pow((y - (bandB - 6.0)) / 7.0, 2)) * lvl * .55 * (1 - sil);
            return c;
        }
        """;
}
