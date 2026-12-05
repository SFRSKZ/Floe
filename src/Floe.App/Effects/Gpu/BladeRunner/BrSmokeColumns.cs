namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 13 — the smoke columns (title sequence, the opening seconds): a red-orange line of light runs across the middle of
/// the strip. Above it stand soft red candle flames side by side, almost touching, salmon where they meet the line,
/// saturated red-orange in their bodies, deep red at their round tips. Below, centred on an unseen axis at three
/// quarters of the strip, hang soft upright ovals side by side, running from pink at their top through violet and
/// blue to turquoise at their foot. Every form keeps its shape and only grows or shrinks, the same in both axes:
/// the flames standing on the line, the ovals around their axis. The forms grow along the
/// strip in one direction; at the small left end they give way to bright beads on the line, each throwing thin
/// spindle flames up and down (pink-yellow core, blue tips) with dark red-rimmed ovals between them. All of it
/// soft-edged, the colours bleeding into each other, on black.
/// Each flame moves on its own: its own band and its own rhythm, so neighbours stand at different heights; its
/// column follows it a moment later, as if dripping. A faint slow wave of growth runs along the line and a kick sends
/// a short clear one. The spindles grow with the treble, each on its own. In silence the forms sink into the line and
/// only the thin red line glows on.
/// </summary>
public sealed class BrSmokeColumns : BrScene
{
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.55f, 0f, 1.6f, .1f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .04f, 0f, .12f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (0f, 0f, 0f, 3.0f);

    public BrSmokeColumns() : base(Body, 0, Hex(0xE0182A), Hex(0xFF5A1E), Hex(0x1E3CFF), Hex(0x18B4C8), Hex(0x8A2AB0)) { }

    private const string Body = """
        // how big the flame at strip position u (0 left, 1 right) is, seen lag seconds ago (the column under it lags)
        float Amp(float u, float id, float k, float lag)
        {
            float ramp = smoothstep(.08, .95, u);
            float live = smoothstep(.02, .1, Level);
            float t = Clock - lag;
            // its own band: neighbours listen to different bands, so they never move as one
            float e = BandW(saturate(u + (Hash(float2(id, 9.0)) - .5) * .3));
            // its own rhythm: a slow breath at its own speed and phase
            float sp = 1.3 + 2.2 * Hash(float2(id, 4.0));
            float own = .5 + .5 * sin(t * sp + Hash(float2(id, 5.0)) * 6.2831);
            own *= .6 + .4 * Noise(float2(id * 1.7, t * 1.1));
            // a faint slow wave along the line, and a short clear one on a kick
            float front = 1.15 - frac(t * .06) * 1.4;
            float wave = exp(-pow((u - front) / .16, 2.0));
            float ka = KickAge - lag;
            float kw = ka < 0 ? 0 : exp(-pow((u - (1.05 - ka * .7)) / .07, 2.0)) * exp(-ka * 1.2);
            float a = .85 * e + .2 * Level + .45 * own * live + .2 * wave * live + .5 * kw;
            return ramp * saturate(a) * (.65 + .45 * Hash(float2(id, 7.0)));
        }

        float3 Scene(float2 p)
        {
            float D = Dip / 1.5;
            float x = p.x / D, y = p.y / D;
            float Wd = Size.x / D, Hd = Size.y / D;
            float cy = Hd * .5;
            float u = x / max(Wd, 1.0);
            float k = Kick();
            float live = smoothstep(.02, .1, Level);

            float P = 25.0;
            float ci = floor(x / P);
            float3 c = 0;
            float near = 0;                      // how big the forms are right here, for the line and its glow
            float yb = Hd * .75;                 // the unseen axis the blue ovals hang on

            [unroll] for (int n = -2; n <= 2; n++)
            {
                float id = ci + n;
                float xc = (id + .5) * P;
                float ui = xc / max(Wd, 1.0);
                float a = Amp(ui, id, k, 0);
                float dx = x - xc;
                // one size for both axes: the flame keeps its shape and only grows or shrinks, standing on the line
                float sz = (.35 + .65 * a) * smoothstep(0.0, .12, a);
                near = max(near, sz * exp(-pow(dx / (P * .6), 2.0)));

                // ---- the flame above the line: a candle flame, its tip narrowing but round ----
                if (sz > .01)
                {
                    float H = Hd * .48 * sz;                   // its height
                    float W = H * .46;                          // its width, always in the same proportion
                    float t = (cy - y) / H;                     // 0 at the line, 1 at the tip
                    float b = t < .32 ? .42 : .68;              // a short round belly below, a long round tip above
                    float pinch = 1.0 + .22 * smoothstep(.55, 1.0, t);       // the tip narrows, but its end stays round
                    float rho = sqrt(pow(dx * pinch / (W * .5), 2.0) + pow((t - .32) / b, 2.0));
                    float fU = smoothstep(1.12, .5, rho) * smoothstep(cy + 2.5, cy - 1.0, y);
                    float tc = saturate(t);
                    float3 red = lerp(float3(1.0, .5, .34), float3(1.0, .09, .03), smoothstep(.04, .3, tc));
                    red = lerp(red, float3(.55, .02, .04), smoothstep(.6, .98, tc));
                    red = lerp(red, float3(.42, .02, .2), smoothstep(.88, 1.05, t) * .6);
                    c += red * fU * (.38 + .45 * sz);
                }

                // ---- the blue oval below, following its flame a moment later, centred on the unseen axis ----
                float aL = Amp(ui, id, k, .35);
                float szL = (.35 + .65 * aL) * smoothstep(0.0, .12, aL);
                if (szL > .01)
                {
                    float hb = Hd * .23 * szL;                  // half its height: up and down alike
                    float wb = hb * .52;                        // half its width, in the same proportion
                    float rho = sqrt(pow(dx / wb, 2.0) + pow((y - yb) / hb, 2.0));
                    float fL = smoothstep(1.1, .5, rho);
                    float v = saturate((y - (yb - hb)) / (2.0 * hb));   // 0 at its top, 1 at its foot
                    float3 col = lerp(float3(.75, .12, .55), float3(.3, .08, .9), smoothstep(.0, .2, v));
                    col = lerp(col, float3(.08, .25, .95), smoothstep(.2, .45, v));
                    col = lerp(col, float3(.06, .4, .7), smoothstep(.5, .75, v));
                    col = lerp(col, float3(.08, .45, .3), smoothstep(.75, 1.0, v));
                    c += col * fL * (.35 + .6 * szL);
                }
            }

            // the pink under-glow just below the line where the forms are big
            c += float3(.7, .1, .45) * exp(-pow((y - cy - 3.0) / 3.5, 2.0)) * near * .5;

            // ---- the line itself: thin and red-orange, hotter where the forms are big ----
            float lw = 1.1 + 1.6 * near;
            float core = exp(-pow((y - cy) / lw, 2.0));
            float glow = exp(-abs(y - cy) / 4.0) * .25;
            float3 lineCol = lerp(float3(.9, .16, .05), float3(1.0, .62, .4), saturate(core * near * 1.4));
            c += lineCol * (core + glow) * (.2 + .35 * Level + .5 * near + .3 * k);

            // ---- the small end: bright beads on the line, each throwing thin spindle flames up and down ----
            float Q = 18.0;
            float j = floor(x / Q);
            [unroll] for (int m = -1; m <= 1; m++)
            {
                float id = j + m;
                if (Hash(float2(id, 11.0)) > .75) continue;
                float xv = (id + .5 + (Hash(float2(id, 12.0)) - .5) * .5) * Q;
                float uv = xv / max(Wd, 1.0);
                float zone = smoothstep(.16, .06, uv);
                if (zone <= 0) continue;
                float dx = x - xv;
                // each grows with the treble on its own
                float tr = saturate(Treble * (.5 + 1.2 * Hash(float2(id, 13.0))) + .35 * Noise(float2(id * 2.3, Clock * 3.0)) - .1);
                float hs = Hd * (.08 + .4 * tr) * live;
                float t = abs(y - cy) / max(hs, 1.0);
                float ws = (1.4 + 1.4 * Hash(float2(id, 14.0))) * pow(saturate(1.0 - t), 1.1) + .3;
                float sp = exp(-(dx / ws) * (dx / ws)) * smoothstep(1.05, .55, t);
                float3 sc = lerp(float3(1.0, .72, .45), float3(.95, .3, .62), smoothstep(.08, .3, t));
                sc = lerp(sc, float3(.18, .22, 1.0), smoothstep(.3, .6, t));
                c += sc * sp * zone * (.5 + .9 * tr + .3 * k);
                // the red rim around it: the dark ovals between the spindles get their red edges from this
                float rim = exp(-pow((abs(dx) - ws - 2.5) / 1.8, 2.0)) * smoothstep(.9, .1, t) * step(t, 1.0);
                c += float3(.55, .05, .03) * rim * zone * (.25 + .5 * tr) * live;
                // the bead on the line
                float bead = exp(-(dx * dx + (y - cy) * (y - cy)) / (3.0 + 4.0 * tr));
                c += float3(1.0, .78, .5) * bead * zone * (.4 + .9 * tr) * live;
            }
            return c;
        }
        """;
}
