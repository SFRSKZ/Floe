// F13 The Lord of the Rings, Rohan: dawn on the fifth day. The sun sits just past the icon's top-left corner, out
// of sight; its light runs over the icon from that corner with a hot leading edge, opens into a fan of shafts
// broken by the shadows of clouds drifting past the sun (white-gold cores, deep gold sides, a little shade between
// them), lays a crisp gold rim on the edges that face it and lights a few motes of dust riding the shafts. One
// shaft is the hero and cuts across the icon, the rest hang off it. A cycle takes six seconds and loops without a
// seam: dark, the light sweeps in, full dawn while the fan swings a few degrees and the clouds slide, then it is
// gone. All of it is light falling on the icon, so it stays inside the icon's own shape.

#define DAWN_PERIOD 6.0
#define RAYS 6.0
// the fan's spread in radians and its middle (pointing down-right, y down)
#define FAN 1.5
#define FAN_MID 0.78

// screen blend of light onto a premultiplied pixel: lifts it toward white without clipping, only where there is icon
float4 Light(float4 c, float3 l)
{
    l = saturate(l);
    return float4(c.rgb + l * (c.a - c.rgb), c.a);
}

// one layer of dust: a mote per cell, drifting slowly down-right with a wobble; returns its crisp coverage
float Motes(float2 p, float cellSize, float t, float seed)
{
    float2 drift = float2(0.5, 0.32) * t * (0.9 + 0.3 * seed);
    float2 q = (p - drift) / cellSize;
    float2 id = floor(q);
    float2 h = H22(id + seed * 13.0);
    // not every cell has one
    if (h.x < 0.58) return 0.0;
    float2 at = 0.3 + 0.4 * H22(id * 1.7 + 3.0 + seed) + 0.1 * float2(sin(t * 0.9 + h.y * TAU), cos(t * 0.7 + h.x * TAU));
    float r = (0.5 + 0.5 * h.y) / cellSize;
    float d = length(frac(q) - at);
    float twinkle = 0.55 + 0.45 * sin(t * (1.5 + 2.0 * h.x) + h.y * TAU);
    return saturate(1.0 - smoothstep(r - AA / cellSize, r + AA / cellSize, d)) * twinkle;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    if (icon.a <= 0.002) return icon;
    float t = Time;
    float ct = frac(t / DAWN_PERIOD) * DAWN_PERIOD;
    // the day: the light comes up over about a second, holds, and is gone again before the loop closes
    float rise = smoothstep(0.15, 1.1, ct);
    float day = rise * (1.0 - smoothstep(4.3, 5.7, ct));
    if (day <= 0.002) return icon;

    // the sun sits just outside the corner and climbs as the day comes up, so the fan swings a few degrees
    float2 sun = float2(lerp(-1.06, -1.16, rise) * HALF, lerp(-1.02, -1.14, rise) * HALF);
    float2 v = p - sun;
    float r = length(v);
    float a = atan2(v.y, v.x) - 0.1 * rise;

    // the sweep: the light's front runs out from the corner, a hot thin line leading it
    float reach = lerp(0.5 * HALF, 3.7 * HALF, smoothstep(0.15, 1.7, ct));
    float lit = 1.0 - smoothstep(reach - 2.0, reach + 2.0, r);
    float front = Glow(r - reach, 1.5) * (1.0 - smoothstep(1.5, 2.4, ct));

    // the shafts: the fan cut into cells, one shaft in each, its width, place and strength its own, edges mostly
    // soft with a firmer inner line; clouds drifting past the sun cut them into pieces that slide along
    float u = (a - (FAN_MID - 0.5 * FAN)) / FAN * RAYS;
    float k = floor(u);
    float hk = H11(k * 7.13 + 2.0);
    float hw = 0.26 + 0.14 * H11(k * 5.77 + 4.0);
    float bend = 0.1 * sin(r * 0.17 - t * 0.9 + hk * TAU) + 0.05 * sin(r * 0.33 + t * 0.5 + hk * 11.0);
    float centre = 0.5 + 0.2 * (H11(k * 3.31 + 9.0) - 0.5) + bend;
    float off = abs(frac(u) - centre);
    float edge = AA / max(r * FAN / RAYS, 0.7);
    float fan = step(0.0, u) * step(u, RAYS);
    float sharp = 1.0 - smoothstep(hw - edge, hw + edge, off);
    float silk = 1.0 - smoothstep(hw * 0.2, hw * 1.4, off);
    float cloud = smoothstep(0.3, 0.68, Fbm(float2(a * 3.2 - t * 0.28, r * 0.022)));
    float shaft = lerp(sharp, silk, 0.6) * fan * cloud;
    float core = (1.0 - smoothstep(0.0, hw * 0.38, off)) * cloud;
    // one shaft is the hero, a little off the corner's diagonal
    float hero = Glow(u - 3.6, 0.9);
    float strength = (0.45 + 0.6 * hk) * (1.0 + 1.0 * hero) / (1.0 + r * 0.014);

    float3 gold = float3(1.0, 0.62, 0.2);
    float3 white = float3(1.0, 0.96, 0.86);
    float3 shaftLight = lerp(gold * 0.5, white, core * 0.95) * shaft * strength;

    // the warm wash the low sun lays over everything it reaches, strongest near the corner
    float wash = saturate(1.0 - r / (2.6 * HALF));
    float3 ambient = float3(0.3, 0.17, 0.05) * wash;

    // the rim: a crisp gold line on the edges that face the sun, with a hotter core right on the edge
    float d = Dist(uv);
    float2 n = Grad(uv);
    float facing = saturate(dot(n, -v / max(r, 1e-3)));
    float rimBand = smoothstep(-2.2, -1.8, d) * (1.0 - smoothstep(-0.45, 0.0, d));
    float rimCore = smoothstep(-1.0, -0.7, d) * (1.0 - smoothstep(-0.4, -0.1, d));
    float3 rim = lerp(gold, white, 0.65) * rimBand * facing * facing * 1.5
               + white * rimCore * facing * facing * 0.9;

    // dust in the shafts only, two sizes
    float dust = Motes(p, 7.0, t, 0.0) + 0.7 * Motes(p, 4.5, t * 0.8, 1.0);
    float3 motes = white * saturate(dust) * saturate(0.1 + 0.9 * (shaft + core)) * 0.85;

    float3 l = (shaftLight + ambient + rim + motes) * lit + white * front * 0.65;
    float4 c = icon;
    // the shade between the shafts: a little darker, so the light has edges to stand against
    c.rgb *= 1.0 - 0.15 * (1.0 - shaft) * lit * day * fan;
    c = Light(c, l * day);
    // the warm cast: the sunlit icon a touch golden, the shade between shafts left as it was
    c.rgb = min(c.rgb * lerp(float3(1, 1, 1), float3(1.04, 0.98, 0.88), wash * lit * day), c.a);
    return c;
}
