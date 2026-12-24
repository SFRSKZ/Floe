// How the song card arrives in the glass dock; SongIntroEffect puts INTRO_PART in front:
// 1 a beam of light opens the glass and projects the cover, 2 two lights run round the dock's edge and meet in sparks,
// 3 a glass record rolls along the dock and sinks into it, 4 the cover they all lay down, which ends as the card's own.
sampler2D Input : register(s0);
sampler2D SoftArt : register(s1);   // the cover blurred, and as it is
sampler2D SharpArt : register(s2);
sampler2D Noise : register(s3);     // 64 random values a side, the first ones again at the far end
float4 Frame : register(c0);        // the layer's size, and the slot's middle on it (DIP)
float4 State : register(c1);        // seconds, how wide the slot is open, how large the dock is drawn, -1 for a dock along the top
float4 Dock : register(c2);         // the dock's ends from the slot's middle, its height, the slot's full width
float4 Mean : register(c3);
float4 Cast : register(c4);         // the intro (1 to 3), the card's cover (0 spread out, 1 block, 2 label), its middle from the slot's, when it goes there

static const float PI = 3.14159265;
#define T State.x
#define OPEN State.y
#define SPREAD (Cast.y < .5)

float Ez(float x) { x = saturate(x); return x * x * x * (x * (x * 6 - 15) + 10); }
// smoothstep that also runs downwards
float Ss(float a, float b, float x) { x = saturate((x - a) / (b - a)); return x * x * (3 - 2 * x); }
float Top(float3 c) { return max(c.r, max(c.g, c.b)); }
float3 Sat(float3 c, float s) { return max(lerp(dot(c, float3(.25, .6, .15)).xxx, c, s), 0); }
float3 Lit(float3 c) { return c / (.18 + .9 * Top(c)); }
float3 Spec(float x) { float3 d = (x - float3(.80, .50, .20)) / float3(.20, .19, .18); float e = (x - .02) / .10; return exp(-d * d) + float3(.30, 0, .05) * exp(-e * e); }
float3 Soft(float2 u) { float3 c = tex2Dlod(SoftArt, float4(saturate(u), 0, 0)).rgb; return c * c; }
float3 Sharp(float2 u) { float3 c = tex2Dlod(SharpArt, float4(saturate(u), 0, 0)).rgb; return c * c; }
float3 Tone(float2 u) { return Lit(Sat(Soft(u), 1.55)); }
float3 MeanTone() { return Lit(Sat(Mean.rgb * Mean.rgb, 1.4)); }
float Hash(float2 p) { return tex2Dlod(Noise, float4((frac(p / 64) * 64 + .5) / 65, 0, 0)).r; }
float Rand(float2 p)
{
    float2 i = floor(p), f = p - i;
    f = f * f * f * (f * (f * 6 - 15) + 10);
    i -= 64 * floor(i / 64);
    return tex2Dlod(Noise, float4((i + f + .5) / 65, 0, 0)).r;
}
float Box(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return min(max(q.x, q.y), 0) + length(max(q, 0)) - r; }
// p is measured from the slot's middle, up is negative whichever side the dock is on
float Slot(float2 p) { float w = max(OPEN * .5 - 3, .01); return step(3, OPEN) * smoothstep(.5, -.5, Box(p, float2(w, 28), min(12, w))); }
// how far the cover is on its way from the strip to its place on the card
float Going() { return Ez((T - Cast.w) / .6); }
void Over(inout float4 o, float3 k, float a) { o = o * (1 - a) + float4(k, 1) * a; }

#if INTRO_PART == 1
float4 Draw(float2 p)
{
    float4 o = 0;
    float t = T, edge = -Dock.z * .5;
    float on = Ss(0, .30, t) * (1 - Ss(Cast.w + .4, Cast.w + .85, t)), go = Going();
    // the light draws in with the cover and goes out over it
    float wide = lerp(lerp(3, 150, Ez(t - .50)), SPREAD ? 60 : 20, go), aim = SPREAD ? 0 : Cast.z * go;
    float from = edge - 280;
    float sy = (p.y - from) / -from, axis = lerp(70, aim, sy);
    float reach = lerp(edge - 300, 30, Ez(t / .62));
    float w = lerp(2, wide, saturate(sy)), q = (p.x - axis) / w;
    float flick = .92 + .08 * Rand(float2(t * 22, 1));
    if (sy > 0 && p.y < edge + 2)
    {
        float3 k = smoothstep(1.05, .55, abs(q) * float3(.95, 1, 1.05));
        float3 cv = Tone(float2(.5 + .46 * clamp(q, -1, 1), .42 + .12 * sin(t + q * 2)));
        float rays = .30 + Rand(float2(q * 5 + t * .35 + 20, t * .5)) * (.45 + .9 * Rand(float2(q * 17 - t * .5 + 40, 4)));
        float core = exp(-q * q * lerp(1, 6, Ss(1.2, .5, t)));
        float2 h = p * .018 + float2(-t * .22, t * .12);
        float haze = .65 + .6 * (Rand(h) * .55 + Rand(h * 2.03 + 17) * .28 + Rand(h * 4.1 + 31) * .17);
        float into = Ss(0, .45, sy) * Ss(reach + 4, reach - 50, p.y);
        o.rgb += k * lerp(cv, 1, .22 + .5 * exp(-w / 14)) * (rays * .55 + core * .35) * haze * on * flick * into;
        // dust drifting down the light
        [loop] for (int j = 0; j < 2; j++)
        {
            float cell = 15 + 8 * j;
            float2 g = p / cell + float2(sin(t * .7 + j * 3) * .3 + 30, 30 - t * (.35 + .2 * j)), id = floor(g);
            float2 at = float2(Hash(id + j * 9), Hash(id + float2(4, 7))) * .7 + .15;
            float ds = length(frac(g) - at) * cell;
            float tw = .5 + .5 * sin(t * 4 + 40 * Hash(id + 1));
            o.rgb += (cv * .6 + .5) * exp(-ds * ds / .7) * tw * tw * tw * step(.55, Hash(id + 2)) * Ss(1, .3, abs(q)) * on * 1.3 * Ss(reach, reach - 30, p.y);
        }
    }

    // where it meets the glass
    float hit = Ss(.5, .75, t) * on, rx = (p.x - aim) / max(w, 8);
    float3 rc = Tone(float2(.5 + .4 * clamp(rx, -1, 1), .4));
    o.rgb += (rc * .6 + .6) * exp(-abs(p.y - edge) / .9) * exp(-rx * rx * 1.6) * hit * 1.1;
    o.rgb += rc * exp(-max(edge - p.y, 0) / 16) * exp(-rx * rx) * hit * .35 * step(p.y, edge);

    return o;
}
#elif INTRO_PART == 2
float4 Draw(float2 p)
{
    float4 o = 0;
    float t = T, half = Dock.z * .5, right = Dock.y, left = Dock.x;
    float wob = (Rand(float2(p.x * .09 + t * 9 + 100, t * 14)) - .5) * 1.6;
    float d = abs(Box(p - float2((left + right) * .5, 0), float2((right - left) * .5, half), 22) + wob * .5);
    float up = p.y + half, down = half - p.y, side = right - p.x;

    // how far along the edge this point is from the meeting place, going right and going left
    float sr = 1e4, sl = 1e4;
    bool below = down < up;
    if (side < min(up, down)) sr = right + up;
    else if (below) sr = right + Dock.z + side;
    else { sr = p.x; sl = -p.x; }
    float run = pow(saturate(t / .92), 1.7), live = 1 - Ss(.90, 1.0, t);
    float headR = min(right * 2 + Dock.z, 1000) * (1 - run), headL = min(-left, 640) * (1 - run);
    float glow = exp(-d / .75) * 1.5 + exp(-d / 4) * .42 + exp(-d / 16) * .13;
    [loop] for (int i = 0; i < 2; i++)
    {
        float s = i == 0 ? sr : sl, b = s - (i == 0 ? headR : headL);
        float tail = (b > 0 ? exp(-b / 150) : exp(b / 1.5)) * step(s, 5000), head = exp(-b * b / 30);
        float3 k = Tone(float2(frac(s / 210 + .1 * i), .35 + .3 * i));
        o.rgb += lerp(k, 1, saturate(.75 * head + .25 * exp(-d / .8) * tail)) * glow * (tail * 1.05 + head * 1.6) * max(live, (1 - live) * exp(-(t - .95) * 3.2)) * Ss(0, .12, t);
    }

    float m = t - .92;
    if (m > 0)
    {
        float2 q = p + float2(0, half);
        float3 av = MeanTone();
        o.rgb += (av * .5 + .6) * (exp(-dot(q, q) / (60 + 900 * m)) * 1.8 + exp(-abs(q.y) / 1.2) * exp(-abs(q.x) / (30 + 260 * m)) * 1.4
            + exp(-abs(q.x) / 1.1) * exp(-abs(q.y) / 24) * .8 * Ss(12, 0, q.y)) * exp(-m * 7);

        // the sparks: thrown up, slowed by the air, bouncing once on the glass
        [branch] if (m < 1.1 && abs(q.x) < 190 && q.y < 14)
        {
            [loop] for (int j = 0; j < 56; j++)
            {
                float4 r = float4(Hash(float2(j, 1)), Hash(float2(j, 12)), Hash(float2(j, 23)), Hash(float2(j, 34)));
                float life = .35 + .75 * r.z, fade = 1 - m / life;
                float speed = 120 + 330 * pow(saturate(r.y), 1.6), sn, cs;
                sincos(-PI * (.08 + .84 * r.x), sn, cs);
                float2 vel = float2(cs, sn) * speed, x = vel * (1 - exp(-2.6 * m)) / 2.6 + float2(0, 210 * m * m);
                float2 v = vel * exp(-2.6 * m) + float2(0, 420 * m);
                if (x.y > -1) { x.y = -2 - x.y; v.y *= -.5; }
                float len = length(v);
                float2 dir = v / max(len, .01), e = q - x;
                float reach = clamp(len * .05, 1.5, 17), al = clamp(dot(e, -dir), 0, reach), ds = length(e + dir * al);
                float3 k = Tone(float2(r.w, r.x));
                o.rgb += lerp(k, float3(1, .95, .88), .55 * saturate(fade)) * (exp(-ds * ds / .9) * 1.9 + exp(-ds / 3.2) * .30) * max(fade, 0) * (1 - al / reach * .7);
            }
        }

        // the two halves of the glass drawing apart
        float seam = abs(abs(p.x) - OPEN * .5), inside = Ss(-1, 3, up) * Ss(-1, 3, down);
        float3 sc = Tone(.5 + float2(p.x / max(OPEN, 20) * .9, p.y / 90));
        o.rgb += (sc * .7 + .5) * (exp(-seam / .8) * 1.3 + exp(-seam / 9) * .35) * inside * (1 - Ez((t - 1.05) / .75)) * Ss(0, .05, m);
    }

    return o;
}
#elif INTRO_PART == 3
// a glass record: light split by its grooves, the cover as its label, blurred by how fast it turns
float4 Disc(float2 q, float R, float turn, float blur)
{
    float r = length(q), RL = R * .64;
    float2 e = q / max(r, .01);
    float groove = .5 + .5 * cos(r * 2 * PI / 1.35);
    float3 band = 0;
    float shine = 0;
    [loop] for (int j = 0; j < 4; j++)
    {
        float sn, cs;
        sincos(-.9 + j * PI * .5 + .35 * sin(turn * .13 + j), sn, cs);
        float across = dot(float2(-e.y, e.x), float2(cs, sn)), along = step(0, dot(e, float2(cs, sn)));
        band += Spec(saturate((r - RL) / (R - RL) * 1.05 - .02)) * exp(-across * across / .045) * along;
        shine += exp(-across * across * 250) * along;
    }

    float3 av = MeanTone();
    float3 c = (band * .85 + shine * .35 + av * .10) * (.45 + .55 * groove) + .015;
    c += (av * .5 + .6) * exp(-abs(r - R + .8) / .5) * .8;
    float3 label = 0;
    [loop] for (int i = 0; i < 9; i++)
    {
        float sn, cs;
        sincos(turn + (i / 8.0 - .5) * blur, sn, cs);
        float2 u = float2(cs * q.x + sn * q.y, -sn * q.x + cs * q.y);
        label += Sharp(float2(u.x, u.y * State.w) / (2 * RL) + .5);
    }

    label = lerp(label / 9, .004, Ss(1.9, 1.4, r));
    label += .5 * exp(-(r - 2) * (r - 2) / .12) + (av + .2) * exp(-(r - RL) * (r - RL) / .25) * .6;
    float in_ = Ss(RL + .5, RL - .5, r);
    return float4(lerp(c, label, in_), lerp(.62, 1, in_)) * Ss(R + .5, R - .5, r);
}

float4 Draw(float2 p)
{
    float4 o = 0;
    const float R = 30;
    float t = T, edge = -Dock.z * .5, far = min(-Dock.x - R, 1060);
    float k = saturate(t / 1.05), rolled = 1 - pow(1 - k, 2.1);
    float x0 = lerp(-far, 0, rolled) + 5 * exp(-max(t - 1, 0) * 7) * sin(max(t - 1, 0) * 16);
    // it comes to rest with its label upright, as the card shows it
    float sink = Ez((t - 1.10) / .62), turn = x0 / R + (sink - 1) * 1.2;
    float speed = (1 - k) * 2.1 * far / 1.05 / R;
    float2 at = float2(lerp(x0, Cast.z, Ez((t - 1.12) / .60)), lerp(edge - R - .5, 0, sink));
    float size = lerp(R, 36, sink) * lerp(.7, 1, Ss(0, .16, t)), fade = SPREAD ? 1 - Ss(2.04, 2.1, t) : 1 - Ss(Cast.w + .1, Cast.w + .55, t);
    float3 av = MeanTone();

    // its trail on the glass
    float b = at.x - p.x, roll = Ss(0, .15, t) * (1 - Ss(1.05, 1.4, t)), line_ = abs(p.y - edge);
    float3 tc = Tone(float2(frac(p.x / 240), .45));
    o.rgb += tc * step(0, b) * roll * (exp(-line_ / .9 - max(b, 0) / 170) * 1.25 + exp(-line_ / 7 - max(b, 0) / 110) * .22);
    o.rgb += (av * .4 + .7) * exp(-length((p - float2(at.x, edge)) * float2(.35, 1)) / 1.6) * roll;

    float inside = Slot(p), below = Ss(edge - .5, edge + .5, p.y);

    // the record, or its reflection in the glass: never both at one point while it rolls
    bool mirror = p.y > edge && at.y + size < edge + 1;
    float2 q2 = float2(p.x, mirror ? 2 * edge - p.y : p.y) - at;
    [branch] if (dot(q2, q2) < (size + 2) * (size + 2))
    {
        float4 disc = Disc(q2, size, turn, min(.12 + speed * .035, 1.4));
        if (mirror) o.rgb += disc.rgb * exp(-(p.y - edge) / 20) * .30 * Ss(0, .1, t);
        else
        {
            // under the dock's edge only the opened slot shows it, and once it lies in the card nothing stands out above
            disc *= lerp(lerp(1, below, Ss(.75, 1, sink)), inside, below * Ss(1.1, 1.2, t)) * fade * Ss(0, .06, t);
            o = float4(o.rgb * (1 - disc.a) + disc.rgb, o.a * (1 - disc.a) + disc.a);
        }
    }

    float m = t - 1.12;
    if (m > 0)
    {
        // light along the cut, and a ripple running out from it
        float cut = sqrt(max(size * size - (at.y - edge) * (at.y - edge), 0)) + 2;
        o.rgb += (av * .5 + .7) * exp(-line_ / .9 - abs(abs(p.x - at.x) - cut) / 9) * (1 - Ss(.45, .75, m)) * 1.1 * Ss(0, .04, m);
        o.rgb += (av * .7 + .4) * exp(-line_ / .9 - abs(abs(p.x) - m * 430) / 22 - m * 4) * 1.1;
    }

    return o;
}
#else
float4 Draw(float2 p)
{
    float4 o = 0;
    float t = T, go = Going(), move = SPREAD ? 0 : go, open = OPEN * .5 - 3;
    bool rolled = Cast.x > 2.5, label = Cast.y > 1.5;
    float3 av = MeanTone();

    // from the strip, or from the rolled record's label, to the block or the label of the card
    bool round_ = rolled && !SPREAD;
    float2 half = round_ ? 23 : float2(max(open, .01), 28);
    float to = label ? 23 : 21;
    float corner = lerp(round_ ? 23 : min(12, half.x), label ? 23 : 2, move), size = lerp(round_ ? 46 : Dock.w, to * 2, move);
    half = lerp(half, to, move);
    float2 q = p - float2(round_ ? Cast.z : Cast.z * move, 0);
    float d = Box(q, half, corner), a = smoothstep(.5, -.5, d) * step(3, OPEN);
    float2 u = .5 + float2(q.x, q.y * State.w) / size;

    float3 img;
    if (rolled)
    {
        img = Sharp(u);
        if (!SPREAD) a *= step(Cast.w, t);
    }
    else if (Cast.x < 1.5)
    {
        // the beam: out of focus and too bright, then sharp
        float focus = Ez((t - .95) / .85), split = .03 * (1 - focus), mid = p.x / (OPEN * .3 + 4);
        u = (u - .5) * lerp(1.5, 1, focus) + .5;
        float3 soft = float3(Soft(u + float2(split, 0)).r, Soft(u).g, Soft(u - float2(split, 0)).b);
        img = lerp(soft, Sharp(u), Ss(.45, 1, focus)) * (1 + 2.4 * (1 - focus)) + (1 - focus) * .25 * exp(-mid * mid);
        a *= Ss(.70, 1.05, t);
    }
    else
    {
        // the sparks: streaks of its colours first
        float set = Ez((t - 1.10) / .70);
        u.x = .5 + (u.x - .5) * lerp(.02, 1, set);
        float streak = Rand(float2(p.y * .8 + 50, t * 3)) * .8 + .6;
        img = lerp(Soft(u), Sharp(u), Ss(.35, 1, set)) * lerp(2.8 * streak, 1, set) + (1 - set) * .35 * exp(-abs(p.x) / 40);
        a *= Ss(.92, 1.04, t);
    }

    if (SPREAD)
    {
        // it stays where it is and melts into the card's own soft one
        if (rolled)
        {
            // it runs out from the record, then closes in over its label
            float ring = lerp(34, Dock.w + 34, Ez((t - 1.45) / .70)), r = length(p - float2(Cast.z, 0)), hole = lerp(35.5, -2, Ez((t - 1.72) / .36));
            a *= Ss(ring + 1, ring - 1, r) * Ss(hole - .6, hole + .6, r) * step(1.45, t);
            o.rgb += (av + .3) * exp(-abs(r - hole) / 1.2) * Ss(1.72, 1.82, t) * step(0, hole) * .7;
            o.rgb += (av + .4) * exp(-abs(r - ring) / 2.5) * Slot(p) * Ss(1.45, 1.55, t) * (1 - Ss(1.85, 2.1, t));
        }

        img = lerp(img, Soft(u) * .5, go);
        a *= lerp(1, Ss(0, 70, open - abs(p.x)), go) * (1 - Ss(Cast.w + .35, Cast.w + .8, t));
    }
    else a *= 1 - Ss(Cast.w + .6, Cast.w + .88, t);

    Over(o, img, a);
    // light along its edge while it moves
    float lit = 4 * move * (1 - move) * (rolled ? .5 : 1);
    o.rgb += lerp(Tone(u), av, .4) * (exp(-abs(d) / .9) * 1.1 + exp(-max(d, 0) / 9) * .30) * lit;
    return o;
}
#endif

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv * Frame.xy - Frame.zw) / State.z;
    p.y *= State.w;
    float4 o = Draw(p);
    // linear light with its coverage to WPF's premultiplied colour, with a grain under the 8 bits' steps
    float a = saturate(max(o.a, Top(o.rgb)));
    float3 c = min(sqrt(max(o.rgb, 0) / max(a, 1e-4)), 1);
    c += (frac(sin(dot(uv, float2(1271.9, 3117.3))) * 43758.5) - .5) / 255;
    return float4(saturate(c) * a, a);
}
