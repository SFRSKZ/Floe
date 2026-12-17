namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 01 — the glass bottles (title sequence, 23.5–25 s): a row of bottles in the lower two thirds of the strip, dark above,
/// standing in a scatter of bright coloured pebbles. Every bottle is a liquid of beads, not a solid: lit from the right,
/// its right side is a dense, bright labyrinth of worm-like threads with a crisp rim, and toward the left it dissolves into
/// lone drops, bigger and fewer, and hollow loops strung with drops. Every drop carries the lens's colour fringe, red-orange
/// on one side and blue on the other, and shines a little past its edge. Up the bottle the colour runs green at the foot,
/// blue-cyan low in the body, a pink label band of glyph clusters, green-turquoise above it, yellow at the shoulder and
/// orange-gold at the neck. A thin thread climbs from the right edge of the neck with bright yellow beads riding up it.
/// The bottles stand side by side, each its own width and height, and their silhouettes never settle: they flow on, slowly,
/// from one bottle shape into another. The liquid never stands still either: it boils in place, each drop swelling and
/// fading and coming back somewhere near, and the whole of it creeps slowly upward. The ends of the strip bend like the
/// edge of a lens, stretched and smeared outward, red and blue parting.
/// Each bottle is one band: as its band rises it fills cluster by cluster, the low clumps first, and empties the same way,
/// slowly, like liquid. At the very top of the sound it overflows: drops spurt from its mouth and drift up, fading. In
/// silence every bottle empties and the strip goes dark.
/// </summary>
public sealed class BrHorizon : BrScene
{
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .04f, 0f, .05f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (0f, 0f, 0f, 3f);
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.5f, 0f, .35f, .06f);
    // the ends of the strip bend like the edge of a lens: stretched and smeared outward, red and blue parting
    protected override (float Width, float Strength) Lens => (.07f, .55f);
    // the bottles fill and empty slowly, like liquid: about 0.8 s either way
    protected override (float Rise, float Fall) BandEase => (3.6f, 3.6f);

    // MilkDrop mode: the bottles sway a little with their band, as if seen through moving water
    private const string Shape = """

        float2 Shape(float2 p)
        {
            float b = BandX(p.x);
            float sway = (Noise(float2(p.x * .03, p.y * .08 + Clock * 2.0)) - .5) * (b * 4.0 + Kick() * 3.0);
            return float2(sway, 0);
        }

        """;

    public BrHorizon() : base(Body, Shape, 0, Hex(0x2EF0A0), Hex(0x18D8D0), Hex(0xB8F030), Hex(0x2A6CFF), Hex(0xE040C0)) { }

    private const string Body = """
        // one of a bottle's shape numbers, flowing on without settling: it drifts from one random value to the next
        float Morph(float id, float k, float T)
        {
            float i = floor(T);
            float f = smoothstep(0.0, 1.0, frac(T));
            return lerp(Hash(float2(id * 7.3 + k, i)), Hash(float2(id * 7.3 + k, i + 1.0)), f);
        }

        // turns a colour round the hue wheel by a angle, keeping its brightness (a rotation in YIQ)
        float3 Hue(float3 c, float a)
        {
            float sn = sin(a), cs = cos(a);
            float y = dot(c, float3(.299, .587, .114));
            float i = dot(c, float3(.596, -.274, -.322));
            float q = dot(c, float3(.211, -.523, .312));
            float i2 = i * cs - q * sn;
            float q2 = i * sn + q * cs;
            return saturate(float3(y + .956 * i2 + .621 * q2, y - .272 * i2 - .647 * q2, y - 1.106 * i2 + 1.703 * q2));
        }

        // half the bottle's width at height h (0 at the foot, 1 at the mouth), in px
        float Profile(float h, float Wb, float Wn, float sh, float bel)
        {
            float body = Wb * (.86 + bel * sin(3.14159 * saturate(h / max(sh, .05))));      // a belly, broad or slim
            float neck = lerp(body, Wn, smoothstep(sh, sh + .16, h));                         // the shoulder into the neck
            return neck;
        }

        // the liquid of beads: metaballs on a jittered grid, each its own size; where they crowd they run together into
        // worm-like threads, a labyrinth of liquid, and where they thin out they part into lone round drops, fewer and
        // bigger. The liquid boils: every drop lives a short while, swelling and fading, and comes back somewhere near; and
        // all of it creeps slowly upward. dense (0..1) says how crowded they are here. Returns the field: 1 at a drop's heart.
        float Drops(float2 q, float dense)
        {
            q.y += Clock * 1.2;
            float2 g = floor(q / 4.2);
            float F = 0;
            float keep = lerp(.3, .97, dense);
            float big = 1.0 - dense;
            [unroll] for (int j = -1; j <= 1; j++)
            [unroll] for (int i = -1; i <= 1; i++)
            {
                float2 cg = g + float2(i, j);
                float life = Clock * .9 + Hash(cg + 9.1) * 7.0;
                float ph = frac(life);
                float2 sd = cg + floor(life) * 17.13;
                float hx = Hash(sd + 3.1), hy = Hash(sd + 7.7), hr = Hash(sd + 1.9);
                float2 ctr = (cg + .5 + (float2(hx, hy) - .5) * .9) * 4.2;
                float r = (.85 + 1.45 * hr * hr) * (1.0 + .45 * big) * (.55 + .45 * sqrt(sin(3.14159 * ph)));
                float2 d = q - ctr;
                F += exp(-(d.x * d.x + d.y * d.y) / (r * r)) * step(Hash(sd + 5.3), keep);
            }
            // in the crowded heart the liquid runs into a labyrinth of thin worm-like threads, broken here and there
            float2 w = q / float2(4.6, 3.8) + float2(Clock * .15, -Clock * .22);
            float n = Noise(w) * .65 + Noise(w * 2.1 + 7.3) * .35;
            float ridge = 1.0 - abs(n * 2.0 - 1.0);
            float worm = smoothstep(.8, .93, ridge) * smoothstep(.5, .85, dense) * step(.3, Noise(q / 7.0 + 3.3 + Clock * .1));
            return max(F, worm * 1.2);
        }

        float3 Scene(float2 p)
        {
            float D = Dip / 1.5;
            float x = p.x / D, y = p.y / D;
            float Wd = Size.x / D, Hd = Size.y / D;
            float live = smoothstep(.02, .1, Level);
            float yg = Hd * .95;                 // where the bottles stand
            float k = Kick();

            float P = 40.0;
            float ci = floor(x / P);
            float3 c = 0;
            float2 g = floor(float2(x, y) / 4.2);

            [unroll] for (int n = -1; n <= 1; n++)
            {
                float id = ci + n;
                if (Hash(float2(id, 1.0)) < .07) continue;                  // a gap here and there
                float T = Clock * .16 + Hash(float2(id, 2.0)) * 9.0;        // its own morph clock
                float xc = (id + .5 + (Morph(id, 3.0, T) - .5) * .14) * P;
                float Wb = P * (.4 + .1 * Morph(id, 4.0, T));                // half the body width: plump, almost touching
                float Wn = Wb * (.25 + .35 * Morph(id, 5.0, T));            // half the neck width
                float sh = .35 + .4 * Morph(id, 6.0, T);                    // where the shoulder starts
                float bel = .02 + .16 * Morph(id, 7.0, T);                  // how much the belly swells
                float Hb = Hd * (.38 + .26 * Morph(id, 8.0, T));            // its height
                float lean = (Morph(id, 9.0, T) - .5) * .5;                 // a slight lean

                float ui = xc / max(Wd, 1.0);
                float e = BandW(saturate(ui + (Hash(float2(id, 10.0)) - .5) * .2));
                float fill = saturate(2.6 * e + .5 * Level) * live;

                // at the very top of the sound the bottle overflows: drops spurt from its mouth and drift up, fading
                float spurt = smoothstep(.8, .97, fill);
                float my = yg - Hb;                                         // the mouth
                if (spurt > 0 && y < my + 1.0)
                {
                    float mx = xc + lean * Wb;
                    [unroll] for (int q = 0; q < 7; q++)
                    {
                        float ph = frac(Clock * (.45 + .25 * Hash(float2(id, q + 20.0))) + Hash(float2(id, q + 30.0)));
                        float px = mx + (Hash(float2(id, q + 40.0)) - .5) * Wn * 2.0 + (Noise(float2(q + id, ph * 3.0)) - .5) * 10.0 * ph;
                        float py = my - ph * Hd * .5;
                        float r = length(float2(x - px, y - py));
                        float3 pc = lerp(float3(.2, .95, .4), float3(.85, .95, .3), Hash(float2(id, q + 50.0)));
                        c += pc * smoothstep(1.5, .4, r) * pow(1.0 - ph, .7) * spurt * 1.2;
                    }
                }

                // a thin thread climbs from the right edge of the neck, and now and then from the right shoulder, like
                // water creeping up a string, with bright yellow beads riding up it; it grows as the bottle fills
                float sf = smoothstep(.25, .85, fill);
                if (sf > 0)
                {
                    [unroll] for (int s = 0; s < 2; s++)
                    {
                        if (Hash(float2(id, 66.0 + s)) < (s == 0 ? .35 : .6)) continue;
                        float h0 = s == 0 ? 1.0 : sh + .05;
                        float y0 = yg - h0 * Hb;
                        float x0 = xc + lean * h0 * Wb + Profile(h0, Wb, Wn, sh, bel) * .75;
                        float Ls = Hd * (s == 0 ? .2 + .25 * Hash(float2(id, 63.0)) : .08 + .1 * Hash(float2(id, 64.0))) * sf;
                        float up = y0 - y;
                        if (up < 0 || up > Ls) continue;
                        float q = up / max(Ls, 1.0);
                        float sx = x0 + q * 1.5 + sin(up * .2 + Clock * 1.3 + id * 2.0 + s) * (.4 + .8 * q);
                        float thread = exp(-pow((x - sx) / .55, 2.0));
                        // the beads: round, bright, riding up at their own pace
                        float by = y + Clock * 9.0;
                        float bi = floor(by / 4.0);
                        float on = step(.62, Hash(float2(bi, id * 3.0 + s)));
                        float bead = exp(-(pow(x - sx, 2.0) + pow(by - (bi + .5) * 4.0, 2.0)) / 1.1) * on;
                        float fade = pow(1.0 - q, 1.1) * sf;
                        c += float3(.25, .85, .35) * thread * .08 * fade;
                        c += float3(1.0, .85, .25) * bead * 1.1 * fade;
                    }
                }

                float h = (yg - y) / Hb;
                if (h < 0 || h > 1.02) continue;
                float dx = x - xc - lean * h * Wb;
                // the outline is never a clean line: it waves, each side its own way, flowing with the shape
                float sd = dx > 0 ? 17.0 : 0.0;
                float hw = Profile(h, Wb, Wn, sh, bel)
                         + (Noise(float2(h * 5.0 + id * 5.0 + sd, T * 1.3)) - .5) * Wb * .4
                         + (Noise(float2(h * 16.0 + sd, T * 2.1 + id)) - .5) * Wb * .16;
                float edge = hw - abs(dx);                                  // px inside its outline
                if (edge < -1.0) continue;

                // filled from the foot up as its band rises; the top of the fill is ragged
                // it fills in clusters: each clump lights when the level passes its own mark, low ones first
                float2 cc = floor(float2(x / 5.0, y / 4.0)) + id * 13.0;
                float mark = h + (Hash(cc) - .5) * .5;
                if (fill * 1.15 - .06 < mark) continue;

                // lit from the right: the right side is dense and bright, the left dissolves
                float dxn = dx / max(hw, 1.0);
                float lit = smoothstep(-.35, .65, dxn);
                // the dense side, worn by a few hollows drifting with the shape
                float wear = Noise(float2(x / 7.0 + id * 3.0, y / 9.0 + T * .7));
                float wear2 = Noise(float2(x / 3.0 - T, y / 3.5 + id));
                float full = smoothstep(.13, .27, wear) * (.9 + .1 * smoothstep(.2, .55, wear2));
                // the dissolving side: lone drops and hollow loops strung with drops
                float loop = smoothstep(.08, .0, abs(Noise(float2(x / 5.5 + id * 3.0, y / 5.5 + T * .6)) - .5));
                float loose = max(loop * .85, .22);
                float dense = lerp(loose, full, lit);
                // the crisp bright rim on the lit side
                float rim = exp(-pow((hw - dx) / 1.6, 2.0)) * step(0.0, dx);
                dense = max(dense, rim);
                // pieces missing along the outline, drifting with the shape
                float chunk = Noise(float2(x / 4.0 + id * 2.0, y / 5.0 - T * .8));
                dense *= 1.0 - smoothstep(.42, .3, chunk) * smoothstep(Wb * .7, 1.0, edge) * (1.0 - rim);
                float inside = smoothstep(-1.0, .5, edge);

                // colour up the bottle: green at the foot, blue-cyan low in the body, green-turquoise above,
                // yellow at the shoulder, orange-gold at the neck
                float tint = Hash(float2(id, 11.0));
                float3 col = float3(.12, .85, .35);
                col = lerp(col, float3(.08, .55, 1.0), smoothstep(.04, .1, h));
                col = lerp(col, float3(.05, .85, .75), smoothstep(.18, .28, h));
                col = lerp(col, lerp(float3(.12, .95, .38), float3(.05, .9, .6), tint), smoothstep(.28, .42, h));
                col = lerp(col, float3(.75, .92, .15), smoothstep(sh + .02, sh + .16, h));
                col = lerp(col, float3(1.0, .62, .14), smoothstep(sh + .14, sh + .32, h) * .75);
                // a few drifting patches: yellow-orange here, turquoise-blue there
                float r1 = Noise(float2(x / 14.0 + id * 4.0, y / 12.0 + T * .5));
                float r2 = Noise(float2(x / 11.0 - T * .4, y / 16.0 + id * 2.0));
                col = lerp(col, float3(1.0, .62, .1), smoothstep(.7, .82, r1) * .45);
                col = lerp(col, float3(.08, .6, 1.0), smoothstep(.28, .18, r2) * .4);
                // every bottle has its own tint: its whole colour run is turned round the hue wheel by its own angle (the
                // shape and the beads are untouched), and the tint drifts a little as it goes
                float turn = (Hash(float2(id, 21.0)) * 2.0 - 1.0) * 2.6 + sin(T * .35 + id * 2.3) * .35;
                col = Hue(col, turn);

                // the label: on most bottles a pink band of glyph clusters, like a printed number, low on the body
                if (Hash(float2(id, 14.0)) > .55)
                {
                    float l0 = .18 + .08 * Hash(float2(id, 15.0));
                    float lb = smoothstep(l0 - .01, l0 + .02, h) * smoothstep(l0 + .1, l0 + .07, h);
                    if (lb > 0)
                    {
                        float gx = floor((x - xc + 40.0) / 1.6);
                        float gy = floor(y / 1.6);
                        float cx = gx - 4.0 * floor(gx / 4.0);                 // three cells of a glyph, then a gap
                        float glyph = step(cx, 2.5) * step(.42, Hash(float2(gx, gy) + id * 7.1 + floor(T * 2.0)));
                        col = lerp(col, float3(1.0, .22, .62), lb * .85);
                        dense = lerp(dense, max(glyph, .15), lb);
                    }
                }

                // the beads, each with the lens's colour fringe: red-orange on one side, blue on the other
                float th = lerp(.68, .42, dense);                             // crowded: they merge; sparse: lone drops
                float Fg = Drops(float2(x, y), dense);
                float Fr = Drops(float2(x - .55, y), dense);
                float Fb = Drops(float2(x + .55, y), dense);
                float3 m = float3(smoothstep(th - .1, th + .1, Fr), smoothstep(th - .1, th + .1, Fg), smoothstep(th - .1, th + .1, Fb));
                float3 bc = col * m.g + float3(1.0, .4, .12) * max(m.r - m.g, 0) * .4 + float3(.25, .3, 1.0) * max(m.b - m.g, 0) * .4;
                bc += float3(.6, .7, .5) * smoothstep(1.1, 2.2, Fg) * .5;   // where drops pile up the heart runs white-hot
                float gain = (.45 + .4 * e + .25 * k) * inside * (.7 + .5 * lit + .6 * rim);
                c += bc * gain;
                // the glow: every drop shines a little past its edge, and the liquid between them glows faintly
                c += col * smoothstep(th * .6, th, Fg) * (1.0 - m.g) * .08 * gain;
                c += col * inside * smoothstep(.3, .8, dense) * .015 * (1.0 + e);
            }

            // the ground: a scatter of bright coloured pebbles the bottles stand in, green, yellow, orange, a few white
            float gb = y - yg;
            if (gb > -4.0 && gb < 3.0)
            {
                float2 pc = floor(float2(x / 3.6, (y + 1.0) / 3.2));
                float2 pj = float2(Hash(pc + 2.3), Hash(pc + 4.1)) - .5;
                float2 po = (pc + .5 + pj * .35) * float2(3.6, 3.2) - float2(0, 1.0);
                float pr = .75 + .7 * Hash(pc + 6.7);
                float pd = length(float2(x, y) - po);
                float tw = .6 + .4 * sin(Clock * 2.0 + Hash(pc) * 30.0);
                float on = step(Hash(pc + 8.9), (.25 + .55 * Level) * live) * smoothstep(3.5, 0.0, abs(po.y - yg));
                float hp = Hash(pc + 11.3);
                float3 pcol = hp < .45 ? float3(.15, .9, .35) : hp < .7 ? float3(.8, .95, .2) : hp < .9 ? float3(1.0, .55, .12) : float3(.85, .95, 1.0);
                c += pcol * smoothstep(pr, pr * .35, pd) * on * tw * (.45 + .5 * Level + .2 * k);
            }
            return c;
        }
        """;
}
