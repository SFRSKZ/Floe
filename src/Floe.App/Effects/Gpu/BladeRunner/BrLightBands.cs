namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 02 — the light bands (title sequence, 36.8–38.5 s): a wide band of lit windows across the strip with black above and
/// below, a partial band along the top and a thin one at the foot. Dark posts cut each band into tall bars; the light
/// is warm tungsten — deep orange to amber to gold, the hottest rows a pale yellow-white — with now and then a thin
/// ice-blue bar.
/// The bars stand still and play like an equaliser: each is one stretch of the spectrum, bass on the left, and fills
/// from its foot up row by row as its band rises, the top row burning white-gold, then empties slowly. A kick sends a
/// wave of light from the middle out to both ends. In silence the rows rest as a dim, still ember.
/// Towards the strip's two ends the picture swells as through a wide lens: the ends are pulled up and down and
/// forward, the bars there taller and wider than in the middle.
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

    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.3f, .1f, .5f, .06f);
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
            float3 deep = float3(.5, .11, .012), amber = float3(1.0, .33, .045), gold = float3(1.0, .56, .17);
            float3 tint = lerp(lerp(deep, amber, smoothstep(.2, .55, warm)), gold, smoothstep(.72, .92, warm));
            float st = Noise(float2(x / (2.4 * Dip) + id * 3.1, y / (38 * Dip)));
            return tint * (.5 + .7 * st);
        }

        // posts: rounded dark pillars with soft edges; pp the pitch, returns 0 on a post, 1 in a window
        float Post(float s, float pp, float wpx)
        {
            float f = frac(s / pp);
            float d = min(f, 1 - f) * pp;
            return smoothstep(wpx * .5 - .9 * Dip, wpx * .5 + 1.3 * Dip, d);
        }

        float3 Scene(float2 p)
        {
            float H = Size.y;
            // the lens: towards both ends of the seen stretch the picture is magnified, more the nearer the end, so
            // the ends swell up, down and forward. On the taskbar the icons and the tray are wiped off the strip, so
            // the lens is framed on what is left between them (View), not on the screen's edges. Monotonic, so
            // nothing folds over; the middle is left as it is.
            float vl = View.x * Size.x, vr = View.y * Size.x, vm = .5 * (vl + vr), vh = max(.5 * (vr - vl), 1.0);
            float d = (p.x - vm) / vh, a = abs(d);
            float lens = smoothstep(.58, 1.0, a);
            float a2 = a - .17 * lens * lens * lens;
            float cy = H * .55;
            p = float2(vm + sign(d) * a2 * vh, cy + (p.y - cy) / (1 + .85 * lens * lens));

            float3 w = Wing(p.x);
            if (w.y == 0) return (float3)0;
            float id = w.y > 0 ? 500 : 0;
            float b = BandW(w.x);
            // a row now and then tears sideways for a frame (only while sound plays)
            float tb = floor(p.y / (7 * Dip)), tt = floor(Clock * 7.0);
            float s = w.z + smoothstep(.02, .12, Level) * step(.97, Hash(float2(tb + id, tt))) * (Hash(float2(tb + 3, tt)) - .5) * 12 * Dip;

            // three bands with black between: a partial one along the top, the main one, a thin one at the foot;
            // the main band's top and bottom step from one run of bars to the next
            float yn = p.y / H;
            float tier = yn < .25 ? 0 : (yn < .875 ? 1 : 2);
            float pp = (15 + 7 * Hash(float2(floor(s / (150 * Dip)), id + tier * 7 + 1))) * Dip;
            float sp = s + tier * pp * .37;
            float cell = floor(sp / pp);
            float grp = floor(cell / (2 + floor(Hash(float2(floor(cell / 6), id + tier)) * 4))) + id + tier * 31;
            float edgeA = tier == 0 ? -4 * Dip : (tier == 1 ? H * (.3 + .06 * Hash(float2(grp, 3))) : H * (.9 + .03 * Hash(float2(grp, 3))));
            float edgeB = tier == 0 ? H * (.17 + .05 * Hash(float2(grp, 4))) : (tier == 1 ? H * (.84 - .06 * Hash(float2(grp, 4))) : H + 4 * Dip);
            float inTier = smoothstep(edgeA - 1.0 * Dip, edgeA + 1.5 * Dip, p.y) * smoothstep(edgeB + 1.0 * Dip, edgeB - 1.5 * Dip, p.y);

            // the picture, each colour channel seeing the posts a hair apart (warm and cool fringes)
            float3 Lc = Behind(s, p.y, id + tier * 3.0);
            // now and then a bar of ice blue among the warm ones, as in the frame
            float cool = step(.94, Hash(float2(cell, grp + 21)));
            Lc = lerp(Lc, float3(.12, .42, 1.1) * (.45 + .5 * Lc.r), cool);
            float wpx = (3.2 + 1.6 * Hash(float2(grp, 8))) * Dip;
            // the channel split is kept to a third of a pixel on screen: magnified by the lens it would draw red lines
            float fr = .35 * Dip / (1 + .7 * lens);
            float3 post = float3(Post(sp - fr, pp, wpx), Post(sp, pp, wpx), Post(sp + fr, pp, wpx));
            float rib = .9 + .1 * sin(s / (1.3 * Dip) * 3.14159);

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
            float rest = .1 + .05 * Hash3(cell, ri, grp + 5);
            float rowL = rest + on * (.5 + .9 * bc) + head * .6 + wave * (.35 + .9 * on);
            float flash = saturate(head * (.4 + bc) + wave * on * .6);
            float3 rowC = lerp(Lc, float3(1.0, .8, .5) * 1.4, flash * (1 - cool));

            float3 c = rowC * post * rib * lvl * rowL * lerp(.35, 1.0, seam) * inTier;
            // the posts are not black: a faint lit edge where they meet the light
            c += Lc * .05 * (1 - post.g) * inTier * lvl;

            // behind the bands: near-black blue with fine dust
            float2 dq = float2(s * .6, p.y);
            float2 dg = floor(dq / (.9 * Dip));
            float dh = Hash(dg + id);
            float dd = length(frac(dq / (.9 * Dip)) - .5);
            float dust = step(.93, dh) * saturate((.5 - dd) * 3.0) * (.15 + .5 * Hash(dg + 5.1)) * (.5 + Noise(dq / (25.0 * Dip)));
            float3 sky = float3(.002, .004, .012) * (.5 + Noise(dq / (30.0 * Dip))) + float3(.3, .4, .8) * dust * (.02 + .06 * b);
            c += sky * (1 - inTier * post.g);
            // the lens gathers a little more light at the ends
            return c * (1 + .3 * lens * lens);
        }
        """;
}
