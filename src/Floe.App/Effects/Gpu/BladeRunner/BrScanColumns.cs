namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 14 — the scan columns (title sequence, the damaged-tape frame): black, and standing in it columns of light from the
/// top edge to the foot, wide black between them. The upper half of each is a raster of thick horizontal bars with thin
/// sharp black gaps, every bar ending at its own place so the flanks are ragged, a bright rim along each bar's top. Lower
/// down the bars crack into light broken on water: small wavering cells, outlined bright, dark inside, scattered and
/// thinning; there the flanks bend away on their own, so no column is mirrored. The columns take four looks in turn:
/// violet and magenta bars over blue cells; blue and cyan; the broad one, purple and lilac bars with a rare silver thread
/// and blue cells; pink, violet and magenta bars over blue. A green glint now
/// and then in the cells. Every bar is a bundle of thin compressed threads with the tape's chroma noise along them —
/// short chunks of red, green, yellow, cyan, magenta — and the whole column sits in a gel: a translucent body that bends
/// the threads a little, no glow of its own, nothing behind it but black.
/// The columns are the sound: each is a band of the spectrum and glows as it plays; the bass stirs the water, the
/// treble shivers the bar ends, a kick slips the sync. In silence they dim to a low glow and the water stills.
/// </summary>
public sealed class BrScanColumns : BrScene
{
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.4f, .1f, 1.4f, .1f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .14f, .1f, 0f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (0f, .1f, 0f, 2.5f);

    public BrScanColumns() : base(Body, 0, Hex(0x1E5CFF), Hex(0x3CE6FF), Hex(0xA01028), Hex(0x8A3CFF), Hex(0xBFD8FF)) { }

    private const string Body = """
        float Fbm(float2 q) { return Noise(q) * .65 + Noise(q * 2.3 + 7.1) * .35; }

        // a bar's colour in the upper raster, by the column's look
        float3 BarColour(float fam, float h, float red)
        {
            if (fam < .5) return lerp(float3(.45, .15, 1.0), float3(.85, .15, .6), h);
            if (fam < 1.5) return lerp(float3(.1, .45, 1.0), float3(.3, .8, 1.0), h);
            if (fam < 2.5) return lerp(lerp(float3(.42, .12, .78), float3(.72, .5, .95), h), float3(.45, .5, .8), smoothstep(.82, .95, h) * (1.0 - red) * .6);
            return h < .5 ? lerp(float3(.85, .35, .95), float3(.5, .2, 1.0), h * 2.0) : lerp(float3(.5, .2, 1.0), float3(.95, .2, .6), h * 2.0 - 1.0);
        }

        float3 Scene(float2 p)
        {
            float3 w = Wing(p.x);
            float D = Dip / 1.5;
            float side = w.y > 0 ? 400 : 0;
            float s = w.z / D;
            float L = WingPx(w.y) / D;
            float y = p.y / D, Hd = Size.y / D;
            float yn = y / Hd;
            float k = Kick();
            float t = Clock;
            float tk = floor(t * (6.0 + 18.0 * Treble));

            // a sync slip: now and then a band of rows shifts sideways, harder on a kick
            float slipOn = step(.9 - .12 * k, Hash(float2(floor(y / 6.0) + side, floor(t * 4.0))));
            float sx = s + (Noise(float2(y / 2.0, floor(t * 5.0))) - .5) * (3.0 + 12.0 * k) * slipOn;

            // the raster's rows
            float pitch = 4.0;
            float r = floor(y / pitch);
            float f = frac(y / pitch);

            float3 c = 0;
            float P = 150.0;                     // twice as many columns as the take, each as wide as before
            float ci = floor(sx / P);
            [unroll] for (int n = -1; n <= 1; n++)
            {
                float cc = ci + n;
                float id = cc + side;
                float fam = fmod(abs(cc) + (side > 0 ? 1.0 : 0.0), 4.0);
                float uc = saturate(((cc + .5) * P) / max(L, 1.0));
                float e = saturate(BandW(uc) * 1.2);
                float xc = (cc + .5 + (Hash(float2(id, 2)) - .5) * .5) * P;
                float W = 300.0 * (.09 + .12 * Hash(float2(id, 3))) * (fam > 1.5 && fam < 2.5 ? 1.35 : 1.0) * (.85 + .3 * e);

                // where the raster breaks into water, its own height per column
                float brk = .42 + .16 * Hash(float2(id, 5)) + (Fbm(float2(sx / 40.0 + id, t * .1)) - .5) * .1;
                float low = smoothstep(brk - .06, brk + .18, yn);

                // the flanks: near straight in the raster, bending away on their own below, each side apart
                float wl = W * (1.0 + .06 * (Noise(float2(y / 30.0 + id, 1.0)) - .5) - low * .55 * Fbm(float2(y / 22.0 + id * 3.1, t * .12)));
                float wr = W * (1.0 + .06 * (Noise(float2(y / 30.0 - id, 2.0)) - .5) - low * .55 * Fbm(float2(y / 22.0 - id * 5.3, t * .12 + 3.0)));
                float lean = (Fbm(float2(y / 45.0 + id * 1.7, t * .1)) - .5) * W * 1.4 * low;
                float dx = sx - xc - lean;
                float dist = dx < 0 ? -dx - wl : dx - wr;
                // every bar ends at its own place; the treble shivers the ends
                float endJ = ((Hash(float2(r + id * 9.0, 77.0)) - .5) * .26 + (Noise(float2(r * .4 + id, 5.0)) - .5) * .2 + (Hash(float2(r + id * 9.0, tk)) - .5) * .06 * (.3 + Treble)) * W;
                float inTop = smoothstep(.6, -.6, dist - endJ);
                // the water reaches a little past the flank in scattered pieces
                float inLow = smoothstep(2.0, -2.0, dist - (Noise(float2(sx / 6.0 + id, y / 3.0)) - .5) * W * .4);
                float mask = lerp(inTop, inLow, low);
                if (mask < .002 && dist > 8.0) continue;

                // the gel: the column sits in a soft translucent body that bends what lies inside it a little
                float gx = sx + (Noise(float2(sx / 18.0 + id, y / 9.0 + t * .15)) - .5) * 2.4;
                float gy = y + (Noise(float2(sx / 14.0 - id, y / 11.0 - t * .12)) - .5) * 1.2;
                float gf = frac(gy / pitch), gr = floor(gy / pitch);

                // the raster: each bar a bundle of thin compressed threads, each wavering a little along its run
                float bar = smoothstep(0.0, .1, gf) * smoothstep(.8, .66, gf);
                float sub = gy / (pitch / 3.0) + (Noise(float2(gx / 3.0 + gr * 2.1, t * .4 + id)) - .5) * .6;
                float thread = .25 + .75 * exp(-pow((frac(sub) - .5) / .17, 2.0));
                float rim = exp(-pow((gf - .1) / .06, 2.0));
                float barLvl = (.45 + .55 * Noise(float2(gx / 5.0 + gr * 3.1, id))) * (.6 + .5 * Hash(float2(gr + id * 3.0, 8.0)));
                float h = Hash(float2(gr + id * 13.0, 4.0)) * .7 + Noise(float2(gx / 12.0 + gr, id)) * .3;
                // in the broad column, crimson seeps through from behind
                float red = fam > 1.5 && fam < 2.5 ? smoothstep(.6, .8, Fbm(float2(gx / 14.0 + id, gy / 5.0 + t * .08))) * .8 : 0.0;
                // the tape's chroma noise: short chunks along each thread take other colours
                float th = floor(sub);
                float chunkL = 1.5 + 3.5 * Hash(float2(th, id + 2.0));
                float ch = Hash(float2(floor((gx + Hash(float2(th, 9.0)) * 30.0) / chunkL), th + id * 7.0));
                float3 chroma = ch < .2 ? float3(.95, .1, .12) : (ch < .34 ? float3(.15, .95, .35) : (ch < .43 ? float3(1.0, .82, .2)
                    : (ch < .6 ? float3(.15, .85, 1.0) : (ch < .74 ? float3(.95, .2, .85) : float3(.1, .3, 1.0)))));
                float3 base = BarColour(fam, h, red);
                float3 barCol = lerp(base, chroma, (.45 + .35 * Hash(float2(ch * 7.0, th))) * step(.3, Hash(float2(ch * 13.0, th))) * (fam > 1.5 && fam < 2.5 ? .45 : 1.0));
                float3 top = barCol * bar * thread * barLvl * 1.3 + base * rim * .35;

                // lower down the threads come loose into long wavering filaments, broken with black between
                float2 q = float2(gx / 13.0 + id * 11.0, gy / 1.25 + t * (.15 + .5 * Bass));
                float filA = 1.0 - smoothstep(0.0, .05, abs(Noise(q) - .5));
                float filB = 1.0 - smoothstep(0.0, .04, abs(Noise(q * float2(1.3, 1.6) + 3.3) - .5));
                float scatter = smoothstep(.28, .55, Noise(float2(gx / 22.0 + id, gy / 9.0 - t * .1)));
                float cells = max(filA, filB * .75) * scatter;
                float3 cellCol = lerp(float3(.08, .35, 1.0), float3(.25, .75, 1.0), Noise(float2(gx / 9.0, gy / 4.0 + id)));
                cellCol = lerp(cellCol, chroma, .3);
                cellCol += float3(.1, .9, .4) * step(.985, Hash(floor(float2(gx / 2.0, gy / 2.0)) + floor(t * 2.0))) * cells;


                float3 light = lerp(top, cellCol * cells, low);
                float foot = 1.0 - .5 * smoothstep(.6, 1.0, yn);
                float gain = .25 + 1.6 * e + .3 * k;
                c += light * mask * foot * gain;
            }

            return c;
        }
        """;
}
