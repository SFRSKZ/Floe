// S11 Blade Runner, Esper: the icon put under the photo-analysis machine. The picture goes to an amber phosphor
// monochrome under fine scanlines and a hairline grid; a selection box hunts across it, hops to a new spot every
// 1.4 s, and what is inside it is enlarged and sharpened with a small colour fringe; a pale scan line crosses the
// picture now and then and a ruler of ticks runs down its left edge. When the icon becomes active the box starts
// as wide as the icon and zooms in on its first target in 0.9 s. An amber hairline runs the icon's own silhouette,
// so no light leaves the shape.

static const float3 EsAmber = float3(1.0, 0.68, 0.22);
static const float3 EsPale = float3(1.0, 0.90, 0.68);
static const float3 EsDeep = float3(0.55, 0.26, 0.05);

float EsMod(float x, float y) { return x - y * floor(x / y); }

float4 EsLight(float4 c, float3 l)
{
    l = saturate(l);
    return float4(c.rgb + l * (c.a - c.rgb), c.a);
}

// where the box rests on hop n, in DIP from the icon's centre
float2 EsSpot(float n, float k)
{
    float2 h = H22(float2(n * 1.7 + 3.0, n * 0.9 + 11.0));
    return (h - 0.5) * 24.0 * k;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float solid = smoothstep(0.02, 0.3, icon.a);
    if (solid <= 0.0) return icon;
    float d = DistP(p);
    float mask = (1.0 - smoothstep(-1.3, -0.2, d)) * solid;

    float t = Time;
    float k = HALF / 24.0;

    // the lock-in: the box zooms from the whole icon onto its first target
    float x0 = saturate(AGE / 0.9);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);

    // the picture: amber phosphor, scanlines, a hairline grid
    float lum = dot(icon.rgb, float3(0.30, 0.59, 0.11));
    float3 mono = EsDeep * icon.a * 0.35 + EsAmber * lum * 1.05;
    float3 base = lerp(icon.rgb, mono, 0.72 * lk);
    float scan = 0.84 + 0.16 * sin(p.y * 2.9);
    base *= scan;
    float grid = max(Band(EsMod(p.x + 3.0, 6.0) - 3.0, 0.16), Band(EsMod(p.y + 3.0, 6.0) - 3.0, 0.16));

    // the box: hops every 1.4 s with an eased glide, then holds
    float hop = t / 1.4;
    float n = floor(hop);
    float glide = smoothstep(0.0, 0.28, frac(hop));
    float2 centre = lerp(EsSpot(n - 1.0, k), EsSpot(n, k), glide);
    centre = lerp(float2(0, 0), centre, lk);
    float hb = lerp(HALF * 1.1, 8.5 * k, lk) * (1.0 - 0.07 * (1.0 - glide));
    float2 pp = p - centre;
    float bd = max(abs(pp.x), abs(pp.y)) - hb;
    float inside = 1.0 - smoothstep(-AA, AA, bd);

    // inside the box: the picture enlarged 2x and sharpened, red and blue slightly apart
    float2 q = centre + pp * 0.5;
    float4 zr = ICON(ToUv(q + float2(0.45, 0.0)));
    float4 zg = ICON(ToUv(q));
    float4 zb = ICON(ToUv(q - float2(0.45, 0.0)));
    float3 zoom = float3(zr.r, zg.g, zb.b) * 1.0;
    float3 zmono = EsAmber * dot(zoom, float3(0.30, 0.59, 0.11)) * 0.85 + zoom * 0.25;
    float3 inner = lerp(zoom, zmono, 0.45) * (0.8 + 0.2 * sin(p.y * 2.9));
    float zmask = saturate(zg.a * 2.0);
    float3 col = lerp(base * 0.62, inner * zmask + base * (1.0 - zmask) * 0.4, inside);
    float4 c = float4(col, icon.a);

    // the grid shows on the dim picture and fades under the box
    c = EsLight(c, EsAmber * grid * 0.2 * (1.0 - inside) * mask * lk);

    // the box's corner brackets, a pale hairline between them, and a small centre plus
    float edge = Band(bd, 0.5);
    float corner = step(hb - 3.4 * k, min(abs(pp.x), abs(pp.y)));
    float plus = max(Band(pp.x, 0.25) * step(abs(pp.y), 1.6 * k), Band(pp.y, 0.25) * step(abs(pp.x), 1.6 * k));
    float frame = saturate(edge * corner + edge * 0.28 + plus * 0.8);
    c = EsLight(c, EsPale * frame * solid * (0.6 + 0.4 * lk));

    // the scan line: a pale bar crossing the picture once every 3.6 s
    float sy = (frac(t / 3.6) * 2.0 - 1.0) * HALF * 1.15;
    float sl = Band(p.y - sy, 0.35) * 0.9 + Glow(p.y - sy, 2.2) * 0.3;
    c = EsLight(c, EsPale * sl * mask * lk);

    // the ruler: ticks down the left edge, longer every fifth
    float tx = p.x + HALF * 0.9;
    float tick = Band(EsMod(p.y + 2.0, 4.0) - 2.0, 0.22);
    float long5 = step(0.5, 1.0 - abs(EsMod(floor((p.y + 2.0) / 4.0), 5.0) - 0.0));
    float tl = lerp(1.2, 2.6, long5);
    float ruler = tick * (1.0 - smoothstep(tl - AA, tl + AA, abs(tx))) * step(0.0, tx + 0.3);
    c = EsLight(c, EsAmber * ruler * mask * 0.55 * lk);

    // the amber hairline on the icon's own silhouette
    float rim = Band(d + 0.55, 0.32) * solid;
    c = Add(c, EsAmber * rim * 0.95, rim * 0.7);

    return c;
}
