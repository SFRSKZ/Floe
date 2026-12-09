// F15 Cyberpunk 2077, barcode: the icon read like a tagged crate. Yellow ink bars of two widths slide sideways over
// the icon, a group of them flashes whiter now and then, a row of short digit dashes sits below, and a thin red
// reader line runs up and down across them, lighting the bars it passes. The icon itself steps back to a dim
// under-print and the gaps between the bars go near black, so the code reads on a bright icon as it does on a dark
// one. When the icon becomes active the bars grow out of the middle in 0.8 s. A crisp yellow hairline runs the icon's
// own silhouette, so no light leaves the shape.

static const float3 BcYellow = float3(0.988, 0.933, 0.039);
static const float3 BcRed = float3(1.0, 0.0, 0.235);
static const float3 BcWhite = float3(1.0, 1.0, 0.92);

float Mod(float x, float y) { return x - y * floor(x / y); }
float Under(float x, float edge) { return 1.0 - smoothstep(edge - AA, edge + AA, x); }

// screen blend of light onto a premultiplied pixel: lifts it without clipping, only where there is icon
float4 Light(float4 c, float3 l)
{
    l = saturate(l);
    return float4(c.rgb + l * (c.a - c.rgb), c.a);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    // the icon where it is really opaque and clear of its own halo, so no light ever spills past the shape
    float solid = smoothstep(0.02, 0.3, icon.a);
    if (solid <= 0.0) return icon;
    float d = DistP(p);
    float mask = (1.0 - smoothstep(-1.3, -0.2, d)) * solid;

    float t = Time;
    float k = HALF / 24.0;
    // the lock-in: 0 .. 0.8 s, a surge that settles by 1.4 s
    float x0 = saturate(AGE / 0.8);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);
    float burst = 1.0 - smoothstep(0.5, 1.4, AGE);
    float amp = 1.0 + 0.5 * burst;

    // fine and thick bars on a slow leftward slide, each cell on or off by its own hash; the gaps between them are
    // as wide as the bars, so the code reads as a code and not as a wash
    float xs = p.x + t * 4.6;
    float cf = floor(xs / 4.8);
    float b1 = step(0.52, H11(floor(xs / 1.6) * 3.7 + 1.0)) * Band(Mod(xs, 1.6) - 0.8, 0.31);
    float b2 = step(0.82, H11(cf * 5.1 + 2.0)) * Band(Mod(xs, 4.8) - 2.4, 1.55);
    float b = max(b1, b2);
    // a group of bars flashes whiter, twice a second
    float blink = step(0.87, H21(float2(cf, floor(t * 2.0))));
    // they grow out of the middle as the icon locks
    float grow = Under(abs(p.y + 1.5 * k), 15.0 * k * lk);

    // the reader: one pass up and down per loop, lighting the bars it crosses
    float yl = 12.0 * k * sin(t * TAU / 6.0);
    float scan = Glow(p.y - yl, 2.6);

    // the ink: yellow, whiter where a group flashes; the digits below are printed fainter
    float3 ink = lerp(BcYellow, BcWhite, blink * 0.7) * (0.85 + 0.45 * blink);
    float digits = Band(p.y - 16.5 * k, 0.7) * Band(Mod(xs, 2.6) - 1.3, 0.5) * step(0.45, H11(floor(xs / 2.6) * 1.9)) * lk;
    float bar = saturate(b * grow * mask * amp);

    // the gaps: the icon steps back to a dim under-print, the bars keep a little of its light
    float4 c = float4(icon.rgb * lerp(0.2, 0.6, bar), icon.a);
    float3 l = ink * bar + BcWhite * bar * scan * 0.55
             + BcYellow * digits * 0.7 * mask
             + BcRed * Band(p.y - yl, 0.3) * solid
             + BcRed * Glow(p.y - yl, 1.8) * 0.3 * solid;
    c = Light(c, l);

    // a crisp yellow hairline on the icon's own silhouette
    float rim = Band(d + 0.55, 0.32) * solid;
    c = Add(c, BcYellow * rim * 1.05, rim * 0.75);

    return c;
}
