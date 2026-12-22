// F20 the warm mass, clicked. One shot of 0.9 s (AGE, driven by the click; u = AGE / 0.9).
// One idea: a door of light opens through the icon. A white slit stands in its middle, then its two edges run
// outwards; the icon bends and parts into colours where they pass, and what lies behind them is still hot.

// the icon's own cell: the light never goes under the neighbours (they start 35 DIP from this icon's middle)
float Tile(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r; }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float u = AGE / 0.9;
    if (u >= 1.0) return icon;
    float slit = smoothstep(0.0, 0.07, u);
    float s = saturate((u - 0.08) / 0.58);
    float run = 1.0 - (1.0 - s) * (1.0 - s) * (1.0 - s);
    float at = run * 33.0, left = 1.0 - s;
    float e = abs(p.x) - at;                       // behind the edge negative
    float dir = p.x < 0 ? -1.0 : 1.0;
    float power = slit * left * sqrt(left);

    // the edge is a lens: it pulls the picture along, each colour by its own amount
    float lens = Glow(e, 5.5) * 6.0 * power * dir;
    float4 ir = ICON(ToUv(p - float2(lens * 0.70, 0))), ig = ICON(ToUv(p - float2(lens, 0))), ib = ICON(ToUv(p - float2(lens * 1.35, 0)));
    float4 c = float4(ir.r, ig.g, ib.b, max(ig.a, max(ir.a, ib.a) * 0.9));

    float3 warm = lerp(float3(1.0, 0.52, 0.12), float3(1.0, 0.20, 0.34), saturate(0.5 + p.x / 50.0));
    float tall = 1.0 - smoothstep(20.0, 31.0, abs(p.y)) ;
    // the glass cell lights up as far as the door is open
    float t = Tile(p, float2(32.0, 30.5), 17.0);
    float cell = Fill(t) * Fill(e) * (1.0 - smoothstep(0.55, 0.98, u));
    float3 slab = warm * (0.36 + 0.62 * saturate(abs(p.x) / 32.0)) * cell * (1.0 - 0.6 * exp(-max(Dist(uv), 0.0) / 2.3));
    c = Over(c, float4(slab, cell * 0.80));

    // what the edge has just crossed is overexposed and cools down
    float heat = Fill(e) * exp(min(e, 0.0) / 10.0) * power;
    float3 light = warm * heat * 0.85 * max(c.a, 0.0);
    // the edge: three hairlines, red ahead
    float3 line3 = float3(Glow(e - 1.0, 0.9), Glow(e, 0.9), Glow(e + 1.0, 0.9)) * power * 1.5;
    float bound = Fill(t) * (0.35 + 0.65 * tall);
    light += line3 * bound + warm * Glow(e, 4.0) * power * 0.5 * bound;
    c = Add(c, light, saturate(max(line3.g, line3.r) * bound));
    return c * Room(p);
}
