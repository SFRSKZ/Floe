// F13 The Lord of the Rings, Rohan: dawn on the fifth day. A sun rises just past the icon's top-left corner, out of
// sight; its light sweeps over the icon from that corner with a hot leading edge, opens into a fan of soft shafts
// broken by the shadows of clouds drifting across the sun (white-gold cores, deep gold sides, a little shade between
// them), lays a crisp gold rim on the edges that face it and lights a few motes of dust drifting in the shafts. It holds, fades slowly and rises again, about every ten
// seconds. All of it is light falling on the icon, so it stays inside the icon's own shape.

#define DAWN_PERIOD 10.0
#define RAYS 7.0
// the fan's spread in radians and its middle (pointing down-right, y down)
#define FAN 1.25
#define FAN_MID 0.80

// screen blend of light onto a premultiplied pixel: lifts it toward white without clipping, only where there is icon
float4 Light(float4 c, float3 l)
{
    l = saturate(l);
    return float4(c.rgb + l * (c.a - c.rgb), c.a);
}

// one layer of dust: a mote per cell, drifting slowly down-right with a wobble; returns its crisp coverage
float Motes(float2 p, float cellSize, float t, float seed)
{
    float2 drift = float2(0.55, 0.35) * t * (0.9 + 0.3 * seed);
    float2 q = (p - drift) / cellSize;
    float2 id = floor(q);
    float2 h = H22(id + seed * 13.0);
    // not every cell has one
    if (h.x < 0.45) return 0.0;
    float2 at = 0.25 + 0.5 * H22(id * 1.7 + 3.0 + seed) + 0.12 * float2(sin(t * 0.9 + h.y * TAU), cos(t * 0.7 + h.x * TAU));
    float r = (0.35 + 0.45 * h.y) / cellSize;
    float d = length(frac(q) - at);
    float twinkle = 0.55 + 0.45 * sin(t * (1.5 + 2.0 * h.x) + h.y * TAU);
    return (1.0 - smoothstep(r - AA / cellSize, r + AA / cellSize, d)) * twinkle;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    if (icon.a <= 0.002) return icon;
    float t = Time;
    float ct = frac(t / DAWN_PERIOD) * DAWN_PERIOD;
    // the day: rises over three seconds, holds, fades from six and a half to nine and a half
    float rise = smoothstep(0.0, 3.0, ct);
    float day = rise * (1.0 - smoothstep(6.5, 9.5, ct));
    if (day <= 0.001) return icon;

    // the sun climbs a little as it rises, so the fan swings a few degrees
    float2 sun = float2(-1.3 * HALF, lerp(-0.85, -1.3, rise) * HALF);
    float2 v = p - sun;
    float r = length(v);
    float a = atan2(v.y, v.x);

    // the sweep: the light's front runs out from the corner, a hot thin line leading it
    float reach = lerp(0.6 * HALF, 3.2 * HALF, smoothstep(0.0, 3.2, ct));
    float lit = 1.0 - smoothstep(reach - 1.5, reach + 1.5, r);
    float front = Glow(r - reach, 1.4) * (1.0 - smoothstep(2.6, 3.4, ct));

    // the shafts: the fan cut into cells, one shaft in each, its width, place and strength its own, edges mostly
    // soft with a firmer inner line; clouds drifting past the sun cut them into pieces that slide along
    float u = (a - (FAN_MID - 0.5 * FAN)) / FAN * RAYS;
    float k = floor(u);
    float hk = H11(k * 7.13 + 2.0);
    float bend = 0.2 * (0.13 * sin(r * 0.16 - t * 0.9 + hk * TAU) + 0.06 * sin(r * 0.31 + t * 0.6 + hk * 11.0));
    float centre = 0.5 + 0.24 * (H11(k * 3.31 + 9.0) - 0.5) + 0.08 * sin(t * 0.23 + hk * TAU) + bend;
    float halfW = 0.22 + 0.16 * H11(k * 5.77 + 4.0);
    float off = abs(frac(u) - centre);
    float edge = AA / max(r * FAN / RAYS, 1e-3);
    float fan = step(0.0, u) * step(u, RAYS);
    float sharp = 1.0 - smoothstep(halfW - edge, halfW + edge, off);
    float silk = 1.0 - smoothstep(halfW * 0.25, halfW * 1.35, off);
    float cloud = smoothstep(0.38, 0.62, Fbm(float2(a * 5.0 - t * 0.25, r * 0.035 - t * 0.05)));
    float shaft = lerp(sharp, silk, 0.8) * fan * cloud;
    float core = lerp(1.0 - smoothstep(halfW * 0.3 - edge, halfW * 0.3 + edge, off), 1.0 - smoothstep(0.0, halfW * 0.55, off), 0.8) * cloud;
    float strength = (0.55 + 0.45 * hk) * (1.0 / (1.0 + r * 0.012));

    float3 gold = float3(1.0, 0.68, 0.26);
    float3 white = float3(1.0, 0.95, 0.82);
    float3 shaftLight = lerp(gold * 0.75, lerp(gold, white, 0.55), core) * shaft * strength;

    // the warm wash the low sun lays over everything it reaches, strongest near the corner
    float wash = saturate(1.0 - r / (3.0 * HALF));
    float3 ambient = float3(0.32, 0.2, 0.08) * wash;

    // the rim: a crisp gold line on the edges that face the sun
    float d = Dist(uv);
    float2 n = Grad(uv);
    float facing = saturate(dot(n, -v / max(r, 1e-3)));
    float rimBand = smoothstep(-1.7 - AA, -1.7 + AA, d) * (1.0 - smoothstep(-0.25 - AA, -0.25 + AA, d));
    float3 rim = lerp(gold, white, 0.5) * rimBand * facing * facing * 0.95;

    // dust in the shafts only, two sizes
    float dust = Motes(p, 6.0, t, 0.0) + 0.7 * Motes(p, 4.0, t * 0.8, 1.0);
    float3 motes = white * saturate(dust) * shaft * 0.9;

    float3 l = (shaftLight + ambient + rim + motes) * lit + white * front * 0.7;
    float4 c = icon;
    // the shade between the shafts: a little darker, so the light has edges to stand against
    c.rgb *= 1.0 - 0.12 * (1.0 - shaft) * lit * day * fan;
    c = Light(c, l * day);
    // the warm cast: the sunlit icon a touch golden, the shade between shafts left as it was
    c.rgb = min(c.rgb * lerp(float3(1, 1, 1), float3(1.04, 0.98, 0.88), wash * lit * day), c.a);
    return c;
}
