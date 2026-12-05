// F15 Cyberpunk 2077, barcode: the icon read like a tagged crate. Yellow bars of two widths slide sideways over the
// icon like a barcode, a group of them flashes now and then, a row of short digit dashes sits below and a thin red
// reader line runs up and down across them. When the icon becomes active the bars grow out of the middle in 0.8 s.
// No rim or frame: all of the light stays inside the icon's own shape.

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
    if (icon.a <= 0.002) return icon;
    float t = Time;
    // the lock-in: 0 .. 0.8 s, a surge that settles by 1.4 s
    float x0 = saturate(AGE / 0.8);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);
    float burst = 1.0 - smoothstep(0.5, 1.4, AGE);
    float amp = 1.0 + 0.8 * burst;
    float k = HALF / 24.0;

    // fine and thick bars, each cell on or off by its own hash, sliding left
    float xs = p.x + t * 5.0;
    float b1 = step(0.5, H11(floor(xs / 1.3) * 3.7 + 1.0)) * Band(Mod(xs, 1.3) - 0.65, 0.5);
    float b2 = step(0.78, H11(floor(xs / 3.9) * 5.1 + 2.0)) * Band(Mod(xs, 3.9) - 1.95, 1.6);
    float b = max(b1, b2);
    // they grow out of the middle as the icon locks
    float vmask = Under(abs(p.y + 2.0 * k), 15.0 * k * lk);
    float blink = step(0.85, H21(float2(floor(xs / 3.9), floor(t * 2.5))));
    float digits = Band(p.y - 17.0 * k, 0.8) * Band(Mod(xs, 2.6) - 1.3, 0.6) * step(0.4, H11(floor(xs / 2.6))) * lk;
    float yl = (-2.0 + 13.0 * sin(t * 1.7)) * k;
    float3 l = BcYellow * b * vmask * (0.5 + 0.5 * blink) + BcWhite * b * vmask * blink * 0.4
             + BcYellow * digits * 0.35 + BcRed * Band(p.y - yl, 0.35) * vmask;

    // the icon steps back a little so the bars read on a bright one
    float4 c = float4(icon.rgb * 0.72, icon.a);
    c = Light(c, l * amp);

    return c;
}
