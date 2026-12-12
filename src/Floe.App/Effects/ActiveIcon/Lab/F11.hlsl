// F11 The Lord of the Rings — Fluid Outward-Flowing Feathery Edge Wisps (Foreground):
// The inner icon (d < -4.2) stays 100% razor sharp, while thicker, soft-blurred, outward-flowing
// feathery wisps drape directly over the icon's outer edges and fade gently toward their tips.

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float d = Dist(uv);
    float2 g = Grad(uv);
    float room = Room(p);

    float dExt = d > 13.0 ? max(d, length(max(abs(p) - HALF, 0.0))) : d;
    float r = max(0.0, dExt + 4.0);
    float rn = saturate(r / 25.5);
    float2 dir = p / max(length(p), 1e-3);

    // Living swirling wind fields (seamless 360-degree polar directions)
    float swirl1 = (VNoise(dir * 3.0 + float2(Time * 0.35, -Time * 0.28)) - 0.5) * 1.25;
    float swirl2 = (VNoise(dir * 5.2 - float2(Time * 0.42, Time * 0.32)) - 0.5) * 0.95;

    // Layer 1: 2x thicker dark charcoal/grey base tendrils flowing outward over icon edges
    float2 c1 = Rot(dir, swirl1 * rn * rn * 1.45);
    float n1 = VNoise(c1 * 6.0 + float2(1.7, rn * 1.35 - Time * 0.85)) * 0.65
             + VNoise(c1 * 11.5 + float2(4.1, rn * 1.90 - Time * 1.15)) * 0.35;
    float thresh1 = 0.16 + pow(rn, 0.85) * 0.84;
    float tuftDark = smoothstep(thresh1 - 0.22, thresh1 + 0.14, n1) * smoothstep(-4.2, -0.8, d);
    float blurHalo = smoothstep(thresh1 - 0.34, thresh1 + 0.06, n1) * smoothstep(-4.2, -0.6, d) * 0.48;

    // Layer 2: 2x thicker bright silver-white / icon-tinted main tendrils counter-swirling outward
    float2 c2 = Rot(dir, (swirl1 * 0.75 + swirl2 * 0.65) * rn * rn * 1.55);
    float n2 = VNoise(c2 * 7.5 + float2(8.3, rn * 1.45 - Time * 1.05)) * 0.60
             + VNoise(c2 * 14.0 + float2(2.9, rn * 2.10 - Time * 1.35)) * 0.40;
    float thresh2 = 0.22 + pow(rn, 0.82) * 0.82;
    float tuftBright = smoothstep(thresh2 - 0.20, thresh2 + 0.12, n2) * smoothstep(-3.8, -0.4, d);

    // Layer 3: Fine luminous wisps streaming outward
    float2 c3 = Rot(dir, -swirl2 * rn * rn * 1.35);
    float n3 = VNoise(c3 * 11.0 + float2(13.1, rn * 1.65 - Time * 1.45));
    float thresh3 = 0.30 + pow(rn, 0.78) * 0.76;
    float tuftFine = smoothstep(thresh3 - 0.18, thresh3 + 0.12, n3) * smoothstep(-3.2, 0.0, d);

    float tipFade = pow(saturate(1.0 - rn), 0.90) * smoothstep(1.0, 0.12, rn);
    float brightMask = saturate(max(tuftBright, tuftFine * 0.90)) * tipFade;
    float darkMask = saturate(max(tuftDark, blurHalo)) * tipFade;

    // The wisps wear the icon's own outer colour: two samples just inside the nearest edge, weighted by
    // coverage so a soft anti-aliased rim does not turn them black, then pushed a little more vivid.
    float2 inward = g / TOTAL;
    float4 s1 = ICON(saturate(uv - inward * (max(0.0, d) + 2.5)));
    float4 s2 = ICON(saturate(uv - inward * (max(0.0, d) + 5.0)));
    float3 iconCol = (s1.rgb + s2.rgb) / max(s1.a + s2.a, 1e-3);
    float luma = dot(iconCol, float3(0.299, 0.587, 0.114));
    iconCol = saturate(lerp(luma.xxx, iconCol, 1.35));

    float3 darkCharcoal = iconCol * 0.22 + 0.03;                    // the icon's colour in deep shadow
    float3 brightCore = saturate(iconCol * 1.20 + 0.08);            // the icon's colour, lit
    float3 coolTip = iconCol * 0.80;                                // dimming toward the tips
    float3 filamentCol = lerp(brightCore, coolTip, saturate(rn * 1.15));

    // Luminous root bloom right along the outer rim
    float rootGlow = exp(-pow(max(0.0, d + 1.4) / 2.4, 2.0)) * smoothstep(-4.0, -0.6, d) * 0.65;
    float3 wispCol = lerp(darkCharcoal, filamentCol, saturate(brightMask + rootGlow * 0.85));
    float wispAlpha = saturate(max(max(darkMask * 0.92, brightMask), rootGlow * tipFade)) * room;
    float4 wispLayer = Lit(wispCol, wispAlpha);

    // Composite wisps OVER the icon so the effect sits in front of the icon edges while center stays sharp
    float4 result = Over(wispLayer, icon);
    float edgeHighlight = saturate(brightMask + rootGlow) * smoothstep(-3.8, -0.8, d) * (1.0 - smoothstep(0.0, 2.4, d)) * room * 0.40;
    return Add(result, filamentCol * edgeHighlight, edgeHighlight * 0.45);
}
