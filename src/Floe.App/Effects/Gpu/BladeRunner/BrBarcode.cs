namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 09 — the barcode take (21.35–23.35 s), built from its parts: tall, thin lines ~6 px apart like pencil strokes on
/// paper, dead straight, grainy inside and broken here and there where the pencil lifted, each with a cyan-white cap at
/// its top end and a hair-thin colour fringe; their glow spreads into the gaps and runs into the neighbours'. Between them
/// dark olive, teal or bronze, or a lit, meshed gold panel; soft pale-blue blocks at some seams, and a dark shade that
/// dips in from the top. The lens bends only at the two ends of the strip. The camera pans along the take with the music.
/// Each line lights on its own when its band passes its own mark, rests dim below it, and in a silent stretch crumbles
/// into loose grains.
/// </summary>
public sealed class BrBarcode : BrScene
{
    // MilkDrop mode: the stripes bend in one slow S-curve as deep as their band, travelling along the strip, and a kick sways them as a whole
    private const string Shape = """

        float2 Shape(float2 p)
        {
            float b = BandX(p.x);
            float bend = sin(p.y / Size.y * 3.1416 + Clock * 3.0 + p.x * .003);
            return float2(bend * b * 22.0 + SideX(p.x) * Kick() * 8.0, 0);
        }

        """;

    public BrBarcode() : base(Body, Shape, 0, Hex(0xFF9A2A), Hex(0xFFF0C8), Hex(0xC83A0C), Hex(0x3A1204), Hex(0x6A5CFF)) { }

    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.3f, .03f, 0f, .07f);
    // the lens bends only at the two ends of the strip: stretched and smeared outward, red and blue parting
    protected override (float Width, float Strength) Lens => (.07f, .55f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .05f, .12f, .04f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (.08f, 0f, 0f, 3f);

    private const string Body = """
        // the take's kinds of stretch: the stripes' colour, what lies between them, whether the gap is a lit panel,
        // and how strongly the stripes show there
        // measured on the 4K take: mostly lemon-yellow and orange stripes, a little ice-blue and a teal seam, all
        // strongly saturated, over a dark warm ground (brown-red, olive), with golden-brown lit panels
        // kinds: 0 ice, 1 yellow, 2 gold panel, 3 bronze, 4 orange-red, 5 dark
        static const float3 SC[6] = { float3(.55, .85, 1.1), float3(1.0, .92, .05), float3(1.0, .6, .1), float3(.8, .42, .1), float3(1.0, .46, .09), float3(.9, .6, .2) };
        static const float3 BG[6] = { float3(.006, .016, .018), float3(.018, .016, .002), float3(.2, .11, .025), float3(.07, .036, .009), float3(.03, .011, .003), float3(.012, .008, .002) };
        static const float PN[6] = { 0, 0, 1, .35, 0, 0 };
        static const float SV[6] = { 1, 1, .75, .55, 1, .3 };

        // how often each kind turns up along the take: 8% ice, 42% yellow, 14% gold, 10% bronze, 16% orange, 10% dark
        float Kind(float seg, float id)
        {
            float h = Hash(float2(seg + id, 31));
            return h < .08 ? 0 : h < .50 ? 1 : h < .64 ? 2 : h < .74 ? 3 : h < .90 ? 4 : 5;
        }

        float3 Scene(float2 p)
        {
            float3 w = Wing(p.x);
            if (w.y == 0) return (float3)0;
            float H = Size.y, yn = p.y / H;
            float id = w.y > 0 ? 300 : 0;
            float tk = floor(Clock * 15.0);                         // the tape's frames: the shake and the grain step on them
            // the take hardly slides: it drifts, and on each kick it is pulled, stretched and springs back (measured
            // in the 4K shot: ~1-2 px a frame, then surges of 5-7 for a third of a second). The pull is uneven along
            // the strip, so the stripes' spacing opens in some stretches and squeezes in others
            float ka = KickAge;
            float spring = (1 - exp(-ka * 14.0)) * exp(-ka * 2.2) * 1.4;     // pulled fast, let go slowly, no shake
            float field = Noise(float2(w.z / 260.0 + id, Clock * .05)) * 2 - 1;
            float elastic = 60.0 * spring * (.35 + .65 * field) * (.4 + .6 * Bass);
            float breathe = 14.0 * (Noise(float2(w.z / 340.0 + id, Clock * .09 + 3.3)) - .5);
            float x = w.z + Clock * 42.0 + id * 7.0 + elastic + breathe;     // the take pans steadily, ~2 px a frame as measured
            float row = floor(p.y);
            float xz = w.z + Clock * 24.0 + id * 7.0 + elastic * .5;  // the coloured ground lies further back: it moves less

            // stretches of one kind each, ~110-260 px, melting into the next over their second half
            float L = 170.0;
            float xb = xz + 70.0 * Noise(float2(xz / 230.0, 4.1 + id + Clock * .03));
            float seg = floor(xb / L), sf = frac(xb / L);
            float k0 = Kind(seg, id), k1 = Kind(seg + 1, id);
            float mixK = smoothstep(.4, 1, sf);
            float3 sc = lerp(SC[(int)k0], SC[(int)k1], mixK);
            float3 bg = lerp(BG[(int)k0], BG[(int)k1], mixK);
            float pn = lerp(PN[(int)k0], PN[(int)k1], mixK);
            float sv = lerp(SV[(int)k0], SV[(int)k1], mixK) * (.6 + .7 * Noise(float2(x / 90.0, 6.6 + id + Clock * .15)));
            // each stretch warms and cools on its own over the take: red-orange, then yellow, then back
            float wv = Noise(float2(seg * .7 + id, Clock * .12));
            sc = lerp(sc, sc * float3(1.05, .86, .6), smoothstep(.35, .8, wv) * .5);
            bg = lerp(bg, bg * float3(1.1, .88, .6), smoothstep(.35, .8, wv) * .4);

            // the stripes: thin pencil lines on paper, dead straight, ~6 px apart, as tall and thin as in the take
            float jRow = (Noise(float2(row * .35, tk * .17)) - .5) * .3;                   // the tape barely shakes
            float xw = x + jRow + 30.0 * Noise(float2(x / 180.0, 2.7));
            float xs = xw / 6.0;
            float sid = floor(xs);
            float dpx = (frac(xs) - .5 - (Hash(float2(sid, 1)) - .5) * .2) * 6.0;     // px from the line's centre
            float hw = .85 + .3 * Hash(float2(sid, 2));                                 // its half width, px
            // a hair-thin colour fringe, red on one side and blue on the other
            float3 dd = float3(dpx + .45, dpx, dpx - .45);
            float3 core = smoothstep(hw + .5, hw - .4, abs(dd));
            // pencil on paper: grainy inside, lighter and darker by the grain, broken where the pencil lifted
            float paper = Hash(float2(floor(xw * 1.5) + id, floor(p.y) + sid * 3.1));
            float pencil = (.55 + .45 * Noise(float2(xw / 1.3, p.y / 1.2 + sid * 3.0))) * lerp(1.0, .45, step(paper, .22));
            float brk = smoothstep(.1, .2, Noise(float2(sid * 5.1 + id, p.y / 7.0 + sid)));
            float top = H * (.07 + .06 * Hash(float2(sid, 4)));
            float env = smoothstep(top - 2, top + 5, p.y) * smoothstep(H - 1, H - 6, p.y);
            float vgrad = lerp(1.15, .75, yn);

            // sound, one stripe at a time: lit past its own mark, dim below it, crumbled to grains when its stretch goes quiet
            // the band fills its stretch the way a meter does: the louder it is, the more of its stripes are lit, so
            // a quiet stretch reads as mostly dark and a loud one as mostly lit
            float b = saturate(BandW(w.x) * 1.35 * (.8 + .35 * Kick()));
            float th = .05 + .6 * Hash(float2(sid, 11));
            float act = smoothstep(th, th + .08, b);
            float sid2 = sid + (dpx > 0 ? 1.0 : -1.0);                                   // the neighbour across the gap
            float th2 = .05 + .6 * Hash(float2(sid2, 11));
            float act2 = smoothstep(th2, th2 + .08, b);
            float thr = .03 + .14 * Hash(float2(sid, 7));
            float dis = saturate((thr - b) / .06);

            float3 hot = sc * core * 2.1 * pencil * brk;
            // the cyan-white cap at the line's top end
            float cap = exp(-pow((p.y - top - 4.0) / 3.5, 2.0));
            hot = lerp(hot, float3(.6, .95, 1.15) * core * 1.5 * brk, cap * .75);
            float3 full = hot * vgrad * env * sv * lerp(.12, 1, act);
            // the glow: each line's light spreads into the gap and runs into its neighbour's, so they merge
            float g1 = exp(-abs(dpx) / 2.3) * lerp(.12, 1, act);
            float g2 = exp(-(6.0 - abs(dpx)) / 2.3) * lerp(.12, 1, act2);
            float3 glowC = sc * (g1 + g2) * .62 * vgrad * env * sv;
            float glowG = saturate(g1 + g2);

            // dissolved: the line falls apart into loose 2-px grains around where it stood, fewer as it goes quiet
            float2 gc = float2(floor((dpx + 3.0) / 2.0 + Hash(float2(sid, row)) * 2.0), row);
            float gh = Hash(gc + float2(sid * 7.1 + id, 0));
            float near = smoothstep(hw * 3.5, hw * 1.5, abs(dpx));
            float crumbM = step(.5 + .45 * dis, gh) * near;
            float3 crumb = sc * crumbM * env * (.05 + .4 * (1 - dis)) * (.7 + .6 * Hash(gc + 3.3));
            float3 stripe = lerp(full + glowC, crumb, dis);

            // between the stripes: a dark mottled ground with stray sparks, or a lit panel under a fine screen mesh
            float mott = .6 + .75 * Noise(float2(xz / 6.0, p.y / 4.0)) * (.65 + .35 * Noise(float2(xz / 23.0, p.y / 17.0 + Clock * .2)));
            float mesh = 1 - .24 * pn * step(.5, frac(floor(xz) * .5)) * step(.5, frac(row * .5));
            float3 ground = bg * .4 * mott * mesh * lerp(1, .45 + 1.1 * glowG, pn * .6);
            ground += sc * step(.997, Hash(float2(floor(xw) * 1.3, row + tk * 5.1))) * .4 * (1 - pn) * yn;
            ground *= lerp(.015, 1, smoothstep(.05, .7, b));         // a quieter stretch lets shadow in between its stripes

            // a soft pale-blue block at some seams
            float sx = sf * L;
            float blue = smoothstep(0, 10, sx) * smoothstep(34, 18, sx) * step(.6, Hash(float2(seg + id, 13)));
            ground = lerp(ground, float3(.03, .24, .2) * (.6 + .3 * Noise(float2(xz / 5.0, p.y / 9.0)) + .5 * glowG) * lerp(.01, 1, smoothstep(.02, .5, b)), blue * .55);

            float3 c = ground * env + stripe;

            // a dark shade dipping in from the top, and the dark lip of the frame
            float sl = H * (.03 + .32 * pow(Noise(float2(w.z / 160.0 + Clock * .35, 21 + id + Clock * .07)), 3.0));
            c *= .04 + .96 * smoothstep(sl - 2, sl + 8, p.y);
            return c * (1 + .3 * Kick());
        }
        """;
}
