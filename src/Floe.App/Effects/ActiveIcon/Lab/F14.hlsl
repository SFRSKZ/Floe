// F14 Cyberpunk 2077, Blackwall: something alive behind a lattice, inside the icon. A hard vertical lattice of red
// bars stands over the icon; a red flow rising from the bottom never shows itself, it only sets how wide each bar
// stands, so a faint level is a hairline, a stronger one a spindle and the hottest spots a solid bar with a lighter
// red core. When the icon becomes active the lattice floods up from the bottom in 0.8 s and calms down. No rim or
// frame: all of the light stays inside the icon's own shape.

static const float3 BwRed = float3(1.0, 0.0, 0.235);
static const float3 BwHot = float3(1.0, 0.36, 0.34);

float Mod(float x, float y) { return x - y * floor(x / y); }
float Under(float x, float edge) { return 1.0 - smoothstep(edge - AA, edge + AA, x); }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    if (icon.a <= 0.002) return icon;
    float t = Time;
    // the lock-in: 0 .. 0.8 s, a surge that settles by 1.4 s
    float x0 = saturate(AGE / 0.8);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);
    float burst = 1.0 - smoothstep(0.5, 1.4, AGE);
    float amp = 1.0 + 0.5 * burst;
    float k = HALF / 24.0;

    // the lattice: a bar every 3 DIP, its half-width set by the flow at its column and height
    float sp = 3.0;
    float lx = Mod(p.x + 60.0, sp) - 0.5 * sp;
    float ci = floor((p.x + 60.0) / sp);
    float f = Fbm(float2(ci * 0.35, p.y / k * 0.07 + t * 0.35)) + 0.12 * (p.y / HALF) + 0.18 * burst;
    float hw = lerp(0.12, 1.35, smoothstep(0.4, 0.9, f));
    float hot = smoothstep(0.75, 1.05, f);
    // it floods up from the bottom as the icon locks
    float reveal = 1.0 - Under(p.y, HALF - lk * 2.1 * HALF);
    float bar = Band(lx, hw) * (0.55 + 0.45 * smoothstep(0.35, 0.8, f)) * reveal;
    float3 color = lerp(BwRed, BwHot, hot * 0.6);

    // the bars paint the icon red outright: light screened over an orange or white icon turned salmon pink
    float4 c = float4(icon.rgb * 0.72, icon.a);
    c.rgb = lerp(c.rgb, color * c.a, saturate(bar * amp));

    return c;
}
