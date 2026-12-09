// F17 Erebor, the dwarves' hoard. The icon is a mould that fills with gold, on a six second cycle: coins pour in
// from above while the heaped surface floods up out of the mould's floor and settles level with the brim, the icon
// then reads as struck in gold, and the floor finally gives way so the hoard runs back down into the dark while the
// next pour starts. Each coin is struck metal: a domed field and a raised rounded rim, its side showing where it
// leans, and it mirrors the treasury round it (a lit vault above, a dark horizon, the hoard's own glow below, one
// hard lamp up to the left) so it reads as gold, not as paint. Each takes the icon's own brightness, so the full
// hoard still reads as the icon, and the icon's own light and dark are pressed into the gold as a relief. Coins down
// from the crest sit in the heap's own shade, and the gold lifts the icon it has just covered, which is what draws
// the line of the mound at dock size. Once the brim is reached the pour thins to a coin now and then, and single
// coins catch the lamp with a crisp four-ray glint.

#define LOOP 6.0
// cycle fractions: the brim is reached, the floor gives way, the hoard is gone again
#define FULL 0.42
#define HOLD 0.72
#define SINK 0.985
#define CR 3.3
#define PITCH_X 6.1
#define PITCH_Y 3.5

static const float3 Gold = float3(1.0, 0.72, 0.3);
static const float3 Pale = float3(1.0, 0.93, 0.68);
static const float3 Deep = float3(0.34, 0.18, 0.04);

float Bright(float4 c) { return dot(c.rgb, float3(0.2126, 0.7152, 0.0722)); }

// the mould's floor over the cycle, as a y: the gold floods up out of it fast and heaps on more slowly to the brim,
// holds while the treasury reads struck, then the floor gives way at an even rate; both ends of the cycle meet, so
// the loop has no seam
float Floor(float u)
{
    float p = saturate((u - 0.02) / (FULL - 0.02));
    float up = p * (2.0 - p);
    float down = saturate((u - HOLD) / (SINK - HOLD));
    return lerp(HALF + 6.5, -HALF - 6.0, up * (1.0 - pow(down, 0.8)));
}

// the heap's surface over x: a mound, highest in the middle, lumpy, so the brim closes at the edges last
float Heap(float x, float level)
{
    return level + 3.4 * x * x / (HALF * HALF) - 1.6 + 1.8 * (VNoise(float2(x * 0.19, 3.1)) - 0.5);
}

// polished gold with normal n (x right, y down, z to the viewer), mirroring the treasury: the vault's lit ceiling
// above, a dark band just below eye level that gives the metal its contrast, the hoard glowing back from below, and a
// small hard lamp up to the left. tone is the icon's brightness there, f0 the alloy's colour
float3 Metal(float3 n, float tone, float3 f0)
{
    float3 r = float3(0.0, 0.0, -1.0) + 2.0 * n.z * n;
    float3 F = f0 + (1.0 - f0) * pow(saturate(1.0 - n.z), 5.0);
    float3 env = lerp(float3(0.42, 0.31, 0.16), float3(0.95, 0.78, 0.52), saturate(r.y * 1.4));
    env = lerp(env, float3(1.0, 0.95, 0.86), smoothstep(-0.1, 0.6, -r.y));
    env *= 1.0 - 0.34 * Glow(r.y - 0.3, 0.16);
    // the lamp keeps its colour in the shade instead of flooding it: what the icon has dark stays dark in the gold
    float lamp = smoothstep(0.91, 0.96, dot(r, float3(-0.42, -0.58, 0.7)));
    return F * (env * tone + 1.9 * lamp * (0.3 + 0.7 * tone));
}

// a struck coin, q from its centre, radius r, leaning back by (ct, st) (cos, sin about x) and turned by (cy, sy)
// (about y); cy is kept positive, the face toward the viewer
float4 CoinAt(float2 q, float r, float ct, float st, float cy, float sy, float tone, float3 f0)
{
    float2 sq = float2(max(cy, 0.16), max(ct, 0.16)) * r;
    // the back face sits behind, along the normal: its rim shows as the coin's side
    float2 off = float2(-ct * sy, st) * 0.8;
    float2 l = q / sq;
    float2 le = (q - off) / sq;
    float rf = length(l);
    float re = length(le);
    // screen distance to each ellipse (its value over its gradient), so a coin seen edge-on stays crisp too
    float face = Fill((rf - 1.0) * rf / max(length(l / sq), 1e-3));
    float edge = Fill((re - 1.0) * re / max(length(le / sq), 1e-3));
    float a = max(face, edge);
    if (a <= 0.0) return float4(0, 0, 0, 0);
    // the relief as a slope along the radius, broad enough to hold at dock size: a domed field, the inner wall of
    // the rim, its top rolling off outside
    float s = -0.55 * rf + 1.5 * Glow(rf - 0.74, 0.08) - 0.9 * smoothstep(0.84, 1.0, rf);
    float3 n = normalize(float3(-l / max(rf, 1e-3) * s, 1.0));
    n = float3(n.x, n.y * ct - n.z * st, n.y * st + n.z * ct);
    n = float3(n.x * cy + n.z * sy, n.y, n.z * cy - n.x * sy);
    float3 rgb = Metal(n, tone, f0);
    // a dark hairline round the face, so neighbouring coins part crisply
    rgb *= 1.0 - 0.45 * Band((rf - 1.0) * rf / max(length(l / sq), 1e-3) + 0.3, 0.3);
    // the side: a band of the same metal facing outward, a little darker
    rgb = lerp(Metal(normalize(float3(le, 0.35)), tone, f0) * 0.65, rgb, face);
    return float4(rgb * a, a);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float u = frac(Time / LOOP);
    float d = Dist(uv);
    float mould = Fill(d);
    float own = Bright(icon);
    // the icon's brightness, struck into the gold
    float tone = 0.34 + 1.2 * pow(saturate(own), 1.1);
    // 1 while the brim is closed: the struck-in-gold beat, and the light that plays over the full hoard
    float full = smoothstep(FULL - 0.12, FULL + 0.01, u) * (1.0 - smoothstep(HOLD - 0.03, HOLD + 0.05, u));
    float level = Floor(u);
    float surf = Heap(p.x, level);

    // the heap: three staggered rows of coins round this pixel, back to front, two columns each
    float4 heap = float4(0, 0, 0, 0);
    float glint = 0.0;
    float row0 = floor(p.y / PITCH_Y) - 1.0;
    [loop] for (int k = 0; k < 6; k++)
    {
        float row = row0 + floor(k * 0.5);
        float shift = frac(row * 0.5) * PITCH_X;
        float col = floor((p.x - shift) / PITCH_X) + frac(k * 0.5) * 2.0;
        float2 cell = float2(col, row);
        float2 j = H22(cell + 3.7);
        float h = H21(cell + 17.3);
        float2 c = float2(col * PITCH_X + shift + (j.x - 0.5) * 1.4, row * PITCH_Y + (j.y - 0.5) * 0.9);
        float here = Heap(c.x, level);
        // a coin is in once the surface has risen past it; at the crest it is still settling, so it shows smaller
        // and comes up out of the gold without a pop
        float settle = saturate((c.y - here) / 4.5);
        if (settle > 0.0)
        {
            float2 q = Rot(p - c, (j.x - 0.5) * 0.7);
            // lying back at its own angle, turned a little left or right, each a slightly different alloy
            float ct = 0.5 + 0.3 * h;
            float sy = (j.y - 0.5) * 0.7;
            float3 alloy = lerp(float3(1.0, 0.64, 0.24), float3(1.0, 0.8, 0.42), frac(h * 7.7));
            // the heap shades its own front: a coin well down from the crest is under the gold piled above it
            float deep = lerp(1.0, 0.7, saturate((c.y - here) / 16.0));
            float4 coin = CoinAt(q, CR * lerp(0.7, 1.0, settle), ct, sqrt(1.0 - ct * ct), sqrt(1.0 - sy * sy), sy,
                                 tone * (0.9 + 0.2 * j.y) * deep, alloy);
            coin *= smoothstep(0.0, 0.45, settle);
            heap = Over(coin, heap);
            // now and then a coin catches the light: a short flash, a few seconds apart, never all at once
            float flash = saturate(1.0 - abs(frac(Time * 0.31 + h * 7.3) - 0.5) * 20.0) * settle * (0.35 + 0.65 * full);
            glint = max(glint * (1.0 - coin.a), flash * Star(q - float2(-1.0, -0.9), 3.6));
        }
    }
    // between the coins the hoard is deep shadow; just under the surface the light gets in, and that line is what
    // draws the mound at dock size
    float under = Fill(surf + 1.5 - p.y);
    float crest = Glow(p.y - surf - 1.0, 3.2);
    float4 c = Over(Lit(Deep * tone * lerp(0.25, 1.0, crest), under * mould), icon);
    c = Over(heap * mould, c);

    // the mould's lip: where the gold meets the icon's edge it rounds over, catching the vault light
    float2 lipN2 = Grad(uv);
    float lip = Band(d + 0.7, 0.45) * heap.a * mould;
    float3 lipN = normalize(float3(lipN2 * 0.85, 0.55));
    c.rgb = lerp(c.rgb, Metal(lipN, 0.45 + 0.55 * tone, Gold) * c.a, lip * 0.85);
    // and the wall casts down on the gold just inside it, hardest under the top of the frame where the lamp is
    // cut off, so the hoard sits down in the mould instead of lying on top of it
    c.rgb *= 1.0 - 0.5 * Band(d + 2.1, 1.3) * heap.a * saturate(0.5 - 0.4 * lipN2.y);

    // the gold lights the icon it has just covered: a warm breath of the hoard over the surface, which moves with it
    float breath = Glow(p.y - surf + 2.2, 3.4) * mould * 0.55;
    c = Add(c, Gold * (0.22 + 0.18 * tone) * breath, breath);

    // the treasury lamp: once the brim is reached a slow band of light runs over the gold, and the moment it closes
    // the whole hoard takes the light at once
    float run = saturate((u - FULL - 0.05) / (HOLD - FULL - 0.08));
    c.rgb += Pale * (Band(p.x * 0.5 + p.y - lerp(-42.0, 42.0, run), 3.0) * full * 0.28 + full * 0.03) * heap.a * mould;

    // the icon struck into the gold: its own light and dark are pressed into the surface as a relief (its slope
    // from two samples), lit by the vault lamp, so the full hoard still spells the app and not a gold blob
    float e = 1.0 / TOTAL;
    float2 slope = float2(Bright(ICON(uv + float2(e, 0.0))) - own, Bright(ICON(uv + float2(0.0, e))) - own);
    float3 reliefN = normalize(float3(-slope * (1.6 * icon.a), 0.62));
    float3 lampDir = normalize(float3(-0.45, -0.6, 0.66));
    float face = dot(reliefN, lampDir);
    float sheen = pow(saturate(dot(reliefN, normalize(lampDir + float3(0.0, 0.0, 1.0)))), 14.0);
    float press = heap.a * mould * saturate(icon.a) * (0.45 + 0.55 * full);
    c.rgb = lerp(c.rgb, c.rgb * (1.0 + (face - 0.66) * 1.2) + Pale * sheen * 0.4 * c.a, press);

    c = Add(c, Pale * glint * mould, glint * mould);

    // the pour: coins falling in from above, spinning and tumbling; it thins to a coin now and then once the brim is
    // reached, and lets up while the floor gives way, so the next cycle opens on an empty mould
    float pour = lerp(1.0, 0.1, smoothstep(0.26, 0.5, u) * (1.0 - smoothstep(0.86, 0.98, u)));
    float4 falling = float4(0, 0, 0, 0);
    [loop] for (int i = 0; i < 7; i++)
    {
        float fi = i;
        float phase = Time / 0.85 + fi / 7.0;
        float cycle = floor(phase);
        float n = H21(float2(cycle, fi * 3.1));
        if (n < pour)
        {
            float x = (H11(cycle * 7.1 + fi * 3.3) - 0.5) * HALF * 1.5;
            float fall = frac(phase);
            float y = -HALF - 11.0 + 0.5 * 200.0 * fall * fall;
            // it joins the heap where it meets it inside the icon; beside the icon it falls on out of the room
            if (y < HALF + 8.0 && !(y > Heap(x, level) && DistP(float2(x, y)) < -1.0))
            {
                // each coin spins about the vertical and tumbles about x, so the lamp runs over its face as it falls
                float spin = Time * 11.0 + fi * 1.9;
                float cs = cos(spin);
                float tumble = 0.45 * sin(Time * 3.1 + fi * 2.3);
                float4 coin = CoinAt(p - float2(x, y), CR * 1.05, cos(tumble), sin(tumble), abs(cs),
                                     sin(spin) * sign(cs), 1.0, Gold);
                falling = Over(coin, falling);
            }
        }
    }
    c = Over(falling, c);
    return lerp(icon, c, Room(p));
}
