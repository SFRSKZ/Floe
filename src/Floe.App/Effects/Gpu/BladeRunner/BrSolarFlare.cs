namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 11 — the solar flare (the title sequence's loop, 5.2 s): not a city, though it reads as one. Columns of text turned a
/// quarter round, running down the picture, the letters so blurred and so few that nothing legible is written; each
/// letter a ring of light (a bokeh with the glyph inside it), the rest smaller marks, and here and there a tall bright
/// capsule where a column is lit solid. A few columns are a cold pale grey-blue, the rest amber. They stand in three
/// strata: an upper one, a broad bright one, and under a dark gap a dimmer one, the broad one's reflection on water —
/// rippled, streaked sideways in thin lines.
/// The take breathes once every 5.2 s: out of focus the rings melt into a bright soft haze that smears sideways across
/// the whole band, the colours part red from blue at every edge; pulled into focus the picture drops to a third of its
/// light and every ring and letter stands crisp. The picture steps at about 16 changes a second, and every 0.625 s the
/// rows tear sideways for a moment, row by row.
/// The columns are the sound: each is a band of the spectrum and glows as it plays; a kick pulls the focus and tears
/// the rows. In silence the clock stops and the picture rests as a still.
/// The colours are the take's own mean colours at the same places, held constant (the ramp below): the dull sky red,
/// the amber of the strata, the cream of the broad one, the near-white of the hot cores.
/// </summary>
public sealed class BrSolarFlare : BrScene
{
    // film: a wide bloom and a sideways streak (the smear), the grain of the print, the grille's fine vertical lines
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.5f, .5f, 1.1f, .09f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .3f, .28f, .3f);
    protected override (float Slip, float Mesh, float Burn, float Pitch) Material2 => (0f, .12f, .2f, 3f);

    // the bands rise and fall at the pace of the take's light: quick up, slow down
    protected override (float Rise, float Fall) BandEase => (14f, 3f);

    // the forms keep their place whatever plays: no swelling, the sound only lights or dims the letters
    private const string Shape = """

        float2 Shape(float2 p) { return float2(0, 0); }

        """;

    // the lens at both ends opens with the loud hits and reaches all the way to the middle
    protected override (float Width, float Strength) Lens => (.5f, Math.Clamp(Beat.Pulse * 1.1f, 0f, 1f));

    // the lens only splits the colours at the ends: it never drags a letter from its place
    protected override float LensWarp => 0f;

    public BrSolarFlare() : base(Body, Shape, 0, Hex(0x5A2A12), Hex(0xD9A762), Hex(0xEFCF90), Hex(0xFFF1C8), Hex(0x1E1209)) { }

    private const string Body = """
        static const float S = 10.5;           // the columns' pitch, in design units

        // the distance to one stroke of a glyph (negative inside): ring, small disc, cross, a stroke, a zigzag
        float GlyphD(float2 q, float kind, float r)
        {
            float t = r * .24;
            if (kind < .24) return abs(length(q) - r) - t;
            if (kind < .42) return length(q) - r * .55;
            float a = r * .62;
            if (kind < .62) return min(SdfSegment(q, float2(-a, -a), float2(a, a)), SdfSegment(q, float2(-a, a), float2(a, -a))) - t;
            if (kind < .82) return SdfSegment(q, float2(-r * .9, 0), float2(r * .9, 0)) - t;
            return min(min(SdfSegment(q, float2(-a, -a), float2(a, -a)), SdfSegment(q, float2(a, -a), float2(-a, a))), SdfSegment(q, float2(-a, a), float2(a, a))) - t;
        }

        // one stratum of text columns at (xs, y): x is the warm light, y the pale one. sigma is the blur of the edges
        // (the defocus), gain the stratum's own strength, ts the step of the take's own clock
        float2 Stack(float xs, float y, float y0, float y1, float seed, float bandOff, float sigma, float gain, float ts, float front)
        {
            float2 v = 0;
            float ci = floor(xs / S);
            float rowH = (y1 - y0) / 6.6;               // six or seven letters stacked in every column of a stratum
            float rj = floor((y - y0) / rowH);
            for (int n = -1; n <= 1; n++)
            {
                float cc = ci + n;
                float id = cc + seed;
                float present = step(.28, Hash(float2(id, 1.7)));
                float xc = (cc + .5 + (Hash(float2(id, 2.3)) - .5) * .3) * S;
                float lvl = Hash(float2(id, 3.1));
                float band = BandW(saturate((Wing(xc).x * .5) + bandOff));
                float lit = saturate(((band - (Level * .75)) * 4.2) + .12);
                float flick = .55 + .45 * Hash(float2(id, ts + 5.0));
                float pale = step(.8, Hash(float2(id, 6.6)));
                float colGain = gain * present * 1.7 * (.55 + .6 * lvl) * flick;
                float cap = step(.86, Hash(float2(id, 4.9)));
                float amount = 0;
                for (int m = -1; m <= 1; m++)
                {
                    float rr = rj + m;
                    float cy = y0 + (rr + .5) * rowH;
                    float inBand = smoothstep(y0 - rowH * .5, y0 + rowH * .2, cy) * smoothstep(y1 + rowH * .5, y1 - rowH * .2, cy);
                    float hh = Hash(float2(id * 7.1 + rr, 9.3 + seed));
                    float on = step(.2, hh);
                    // a bar of letters: the louder the band, the higher the stack lights up from its foot
                    float fromFoot = saturate((y1 - cy) / (y1 - y0));
                    float vis = lerp(.07, 1.0, saturate(((lit - fromFoot) * 9.0) + .5));
                    // each letter is re-drawn now and then, at its own time, and wanders a little in its cell
                    float born = floor((ts / 16.0) * .9 + Hash(float2(id * 5.3 + rr, 3.3 + seed)) * 9.0);
                    float kind = Hash(float2(id * 3.7 + rr * 1.3, 2.9 + seed + born * 7.7));
                    float2 wander = (float2(Hash(float2(id + rr, born + 1.0)), Hash(float2(id - rr, born + 2.0))) - .5) * float2(S * .16, rowH * .3);
                    float2 q = float2(xs - xc, y - cy) - wander;
                    q = float2(q.y, -q.x);                   // the text turned a quarter
                    float r = rowH * .5 * (.95 + .1 * hh);   // one size down the whole stack
                    float d = GlyphD(q, kind, r);
                    float cover = 1.0 - smoothstep(-sigma, sigma, d);
                    // a slow light walking along the strip: a letter it has passed keeps a short comet tail, the letter's own
                    // shape echoed a few steps behind and fading, never reaching the next letter
                    float dxl = xs - xc;
                    float gone = front - xc;
                    float touched = step(0.0, gone) * exp(-gone / 16.0);
                    float head = exp(-pow(gone / 3.5, 2.0));
                    float tail = 0;
                    for (int j = 1; j <= 3; j++)
                    {
                        float dj = GlyphD(float2(q.x, -(dxl + (j * 1.15))), kind, r);
                        tail = max(tail, (1.0 - smoothstep(-sigma, sigma, dj)) * (1.0 - (j * .26)));
                    }
                    cover = max(cover * (1.0 + (head * .9)), tail * touched * .6);
                    amount += cover * (kind < .24 ? 1.0 : .8) * on * inBand * vis;
                }

                // the solid lit stretch of a capsule column
                float mid = lerp(y0, y1, .3 + .4 * Hash(float2(id, 8.1)));
                float halfH = rowH * (1.4 + 1.6 * Hash(float2(id, 8.8)));
                float dc = SdfBox(float2(xs - xc, y - mid), float2(S * .15, halfH), S * .15);
                float inSpan = smoothstep(y0 - rowH, y0, y) * smoothstep(y1 + rowH, y1, y);
                amount += cap * (1.0 - smoothstep(-sigma, sigma, dc)) * 1.7 * inSpan * (.25 + (.75 * saturate(lit * 1.4)));

                float glow = amount * colGain;
                v += pale > .5 ? float2(0, glow * .8) : float2(glow, 0);
            }

            return v;
        }

        // a seven-segment digit, leaning like the take's: q centred, h the half height; the distance to its lit strokes
        float DigitD(float2 q, int digit, float h)
        {
            static const int mask[10] = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
            int m = mask[digit];
            float w = h * .55, t = h * .12;
            q.x -= q.y * .22;
            float d = 1e3;
            if ((m & 1) != 0) d = min(d, SdfBox(q - float2(0, h), float2(w, t), 0));
            if ((m & 64) != 0) d = min(d, SdfBox(q, float2(w, t), 0));
            if ((m & 8) != 0) d = min(d, SdfBox(q + float2(0, h), float2(w, t), 0));
            if ((m & 2) != 0) d = min(d, SdfBox(q - float2(w, h * .5), float2(t, h * .5), 0));
            if ((m & 4) != 0) d = min(d, SdfBox(q - float2(w, -h * .5), float2(t, h * .5), 0));
            if ((m & 16) != 0) d = min(d, SdfBox(q - float2(-w, -h * .5), float2(t, h * .5), 0));
            if ((m & 32) != 0) d = min(d, SdfBox(q - float2(-w, h * .5), float2(t, h * .5), 0));
            return d;
        }

        // numbers set along the x axis at the strata's edges, here five digits, there two, each slot moving to another
        // place and re-drawing its figures every few steps of the take (the grain of "54213" in the corners)
        float Numerals(float xs, float y, float Hd, float sigma, float t)
        {
            float v = 0;
            for (int slot = 0; slot < 6; slot++)
            {
                // the row of numbers in the gap under the upper stratum read as a stray diagonal mark: left out
                if (slot < 3) continue;
                float turn = floor((t + slot * .9) / 1.9);
                float home = slot < 3 ? .445 : (slot < 5 ? .785 : .135);     // the foot of the upper stratum, of the broad one, the top
                float x0 = Hash(float2(slot * 3.1, turn)) * 3200.0;
                float count = 2.0 + floor(Hash(float2(slot * 7.7, turn + 1.0)) * 4.0);
                float h = 2.7;
                float pitch = h * 1.5;
                float yc = home * Hd + (Hash(float2(slot, turn + 5.0)) - .5) * Hd * .05;
                if (abs(y - yc) > h * 2.0) continue;
                float u = (xs - x0) / pitch;
                float idx = floor(u);
                if (idx < 0 || idx >= count) continue;
                int digit = (int)floor(Hash(float2(idx + slot * 11.0, floor(t * 2.0 + slot) + turn)) * 9.99);
                float d = DigitD(float2((frac(u) - .5) * pitch, y - yc), digit, h);
                v += 1.0 - smoothstep(-sigma, sigma, d);
            }

            return v;
        }

        // the mean colours of the take at the same places, as linear light, by the light's strength: ember, the dull sky
        // red, the amber of the strata, the cream of the broad one, the near-white of the hot cores
        float3 Ramp(float i)
        {
            const float3 ember = float3(.012, .004, .001);
            const float3 sky = float3(.107, .022, .006);
            const float3 amber = float3(.69, .39, .12);
            const float3 cream = float3(.86, .62, .28);
            const float3 hot = float3(1.0, .88, .58);
            float3 c = lerp(ember, sky, smoothstep(0, .18, i));
            c = lerp(c, amber, smoothstep(.18, .6, i));
            c = lerp(c, cream, smoothstep(.6, 1.1, i));
            return lerp(c, hot, smoothstep(1.1, 1.8, i));
        }

        float3 Scene(float2 p)
        {
            float D = Dip / 1.5;
            float x = p.x / D, y = p.y / D, Hd = Size.y / D;
            float yn = y / Hd;
            float t = Clock;
            float ts = floor(t * 16.0);
            float k = Kick();

            // the focus: soft and bright at the start of the take, crisp and a third as bright half way, a kick pulls it soft
            float def = saturate(.5 + .5 * cos(6.2832 * t / 5.2));
            float sigma = lerp(.35, 3.0, def);
            float bright = lerp(.4, 1.0, pow(def, 1.1));

            // every .625 s the rows tear sideways for two frames of the take, harder on a kick
            float ev = floor(t / .625);
            float strong = frac(t / .625) < .14 ? 1.0 : 0.0;
            float rowId = floor(y / 1.6);
            float tearOn = step(.55, Hash(float2(rowId * 1.7, ev + 3.1)));
            float tear = (Hash(float2(rowId, ev)) - .5) * 2.0 * tearOn * strong * 16.0;
            float wob = (Noise(float2(y * .35, ts * .5)) - .5) * 1.4 * (.3 + def);
            float xs = x + tear + wob;

            // the strata: an upper one, the broad bright one, the reflection under a dark gap
            float wA = smoothstep(.12, .17, yn) * (1.0 - smoothstep(.40, .45, yn));
            float wB = smoothstep(.43, .48, yn) * (1.0 - smoothstep(.74, .78, yn));
            float wC = smoothstep(.76, .80, yn);
            float level0 = .6;
            // where the slow lights are: each hit starts one at its own place and sends it on gently, the strata apart
            float wideU = Size.x / D;
            float frontA = (Hash(float2(Seed, 1.0)) * wideU) + (KickAge * 150.0);
            float frontB = (Hash(float2(Seed, 2.0)) * wideU) + (KickAge * 110.0);
            float eps = lerp(.4, 2.8, def);          // the colours part at the edges as the focus goes
            float3 warm = 0, pale = 0;
            for (int ch = 0; ch < 3; ch++)
            {
                float xo = xs + (ch - 1) * eps;
                float2 v = 0;
                [branch] if (wA > .001) v += Stack(xo, y, .16 * Hd, .41 * Hd, 0, .5, sigma, 1.0, ts, frontA) * wA;
                [branch] if (wB > .001) v += Stack(xo, y, .47 * Hd, .75 * Hd, 41, 0, sigma, 1.25, ts, frontB) * wB;
                [branch] if (wC > .001)
                {
                    // the reflection: the broad stratum seen upside down in water, rippled and streaked
                    float yr = 2.0 * .765 * Hd - y;
                    float rip = sin((y * 1.9) + (t * 2.7) + Noise(float2(xo / 40.0, ts * .3)) * 4.0) * (.5 + .9 * def);
                    float streak = Noise(float2(floor(y / 1.4) * 3.7, xo / 120.0 + ts * .1));
                    v += Stack(xo + rip + (streak - .5) * 6.0, yr, .47 * Hd, .75 * Hd, 41, 0, sigma * 1.25, .55, ts, frontB) * wC;
                }

                // the small numbers along the strata's edges are lit amber too
                v.x += Numerals(xo, y, Hd, sigma * .8, t) * (.55 + .5 * level0);
                warm[ch] = v.x;
                pale[ch] = v.y;
            }

            // out of focus the light smears sideways across the whole stratum
            float hz = pow(def, 1.4);
            float lane = Noise(float2(xs / 55.0 + 3.0, ts * .2));
            float level = .7;
            float haze = (wB * .55 + wA * .3 + wC * .2) * hz * (.3 + .7 * lane) * level * (.12 + .88 * smoothstep(.1, .85, yn));
            // a hum of dull sky red over the top, brighter nearer the strata
            // the dull sky red rises from the foot and is gone by the top, so the wallpaper shows through the upper edge
            float rise = smoothstep(.05, .9, yn);
            float sky = (.04 + .08 * def) * rise * rise * (1.0 - wB * .5);

            float3 col;
            col.r = Ramp(warm.r * bright + haze + sky).r;
            col.g = Ramp(warm.g * bright + haze + sky).g;
            col.b = Ramp(warm.b * bright + haze + sky).b;
            col += pale * float3(.5, .62, .75) * .55 * bright;

            // the light streaks of a long exposure, one to a row inside each stratum, deep red where they are faint
            // a hit lays down layers of broad soft light, stacked just under the two gaps like the take's own smears: each layer
            // a thick pale band from one end of the strip to the other, one on top of the next, fading as the hit dies away
            float fl = 0;
            for (int li = 0; li < 8; li++)
            {
                float baseY = li < 4 ? .445 : .775;
                float ly = (baseY + ((li % 4) * .028) + (Hash(float2(li * 3.7, Seed)) - .5) * .012) * Hd;
                // every layer runs the whole strip, end to end, like a row line; only its weight along it varies, in blocks
                float inX = .6 + .4 * smoothstep(.35, .65, Noise(float2(x / 70.0 + li * 5.0, Seed + li)));
                // inside the glow, rows of lit windows stand like a train seen going by, held still
                float rush = li * 61.0;
                float winds = .5 + .5 * sin(((x - rush) / (6.5 + (li % 3))) * 1.0);
                float cars = .5 + .5 * sin((x - rush) / 55.0);
                inX *= .35 + (.65 * lerp(smoothstep(.15, .85, winds), 1.0, .45) * (.55 + (.45 * smoothstep(.3, .7, cars))));
                float th = 1.0 + 1.3 * Hash(float2(li, Seed));
                fl += exp(-pow((y - ly) / th, 2.0)) * inX * (.45 + .55 * Hash(float2(li * 9.9, Seed)));
            }
            col += fl * exp(-KickAge * 6.0) * float3(1.0, .74, .38) * .5;

            // between the focus going and coming the amber passes through green and back
            float greenness = smoothstep(.12, .5, def) * (1.0 - smoothstep(.5, .92, def)) * .65;
            col = lerp(col, float3(col.g * .72, col.g * 1.04, col.b * .5), greenness);

            // the cloth laid over the picture: a fine canvas weave, thin and see-through, taller than wide, its threads
            // crossing, a grain in the cloth itself; it dims the light a little and never hides it
            float2 wq = float2(x / 2.1, y / 3.0);
            float warp = .5 + .5 * sin(wq.x * 6.2832 + Noise(wq * 1.7) * 2.0);
            float weft = .5 + .5 * sin(wq.y * 6.2832 + Noise(wq * 2.3 + 9.0) * 2.0);
            float cloth = lerp(warp, weft, .45) * .6 + Noise(float2(x / 1.3, y / 1.7)) * .4;
            col *= 1.0 - .24 * (1.0 - cloth) * (.6 + .4 * def);
            return col;
        }
        """;
}
