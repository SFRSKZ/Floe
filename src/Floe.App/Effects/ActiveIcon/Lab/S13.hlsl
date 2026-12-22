// S13 Warm mass, from the dock's own light: a slab of glowing glass stands behind the icon.
// One idea: light with a hard edge. The slab's sides are cut sharp and part into colours there, its middle is calm,
// the icon throws a soft shadow on it and catches its light on the two sides. It opens like a door when it comes.

// the icon's own cell: the light never goes under the neighbours (they start 35 DIP from this icon's middle)
float Tile(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r; }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float open = 1.0 - pow(1.0 - saturate(AGE / 0.45), 3.0);
    float2 h = float2(lerp(1.5, 32.0, open), 30.5);
    float r = min(h.x, 17.0);
    float d = Dist(uv), x = p.x / 32.0;
    float t = Tile(p, h, r);

    float3 tone = lerp(float3(1.0, 0.55, 0.12), float3(1.0, 0.20, 0.24), smoothstep(-0.9, 0.5, x + 0.25 * sin(Time * 0.40)));
    tone = lerp(tone, float3(0.66, 0.18, 0.98), smoothstep(0.30, 1.15, x + 0.12 * sin(Time * 0.27)));
    float breath = 0.88 + 0.12 * sin(Time * 0.9);

    // red leaves the glass widest, blue narrowest
    float3 cover = float3(Fill(Tile(p, h + float2(0.9, 0), r)), Fill(t), Fill(Tile(p, h - float2(0.9, 0), r)));
    float side = saturate(abs(p.x) / max(h.x, 1.0));
    float body = (0.50 + 0.74 * side * side) * (0.80 + 0.26 * p.y / 30.0) * breath;
    float shadow = 1.0 - 0.56 * exp(-max(d, 0.0) / 2.1);
    float rim = Band(t + 0.7, 0.35) * (0.20 + 0.80 * side * side);
    float3 slab = tone * body * cover * shadow + lerp(tone, 1.0, 0.62) * rim * (0.75 + 0.25 * breath);
    float spill = exp(-max(t, 0.0) / 1.9) * (1.0 - cover.g) * 0.34 * smoothstep(35.0, 33.0, abs(p.x)) * side;
    slab += tone * spill;
    float a = saturate(max(cover.g * 0.86, max(slab.r, max(slab.g, slab.b))));

    // the slab's light on the icon itself: its left and right flanks only
    float2 g = Grad(uv);
    float flank = smoothstep(-3.4, -0.3, d) * Fill(d) * g.x * g.x * open;
    float4 c = Over(icon, float4(slab, a));
    c.rgb += tone * flank * 0.62 * icon.a * breath;
    return c * Room(p);
}
