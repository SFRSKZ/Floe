// Rain on the dock's glass: small drops that bead up, hold and dry, and now and then a bigger one that runs down
// the glass leaving a thin wet streak. Nothing is sampled from behind; each drop is a tiny lens drawn as a bright
// pinpoint (top left), a dark lower rim and a soft caustic opposite the light, so it reads as water on the glass.
// The element is clipped to the dock's shape by the host; here everything is in layer pixels (DIP).

sampler2D Input : register(s0);
float4 Rect : register(c0);   // the capsule: left, right, top, bottom
float2 Box : register(c1);    // the layer's size
float Amount : register(c2);  // 0 .. 1, how much rain
float Time : register(c3);    // seconds

float H11(float n) { return frac(sin(n * 127.1) * 43758.5453); }
float4 H14(float n) { return frac(sin(float4(n * 127.1, n * 269.5, n * 419.2, n * 183.3)) * 43758.5453); }

// one drop, premultiplied: q is the offset from its centre in px, r its radius, e 0..1 how formed it is
float4 Bead(float2 q, float r, float e)
{
    float d = length(q) / max(r, 0.001);
    float edge = 1.0 - smoothstep(0.86, 1.0, d);
    float2 n = q / max(r, 0.001);
    float z = sqrt(saturate(1.0 - d * d));
    float spec = 1.0 - smoothstep(0.0, 0.36, length(n - float2(-0.36, -0.42)));
    float caus = 1.0 - smoothstep(0.0, 0.55, length(n - float2(0.30, 0.42)));
    float rim = smoothstep(0.5, 1.0, d) * saturate(dot(n, float2(0.7, 0.7)) * 0.6 + 0.45);
    float alpha = edge * (0.07 + 0.34 * rim + 0.85 * spec + 0.30 * caus * z) * e;
    float lit = (0.95 * spec + 0.45 * caus * z + 0.06 * z) * edge * e;
    return float4(min(float3(lit, lit, lit * 1.04), alpha), alpha);
}

float4 Over(float4 under, float4 top) { return float4(under.rgb * (1.0 - top.a) + top.rgb, under.a * (1.0 - top.a) + top.a); }

// beads that form, hold and dry: one chance per cell of a grid
float4 Beads(float2 pos, float cell, float chance, float biggest, float layer)
{
    float2 id = floor(pos / cell);
    float4 h = H14(id.x + id.y * 57.0 + layer * 131.0);
    float4 g = H14(id.x * 3.7 + id.y * 91.0 + layer * 17.0);
    if (h.x > chance) return 0;
    float tc = frac(Time * (0.02 + 0.03 * h.y) + h.z);
    float form = smoothstep(0.0, 0.10, tc) * (1.0 - smoothstep(0.82, 1.0, tc));
    float r = cell * biggest * (0.45 + 0.55 * h.w) * (0.35 + 0.65 * form);
    float2 centre = (id + 0.30 + 0.40 * g.xy) * cell;
    return Bead(pos - centre, r, form);
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float inkIn = tex2D(Input, uv).a;
    float2 pos = uv * Box;
    float4 acc = 0;

    // the wet streaks and the drops that run: one lane per 22 px
    float lane = floor(pos.x / 22.0);
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float ln = lane + k;
        float4 h = H14(ln * 1.37 + 5.0);
        float on = step(h.w, Amount * 0.6);
        float period = 7.0 + 9.0 * h.y;
        float u = frac(Time / period + h.z);
        // starts at the top, hangs, then slips down and stops short of the bottom
        float slip = smoothstep(0.08, 0.7, u);
        float travel = (Rect.w - Rect.z) * (0.45 + 0.5 * h.x);
        float y = Rect.z - 3.0 + (travel + 6.0) * (slip * slip * (3.0 - 2.0 * slip));
        float x = (ln + 0.25 + 0.5 * h.x) * 22.0 + 1.1 * sin(y * 0.25 + h.z * 6.0);
        float fade = smoothstep(0.0, 0.06, u) * (1.0 - smoothstep(0.88, 1.0, u));
        // the streak above the head
        float dy = y - pos.y;
        float inStreak = step(0.0, dy) * (1.0 - smoothstep(0.0, 34.0, dy));
        float sx = abs(pos.x - x);
        float ribbon = (1.0 - smoothstep(0.25, 0.85, sx)) * inStreak * slip;
        float streak = ribbon * 0.16 * fade * on;
        acc = Over(acc, float4(streak * 0.9, streak * 0.9, streak, streak));
        float4 head = Bead(pos - float2(x, y), 2.3 + 1.6 * h.y, fade * on);
        acc = Over(acc, head);
    }

    // beads in two sizes
    acc = Over(acc, Beads(pos, 17.0, 0.32 * Amount + 0.02, 0.30, 0.0));
    acc = Over(acc, Beads(pos + 5.0, 9.0, 0.5 * Amount + 0.02, 0.30, 1.0));

    // only the capsule's own height
    float inside = step(Rect.z - 8.0, pos.y) * step(pos.y, Rect.w + 2.0);
    acc *= inside * step(0.003, inkIn);
    return acc;
}
