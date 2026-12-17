// The dock plate of the Hi-Fi and Foil surfaces: one lit material under the icons, drawn per pixel from a light that
// follows the cursor. Hi-Fi is brushed aluminium (an anisotropic highlight that sweeps along the brushing, knurled end
// caps, steel bezels round every icon with an amber LED on the active one that spills light on the metal). Foil is a thin
// film (the colour moves with the light and the film's thickness), with pearl bezels and a raised, shadow-casting active icon.
// The icons themselves are drawn over it by WPF; every icon is a rounded box here, placed by the dock each frame.

sampler2D Input : register(s0);
sampler2D Grain : register(s1);          // a scanned scratched surface with the streaks along x: Hi-Fi's wear
sampler2D Flow : register(s2);           // the same scan with the streaks along y: the film's thickness in Foil
// both are tiled 1:1 over the layer by the brush, so they are read at the pixel's own uv
float4 Rect : register(c0);              // plate left, right, rest top, bottom (px)
float4 Dim : register(c1);               // layer width, height, icon bottom, icon box
float4 Light : register(c2);             // light x, y, height above the plate
float4 Misc : register(c3);              // mode (0 Hi-Fi, 1 Foil), x, active slot (-1 none), x
float4 Slots[16] : register(c4);         // two icons each: centre x, scale
float4 Dial : register(c20);             // Hi-Fi's amber clock window: left, top, right, bottom (right <= left: none)

float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

float VN(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + float2(1, 1)), f.x), f.y);
}

float Box(float2 p, float half, float r)
{
    float2 q = abs(p) - half + r;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

// highlights roll off instead of clipping to flat white
float3 Soft(float3 c)
{
    float3 hi = max(c, 0.78);
    return min(c, 0.78) + 0.22 * ((exp(2.0 * (hi - 0.78) / 0.22) - 1.0) / (exp(2.0 * (hi - 0.78) / 0.22) + 1.0));
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Dim.xy + float2(Misc.w, 0.0);   // Misc.w: where the surface's left edge is in layer coordinates
    float boxHalf = Dim.w * 0.5;

    // the nearest icon's bezel, and the active one's
    float d = 1e4, dAct = 1e4;
    float2 c = float2(0, 0), cAct = float2(0, 0);
    float s = 1.0, sAct = 1.0;
    [loop] for (int i = 0; i < 16; i++)
    {
        float4 sl = Slots[i];
        [unroll] for (int k = 0; k < 2; k++)
        {
            float cx = k == 0 ? sl.x : sl.z;
            float sc = k == 0 ? sl.y : sl.w;
            if (sc > 0.0)
            {
                float2 cc = float2(cx, Dim.z - boxHalf * sc);
                float dd = Box(p - cc, (boxHalf + 1.5) * sc, 15.0 * sc);
                if (dd < d) { d = dd; c = cc; s = sc; }
                if (Misc.z >= 0.0 && i * 2 + k == (int)(Misc.z + 0.5)) { dAct = dd; cAct = cc; sAct = sc; }
            }
        }
    }

    float2 toLight = Light.xy - p;
    float2 L2 = normalize(toLight + float2(0.001, 0.001));
    float3 Lv = normalize(float3(toLight, Light.z));
    float t = saturate((p.y - Rect.z) / max(1.0, Rect.w - Rect.z));
    float2 g = float2(ddx(d), ddy(d));
    float2 n2 = g / max(length(g), 1e-4);                     // points away from the icon
    bool foil = Misc.x > 0.5;
    float3 col;

    // contact shadow of every icon, cast away from the light: the icons stand on the plate
    float dShadow = Box(p - c + L2 * -5.0 * s * -1.0, (boxHalf + 1.5) * s, 15.0 * s);
    float cast = saturate(1.0 - saturate(dShadow / (9.0 * s))) * saturate(d / 3.0 + 0.2);
    float ao = exp(-max(d, 0.0) / (5.0 * s)) * 0.20;

    if (!foil)
    {
        // brushed aluminium: fine lines along x, a highlight that is long across the brushing and narrow along it
        float brush = VN(float2(p.x * 0.045, p.y * 2.1)) * 0.6 + VN(float2(p.x * 0.21, p.y * 5.7)) * 0.4;
        float wear = tex2D(Grain, uv).r;
        float3 alb = lerp(float3(0.90, 0.91, 0.94), float3(0.66, 0.68, 0.73), t * 0.85) * (0.84 + 0.32 * brush);
        float3 N = normalize(float3(0.0, (brush - 0.5) * 0.35, 1.0));
        float diff = saturate(dot(N, Lv)) * 0.42 + 0.62;
        float dx = (p.x - Light.x) / (120.0 + Light.z * 0.6);
        float aniso = exp(-dx * dx) * (0.30 + 1.30 * pow(brush, 1.4)) * (1.0 - 0.45 * t);
        float sx = (p.x - Light.x) / 380.0;
        float sheet = exp(-sx * sx) * 0.16;
        col = alb * diff + aniso * 0.46 * float3(1.0, 0.98, 0.95) + sheet * 0.7;
        col += (wear - 0.45) * 0.30 * (0.35 + aniso);

        // knurled end caps with a groove where they meet the body
        float dxe = min(p.x - Rect.x, Rect.y - p.x);
        float capMask = saturate(16.0 - dxe + 0.5);
        float ridge = 0.5 + 0.5 * sin(p.y * 2.0944);
        float lit = 0.5 + 0.5 * dot(float2(0.0, 1.0), L2) * 0.0 + 0.25 * (1.0 - t);
        float3 steel = lerp(float3(0.22, 0.23, 0.26), float3(0.86, 0.87, 0.90), ridge) * (0.62 + 0.45 * lit);
        col = lerp(col, steel, capMask);
        float groove = saturate(1.0 - abs(dxe - 16.5) / 1.1);
        col *= 1.0 - 0.55 * groove;
        col += 0.30 * saturate(1.0 - abs(dxe - 17.9) / 1.0);

        // bezel: a chamfered steel ring round the icon, lit from the side the light is on
        float3 Nc = normalize(float3(n2 * 1.15, 0.65));
        float ch = saturate(dot(Nc, Lv));
        float3 steelRing = lerp(float3(0.30, 0.31, 0.34), float3(1.0, 1.0, 1.02), pow(ch, 1.2));
        float ring = saturate(1.0 - saturate((d - 3.2) * 2.0)) * saturate(d + 0.5);
        col = lerp(col, steelRing, ring);
        col *= 1.0 - ao - cast * 0.30;
        col *= 1.0 - 0.45 * saturate(1.0 - abs(d - 4.6) / 1.2);
        // an amber LED lit in the active icon's ring, its light spilling over the metal
        float act = Misc.z >= 0.0 ? 1.0 : 0.0;
        float ledBand = saturate(1.0 - abs(dAct - 1.2) / 1.7) * act;
        float spill = exp(-max(dAct, 0.0) / (17.0 * sAct)) * act;
        float3 amber = float3(1.0, 0.58, 0.04);
        col += amber * spill * 0.75 * (1.0 - ring * 0.4);
        col = lerp(col, amber * 1.05, ledBand);
        col += amber * ledBand * 0.22;
    }
    else
    {
        // thin film: the colour follows the film's thickness, which drifts with the grain, the place on the plate and the light
        float flow = (tex2D(Flow, uv).r + tex2D(Flow, uv + float2(7.0 / Dim.x, 0)).r + tex2D(Flow, uv - float2(7.0 / Dim.x, 0)).r + tex2D(Flow, uv + float2(15.0 / Dim.x, 0)).r + tex2D(Flow, uv - float2(15.0 / Dim.x, 0)).r) * 0.2;
        float th = 0.30 + 0.0 * flow + 0.24 * VN(p * float2(0.004, 0.02)) + clamp((p.x - Light.x) * 0.0011, -0.3, 0.3) + clamp((p.y - Light.y) * 0.0021, -0.1, 0.2);
        float3 film = 0.5 + 0.5 * cos(6.2831853 * (th * float3(1.00, 1.17, 1.38) + float3(0.00, 0.33, 0.67)));
        float3 pearl = lerp(float3(1.0, 1.0, 1.0), film, 0.34);
        // a pearly body: soft, lit from above, with a sheet of light and a bright core where the light is
        float3 N = normalize(float3(-(p.x - Light.x) * 0.0006, (0.5 - t) * 0.5, 1.0));
        float diff = saturate(dot(N, Lv)) * 0.35 + 0.72;
        float dxl = p.x - Light.x, dyl = (p.y - Light.y) * 0.5;
        float core = exp(-(dxl * dxl + dyl * dyl) / (2.0 * 150.0 * 150.0));
        float sheen = pow(saturate(1.0 - t * 1.25), 2.0) * 0.40;
        col = pearl * diff + core * 0.20 + sheen * 0.8;
        float flake = step(0.9965, H21(floor(p * 0.75)));
        col += flake * core * 0.9;
        float edge = saturate(1.0 - min(p.x - Rect.x, Rect.y - p.x) / 38.0);
        col = lerp(col, float3(1.0, 0.99, 1.0), edge * 0.45);

        // pearl bezels, and a violet shadow of each icon thrown away from the light
        float3 Nc = normalize(float3(n2 * 1.0, 0.8));
        float ch = saturate(dot(Nc, Lv));
        float3 pearlRing = lerp(float3(0.74, 0.70, 0.88), float3(1.0, 1.0, 1.0), pow(ch, 1.2));
        float ring = saturate(1.0 - saturate((d - 3.2) * 2.0)) * saturate(d + 0.5);
        col = lerp(col, pearlRing, ring * 0.92);
        col *= lerp(float3(1, 1, 1), float3(0.62, 0.52, 0.84), saturate(cast * 1.0 + ao * 1.6));
        // a dark violet hairline round every bezel so the icon reads against the pearl
        float hair = saturate(1.0 - abs(d - 4.6) / 1.2);
        col *= 1.0 - 0.42 * hair;
        // the active icon stands proud: a wider, softer shadow and a white halo of light round it
        float act = Misc.z >= 0.0 ? 1.0 : 0.0;
        float dLift = Box(p - cAct + L2 * 12.0 * sAct, (boxHalf + 1.5) * sAct, 15.0 * sAct);
        float lift = saturate(1.0 - saturate(dLift / (22.0 * sAct))) * act * saturate(dAct / 2.0 + 0.3);
        col *= lerp(float3(1, 1, 1), float3(0.52, 0.40, 0.78), lift * 0.95);
        float halo = exp(-max(dAct - 1.0, 0.0) / (5.0 * sAct)) * act * 0.85;
        col = lerp(col, float3(1.0, 1.0, 1.0), halo * saturate(dAct / 2.0 + 0.1));
        // and its own bezel is white-hot where the others stay pearl
        float actRing = saturate(1.0 - saturate((dAct - 3.2) * 2.0)) * saturate(dAct + 0.5) * act;
        col = lerp(col, float3(1.0, 1.0, 1.0), actRing * (0.55 + 0.4 * saturate(dot(Nc, Lv))));
    }

    // Hi-Fi's clock: a dark glass window set in the metal with an amber backlight behind the digits
    if (!foil && Dial.z > Dial.x)
    {
        float2 dc = float2((Dial.x + Dial.z) * 0.5, (Dial.y + Dial.w) * 0.5);
        float2 dh = float2(Dial.z - Dial.x, Dial.w - Dial.y) * 0.5;
        float dd = Box(p - dc, dh.x, 8.0);
        // Box takes a square half; use the rectangle properly
        float2 q = abs(p - dc) - dh + 8.0;
        dd = min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - 8.0;
        float inside = saturate(0.5 - dd);
        float rimW = saturate(1.0 - abs(dd + 1.5) / 1.6);
        float v = saturate((p.y - Dial.y) / max(1.0, Dial.w - Dial.y));
        float3 glass = lerp(float3(0.30, 0.15, 0.03), float3(0.12, 0.06, 0.01), v);
        float glow = exp(-pow((p.x - dc.x) / (dh.x * 0.95), 2.0)) * exp(-pow((p.y - dc.y) / (dh.y * 1.1), 2.0));
        glass += float3(0.95, 0.46, 0.04) * glow * 0.42;
        glass *= 0.8 + 0.2 * saturate(1.0 - saturate(-dd / 5.0));
        col = lerp(col, glass, inside);
        float3 bezelD = lerp(float3(0.28, 0.29, 0.32), float3(1.0, 1.0, 1.02), saturate(1.0 - v * 1.6));
        col = lerp(col, bezelD, saturate(1.0 - abs(dd - 1.0) / 1.4) * (1.0 - inside) * 0.95);
        col *= 1.0 - 0.35 * saturate(1.0 - saturate(dd / 6.0)) * (1.0 - inside) * saturate(dd + 1.0);
        col = lerp(col, col * 0.55 + float3(0.3, 0.14, 0.02), rimW * inside * 0.25);
    }

    return float4(saturate(Soft(max(col, 0.0))), 1.0);
}
