namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 02 — the light bands (title sequence, 36.8–38.5 s): a wide band of lit windows across the strip with black above and
/// below, a partial band along the top and a thin one at the foot. Dark posts cut each band into tall bars; the light
/// is warm tungsten — deep orange to amber to gold, the hottest rows a pale yellow-white — with now and then a thin
/// ice-blue bar.
/// The bars stand still and play like an equaliser: each is one stretch of the spectrum, bass on the left, and fills
/// from its foot up row by row as its band rises, the top row burning white-gold, then empties slowly. A kick sends a
/// wave of light from the middle out to both ends. In silence the rows rest as a dim, still ember.
/// High contrast: black between the bands and on the posts, dark amber bodies, the lit rows hot and crisp.
/// Toward the strip's two ends the bars are pulled a little outward, each one whole: they keep their width and never
/// run into each other, only the dark posts between them widen. Over that the glass bottles' lens parts red from blue.
/// </summary>
public sealed class BrLightBands : BrScene
{
    // MilkDrop mode: each band slides sideways as one piece with the mids and its band, cut where the design cuts its tiers, so its cells and posts keep their shape
    private const string Shape = """

        float2 Shape(float2 p)
        {
            float b = BandX(p.x);
            // the same tiers the scene draws: a partial band on top, the main one, a partial one at the foot
            float yn = p.y / Size.y;
            float tier = yn < .25 ? 0 : (yn < .875 ? 1 : 2);
            float lane = Noise(float2(tier * 7.3, Clock * .9)) - .5;
            return float2(lane * 2.0 * (Mid * 40.0 + b * 24.0) * SideX(p.x), 0);
        }

        """;

    public BrLightBands() : base(Body, Shape, 0, Hex(0xFFB24A), Hex(0xFFD27A), Hex(0x2A5CE0), Hex(0xE07A20), Hex(0xFFF4DC)) { }

    // little spill: the black between the bands stays black
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.12f, .04f, .5f, .05f);
    // the ends bend like the edge of a glass, the same lens as the glass bottles
    protected override (float Width, float Strength) Lens => (.07f, .55f);
    // ...but the lens only parts the colours here: the bars keep their width, the scene pulls them outward itself
    protected override float LensWarp => 0f;
    // the bars fill fast and empty slowly, like an equaliser's falling peak
    protected override (float Rise, float Fall) BandEase => (16f, 2.2f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .06f, .12f, .04f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (.3f, 0f, 0f, 3.0f);

    private const string Body = """
        // the light behind the posts, as filmed: warm tungsten, deep orange through amber to gold, in soft vertical
        // streaks (each bar is lit unevenly from below to top), a long slow drift in warmth along the strip
        float3 Behind(float x, float y, float id)
        {
            float warm = Noise(float2(x / (230 * Dip) + id, 3.1));
            // mostly deep orange and amber; gold only in a few warm stretches, so the strip does not read yellow
            float3 deep = float3(.38, .07, .006), amber = float3(1.0, .30, .035), gold = float3(1.0, .56, .17);
            float3 tint = lerp(lerp(deep, amber, smoothstep(.2, .55, warm)), gold, smoothstep(.72, .92, warm));
            float st = Noise(float2(x / (2.4 * Dip) + id * 3.1, y / (38 * Dip)));
            return tint * (.35 + .65 * st);
        }

        // posts: rounded dark pillars with soft edges; l is the place inside the cell (0..pp, the posts at both ends; out of
        // that range is post too), returns 0 on a post, 1 in a window
        float Post(float l, float pp, float wpx)
        {
            float d = min(l, pp - l);
            return smoothstep(wpx * .5 - .45 * Dip, wpx * .5 + .65 * Dip, d);
        }

        // the outward pull near the ends of the seen strip, in screen pixels (negative at the left end)
        float Pull(float x, float vl, float vr, float vm)
        {
            float z = max(View.z * Size.x, 1.0);
            float lt = saturate(1.0 - min(x - vl, vr - x) / z);
            return (x < vm ? -1.0 : 1.0) * lt * lt * 12.0 * Dip;
        }

        float3 Scene(float2 p)
        {
            float H = Size.y;
            // the seen stretch (on the taskbar the icons and the tray are wiped): its ends are where the bars are pulled
            float vl = View.x * Size.x, vr = View.y * Size.x, vm = .5 * (vl + vr), vh = max(.5 * (vr - vl), 1.0);
            float a = abs((p.x - vm) / vh);

            float3 w = Wing(p.x);
            if (w.y == 0) return (float3)0;
            float id = w.y > 0 ? 500 : 0;
            float b = BandW(w.x);
            // a row now and then tears sideways for a frame (only while sound plays)
            float tb = floor(p.y / (7 * Dip)), tt = floor(Clock * 7.0);
            float s = w.z + smoothstep(.02, .12, Level) * step(.97, Hash(float2(tb + id, tt))) * (Hash(float2(tb + 3, tt)) - .5) * 12 * Dip;
            // the bars near the ends are pulled outward whole: find the bar from where it came from (s0), then move it by the
            // pull at its own middle, so every bar keeps its width and only the posts between them widen (w.y turns screen
            // x into the wing's s)
            float s0 = s - Pull(p.x, vl, vr, vm) * w.y;

            // three bands with black between: a partial one along the top, the main one, a thin one at the foot;
            // the main band's top and bottom step from one run of bars to the next
            float yn = p.y / H;
            float tier = yn < .25 ? 0 : (yn < .875 ? 1 : 2);
            float pp = (15 + 7 * Hash(float2(floor(s0 / (150 * Dip)), id + tier * 7 + 1))) * Dip;
            float cell = floor((s0 + tier * pp * .37) / pp);
            float sc = (cell + .5) * pp - tier * pp * .37;          // the bar's middle before the pull
            float sb = s - Pull(p.x + (sc - s) * w.y, vl, vr, vm) * w.y;   // this pixel inside the bar, moved whole
            float sp = sb + tier * pp * .37;
            float loc = sp - cell * pp;                              // 0..pp across the cell; outside it is a widened post
            float grp = floor(cell / (2 + floor(Hash(float2(floor(cell / 6), id + tier)) * 4))) + id + tier * 31;
            float edgeA = tier == 0 ? -4 * Dip : (tier == 1 ? H * (.3 + .06 * Hash(float2(grp, 3))) : H * (.9 + .03 * Hash(float2(grp, 3))));
            float edgeB = tier == 0 ? H * (.17 + .05 * Hash(float2(grp, 4))) : (tier == 1 ? H * (.84 - .06 * Hash(float2(grp, 4))) : H + 4 * Dip);
            float inTier = smoothstep(edgeA - 1.0 * Dip, edgeA + 1.5 * Dip, p.y) * smoothstep(edgeB + 1.0 * Dip, edgeB - 1.5 * Dip, p.y);

            // the picture, each colour channel seeing the posts a hair apart (warm and cool fringes)
            float3 Lc = Behind(sb, p.y, id + tier * 3.0);
            // now and then a bar of ice blue among the warm ones, as in the frame
            float cool = step(.94, Hash(float2(cell, grp + 21)));
            Lc = lerp(Lc, float3(.12, .42, 1.1) * (.45 + .5 * Lc.r), cool);
            float wpx = (3.2 + 1.6 * Hash(float2(grp, 8))) * Dip;
            // the channel split is kept to a third of a pixel on screen
            float fr = .35 * Dip;
            float3 post = float3(Post(loc - fr, pp, wpx), Post(loc, pp, wpx), Post(loc + fr, pp, wpx));
            float rib = .9 + .1 * sin(sb / (1.3 * Dip) * 3.14159);

            // the bar itself does not blink: a steady glow of its own
            float lvl = (.55 + .45 * Hash(float2(cell, grp + 7))) * (tier == 1 ? 1.0 : .7);

            // the rows inside it follow the music like an equaliser: every bar is one stretch of the spectrum, bass on the
            // left, treble on the right, and as its band rises the bar fills from the foot up, row by row; as the band
            // sinks it empties the same way, slowly. The row at the top of the fill burns white-gold. A kick sends a wave
            // of light out from the middle to both ends: as it passes, the lit rows flare and the dark ones glow for a
            // moment. In silence the rows rest as a dim, still ember.
            float rowH = (tier == 1 ? 2.8 : 2.2) * Dip;
            float ry = (p.y - edgeA) / rowH, ri = floor(ry), rf = frac(ry);
            float seam = smoothstep(0, .22, rf) * smoothstep(1, .78, rf);
            float uc = saturate(((cell + .5) * pp - tier * pp * .37) / max(WingPx(w.y), 1));
            float bc = saturate(BandW(uc) * 1.15);
            float nR = max((edgeB - edgeA) / rowH, 1.0);
            float rb = nR - 1.0 - ri;                                   // rows counted from the foot
            float top = bc * nR;                                        // how many rows the band fills
            float on = saturate(top - rb);                              // full below the top, the top row part-lit
            float head = saturate(1.0 - abs(top - rb - .5)) * step(.5, top);   // the row the fill has reached
            float live = smoothstep(.02, .1, Level);
            float wa = KickAge * 1.6;                                   // the kick's wave, running out from the middle
            float wave = exp(-pow((a - wa) / .09, 2.0)) * exp(-KickAge * 2.2) * live;
            // the resting ember is low, so a lit row stands out against it
            float rest = .045 + .03 * Hash3(cell, ri, grp + 5);
            float rowL = rest + on * (.45 + .95 * bc) + head * 1.1 + wave * (.35 + .9 * on);
            float flash = saturate(head * (.55 + bc) + wave * on * .6);
            float3 rowC = lerp(Lc, float3(1.0, .86, .62) * 1.9, flash * (1 - cool));

            float3 c = rowC * post * rib * lvl * rowL * lerp(.22, 1.0, seam) * inTier;
            // the posts are nearly black: only a trace of lit edge where they meet the light
            c += Lc * .012 * (1 - post.g) * inTier * lvl;

            // behind the bands: near-black blue with fine dust
            float2 dq = float2(s * .6, p.y);
            float2 dg = floor(dq / (.9 * Dip));
            float dh = Hash(dg + id);
            float dd = length(frac(dq / (.9 * Dip)) - .5);
            float dust = step(.93, dh) * saturate((.5 - dd) * 3.0) * (.15 + .5 * Hash(dg + 5.1)) * (.5 + Noise(dq / (25.0 * Dip)));
            // kept far down: the film's gamma would lift any blue here into a navy haze between the bands
            float3 sky = float3(.0002, .0004, .0012) * (.5 + Noise(dq / (30.0 * Dip))) + float3(.3, .4, .8) * dust * (.006 + .02 * b);
            c += sky * (1 - inTier * post.g);
            return c;
        }
        """;
}
