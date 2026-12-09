// F17 Erebor, the dwarves' hoard. The icon is a mould that fills with gold: coins pour in from above and heap
// up from its bottom, the mound's surface rising until the whole icon is gold. Each coin is struck metal: a domed
// field and a raised rounded rim, its side showing where it leans, and it mirrors the treasury round
// it (a lit vault above, a dark horizon, the hoard's own glow below, one hard lamp up to the left) so it reads as
// gold, not as paint. Each takes the icon's own brightness, so the full hoard still reads as the icon, struck in
// gold. Then the pour thins to a coin now and then, and single coins catch the lamp with a crisp four-ray glint.

#define FILL 3.0
#define CR 3.4
#define PITCH_X 6.4
#define PITCH_Y 3.6

static const float3 Gold = float3(1.0, 0.72, 0.3);
static const float3 Pale = float3(1.0, 0.93, 0.68);
static const float3 Deep = float3(0.34, 0.18, 0.04);

// the heap's surface over x: a mound, highest in the middle, lumpy, rising with the fill
float Surface(float x)
{
    float k = saturate(AGE / FILL);
    k = lerp(k, k * k * (3.0 - 2.0 * k), 0.6);
    float level = lerp(HALF + 4.0, -HALF - 7.0, k);
    return level + 3.2 * x * x / (HALF * HALF) - 1.6 + 1.8 * (VNoise(float2(x * 0.19, 3.1)) - 0.5);
}

// polished gold with normal n (x right, y down, z to the viewer), mirroring the treasury: the vault's lit ceiling
// above, a dark band just below eye level that gives the metal its contrast, the hoard glowing back from below, and a
// small hard lamp up to the left. tone is the icon's brightness there, f0 the alloy's colour
float3 Metal(float3 n, float tone, float3 f0)
{
    float3 r = float3(0.0, 0.0, -1.0) + 2.0 * n.z * n;
    float3 F = f0 + (1.0 - f0) * pow(saturate(1.0 - n.z), 5.0);
    float3 env = lerp(float3(0.3, 0.22, 0.12), float3(0.78, 0.64, 0.42), saturate(r.y * 1.4));
    env = lerp(env, float3(1.0, 0.95, 0.86), smoothstep(-0.1, 0.6, -r.y));
    env *= 1.0 - 0.42 * Glow(r.y - 0.3, 0.16);
    float lamp = smoothstep(0.91, 0.96, dot(r, float3(-0.42, -0.58, 0.7)));
    return F * (env * tone + 1.9 * lamp * (0.45 + 0.55 * tone));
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
    float d = Dist(uv);
    float mould = Fill(d);
    float3 own = Unpremul(icon);
    // the icon's brightness, struck into the gold
    float tone = 0.22 + 1.25 * pow(saturate(dot(own, float3(0.2126, 0.7152, 0.0722))), 1.3);

    // the heap: three rows of coins round this pixel, back to front, two columns each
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
        // a coin is in once the surface has risen past it; just under the surface it is still settling in
        float settle = saturate((c.y - Surface(c.x)) / 2.2);
        if (settle > 0.0)
        {
            float2 q = Rot(p - c, (j.x - 0.5) * 0.7);
            // lying back at its own angle, turned a little left or right, each a slightly different alloy
            float ct = 0.5 + 0.3 * h;
            float sy = (j.y - 0.5) * 0.7;
            float3 alloy = lerp(float3(1.0, 0.64, 0.24), float3(1.0, 0.8, 0.42), frac(h * 7.7));
            float4 coin = CoinAt(q, CR * lerp(0.72, 1.0, settle), ct, sqrt(1.0 - ct * ct), sqrt(1.0 - sy * sy), sy,
                                 tone * (0.9 + 0.2 * j.y), alloy);
            heap = Over(coin, heap);
            // now and then a coin catches the light: a short flash, a few seconds apart, never all at once
            float flash = saturate(1.0 - abs(frac(Time * 0.27 + h * 7.3) - 0.5) * 18.0) * settle;
            glint = max(glint * (1.0 - coin.a), flash * Star(q - float2(-1.0, -0.9), 3.6));
        }
    }
    // between the coins the hoard is deep shadow
    float under = Fill(Surface(p.x) + 1.5 - p.y);
    float4 c = Over(Lit(Deep * 0.3 * tone, under * mould), icon);
    c = Over(heap * mould, c);
    // the mould's lip: where the gold meets the icon's edge it rounds over, catching the vault light
    float lip = Band(d + 0.75, 0.45) * heap.a * mould;
    float3 lipN = normalize(float3(Grad(uv) * 0.85, 0.55));
    c.rgb = lerp(c.rgb, Metal(lipN, 0.45 + 0.55 * tone, Gold) * c.a, lip * 0.8);
    // the treasury lamp: once the hoard is full a slow band of light runs across the gold
    float full = smoothstep(FILL, FILL + 1.0, AGE);
    float sweep = Band(p.x * 0.55 + p.y - (frac(Time / 5.5) * 150.0 - 75.0), 2.6) * full * heap.a * mould;
    c.rgb += Pale * sweep * 0.3;
    c = Add(c, Pale * glint * mould, glint * mould);

    // the pour: coins falling in from above, spinning and tumbling; it thins to a coin now and then once full
    float pour = lerp(1.0, 0.1, smoothstep(FILL - 0.6, FILL + 1.2, AGE));
    float4 falling = float4(0, 0, 0, 0);
    [loop] for (int i = 0; i < 7; i++)
    {
        float fi = i;
        float phase = AGE / 0.8 + fi / 7.0;
        float cycle = floor(phase);
        float n = H21(float2(cycle, fi * 3.1));
        if (n < pour)
        {
            float x = (H11(cycle * 7.1 + fi * 3.3) - 0.5) * HALF * 1.4;
            float fall = frac(phase) * 0.8;
            float y = -HALF - 12.0 + 0.5 * 190.0 * fall * fall;
            // it joins the heap where it meets it inside the icon; beside the icon it falls on out of the room
            if (y < HALF + 8.0 && !(y > Surface(x) && DistP(float2(x, y)) < -1.0))
            {
                float spin = AGE * 11.0 + fi * 1.9;
                float cs = cos(spin);
                float tumble = 0.45 * sin(AGE * 3.1 + fi * 2.3);
                float4 coin = CoinAt(p - float2(x, y), CR * 1.05, cos(tumble), sin(tumble), abs(cs),
                                     sin(spin) * sign(cs), 1.0, Gold);
                falling = Over(coin, falling);
            }
        }
    }
    c = Over(falling, c);
    return lerp(icon, c, Room(p));
}
