// S12 The Peripheral, Çoklu evren: the active icon exists in several worlds at once. Echoes of the icon, each in its
// own colour (orange, teal, magenta), peel away from it along a slowly turning axis and breathe, the way a long
// exposure holds a moving thing in several places; now and then the worlds slip and the echoes jump apart for a
// moment. Small orange light dots drift up through the picture. When the icon becomes active the echoes start
// stacked on it and part over 0.9 s. Everything stays inside the icon's own silhouette.

static const float3 MvOrange = float3(1.0, 0.46, 0.12);
static const float3 MvTeal = float3(0.12, 0.82, 0.92);
static const float3 MvMagenta = float3(0.92, 0.22, 0.62);

float4 MvLight(float4 c, float3 l)
{
    l = saturate(l);
    return float4(c.rgb + l * (c.a - c.rgb), c.a);
}

float3 MvTint(float i)
{
    float m = fmod(i, 3.0);
    return m < 0.5 ? MvOrange : (m < 1.5 ? MvTeal : MvMagenta);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float solid = smoothstep(0.02, 0.3, icon.a);
    if (solid <= 0.0) return icon;
    float d = DistP(p);
    float mask = (1.0 - smoothstep(-1.3, -0.2, d)) * solid;

    float t = Time;
    float k = HALF / 24.0;

    // the echoes part from the icon
    float x0 = saturate(AGE / 0.9);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);

    // the worlds slip for a moment every 2.8 s
    float sp = frac(t / 2.8);
    float slip = smoothstep(0.0, 0.03, sp) * (1.0 - smoothstep(0.07, 0.16, sp));

    float ang = t * 0.35 + 0.6;
    float2 ax = float2(cos(ang), sin(ang) * 0.7);

    float3 rgb = icon.rgb * 0.82;
    for (int i = 1; i <= 5; i++)
    {
        float fi = (float)i;
        float breathe = 0.65 + 0.35 * sin(t * 0.9 + fi * 1.3);
        float reach = fi * 3.2 * k * breathe * (1.0 + 1.6 * slip) * lk;
        float2 off = ax * reach;
        // the second world drifts across the axis
        off += float2(-ax.y, ax.x) * sin(t * 0.6 + fi) * 0.9 * k * fi * lk;
        float4 s = ICON(ToUv(p - off));
        float sl = dot(s.rgb, float3(0.30, 0.59, 0.11));
        float3 g = lerp(s.rgb, MvTint(fi) * (0.45 + sl * 0.9), 0.75);
        float w = (1.0 - fi / 6.5) * 0.5 * s.a;
        rgb = lerp(rgb, saturate(g), w);
    }
    float4 c = float4(rgb, icon.a);

    // orange dots of light drifting up through the picture
    for (int j = 0; j < 4; j++)
    {
        float fj = (float)j;
        float cyc = frac(t * (0.12 + 0.03 * fj) + fj * 0.27);
        float2 h = H22(float2(fj * 3.1 + 1.0, floor(t * (0.12 + 0.03 * fj) + fj * 0.27) * 1.3));
        float2 dp = float2((h.x - 0.5) * 1.5 * HALF, lerp(HALF * 0.9, -HALF * 0.9, cyc));
        float tw = 0.5 + 0.5 * sin(t * 3.0 + fj * 2.0);
        float dot0 = Glow(length(p - dp), 2.4 * k + 0.9) * tw * smoothstep(0.0, 0.15, cyc) * (1.0 - smoothstep(0.8, 1.0, cyc));
        c = MvLight(c, MvOrange * dot0 * 1.6 * mask * lk);
    }

    // a hairline on the silhouette that changes world with time
    float rim = Band(d + 0.55, 0.30) * solid;
    float3 rc = lerp(MvOrange, MvTeal, 0.5 + 0.5 * sin(t * 0.8));
    c = Add(c, rc * rim * 0.85, rim * 0.6);

    return c;
}
