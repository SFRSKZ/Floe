// F21 layers of light, clicked. One shot of 0.9 s (AGE, driven by the click; u = AGE / 0.9).
// One idea: the bands cut the icon into level slices, slide them apart and bring them home again; light runs along
// each cut, and the slices part into colours only while they move.

// the icon's own cell: the light never goes under the neighbours (they start 35 DIP from this icon's middle)
float Tile(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r; }

static const float3 CutTone[5] = { float3(1.0, 0.24, 0.30), float3(1.0, 0.52, 0.14), float3(0.98, 0.26, 0.62), float3(0.50, 0.30, 1.0), float3(0.16, 0.58, 1.0) };

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float u = AGE / 0.9;
    if (u >= 1.0) return icon;
    float slice = clamp(floor((27.0 - p.y) / 12.2), 0.0, 4.0);
    float dir = fmod(slice, 2.0) < 0.5 ? 1.0 : -1.0;
    // out fast, home with one soft overshoot; the foot moves first
    float s = saturate((u - slice * 0.035) / 0.72);
    float slide = dir * 8.5 * smoothstep(0.0, 0.14, s) * exp(-s * 5.2) * cos(s * 7.5) * 1.5 * (1.0 - smoothstep(0.85, 1.0, s));
    float part = slide * 0.20;
    float4 ir = ICON(ToUv(p - float2(slide + part, 0))), ig = ICON(ToUv(p - float2(slide, 0))), ib = ICON(ToUv(p - float2(slide - part, 0)));
    float4 c = float4(ir.r, ig.g, ib.b, max(ig.a, max(ir.a, ib.a) * 0.9));

    float t = Tile(p, float2(32.0, 30.5), 17.0), cell = Fill(t);
    float3 pane = 0, light = 0;
    [unroll] for (int i = 0; i < 5; i++)
    {
        float k = saturate((u - i * 0.035) / 0.72);
        float power = smoothstep(0.0, 0.05, k) * (1.0 - k) * (1.0 - k);
        float y = 27.0 - i * 12.2 - p.y;
        float reach = (1.0 - pow(1.0 - saturate(k * 2.2), 3.0)) * 36.0;
        float along = 1.0 - smoothstep(reach - 5.0, reach, abs(p.x));
        float tip = Glow(abs(p.x) - reach + 4.0, 5.0) * step(k, 0.5);
        float soft = smoothstep(-AA, AA, y) * exp(-max(y, 0.0) / 6.2);
        pane += CutTone[i] * soft * along * power * 1.5;
        light += (lerp(CutTone[i], 1.0, 0.65) * Glow(y - 0.35, 0.75) * (1.1 + tip) + CutTone[i] * soft * 0.42) * along * power;
    }
    c = Over(c, float4(pane * cell * (1.0 - 0.58 * exp(-max(Dist(uv), 0.0) / 2.2)), cell * 0.86 * saturate(max(pane.r, max(pane.g, pane.b)) * 2.4)));
    light *= cell;
    c = Add(c, light, saturate(max(light.r, max(light.g, light.b)) * 0.8));
    return c * Room(p);
}
