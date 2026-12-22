// S14 Layers of light, from the dock's own light: level bands of light stand behind the icon and fall across it.
// One idea: every band is sharp below and soft above. They brighten one after the other from the foot up, and the icon
// takes them faintly on its face, so it stands in the light instead of in front of a picture of it.

// the icon's own cell: the light never goes under the neighbours (they start 35 DIP from this icon's middle)
float Tile(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r; }

static const float3 LayTone[5] = { float3(1.0, 0.24, 0.30), float3(1.0, 0.52, 0.14), float3(0.98, 0.26, 0.62), float3(0.50, 0.30, 1.0), float3(0.16, 0.58, 1.0) };

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float2 h = float2(32.0, 30.5);
    float d = Dist(uv), t = Tile(p, h, 17.0);
    float cell = Fill(t);
    float3 back = float3(0.045, 0.035, 0.085), face = 0;
    [unroll] for (int i = 4; i >= 0; i--)
    {
        // the bands come in from the foot up, each sliding out of the middle
        float on = saturate((AGE - i * 0.055) / 0.34);
        on = 1.0 - (1.0 - on) * (1.0 - on) * (1.0 - on);
        float y = 27.0 - i * 12.2 - p.y;           // height above the band's lower edge
        float glow = 0.62 + 0.38 * sin(Time * 1.1 - i * 0.95 + p.x * 0.018);
        float up = smoothstep(-AA, AA, y);
        float soft = up * exp(-max(y, 0.0) / 6.2);
        float hair = Glow(y - 0.35, 0.62);
        float reach = 1.0 - smoothstep(34.0 * on - 3.0, 34.0 * on, abs(p.x));
        back *= 1.0 - 0.55 * up * exp(-max(y, 0.0) / 9.0) * reach;
        back += (LayTone[i] * soft * (0.55 + 0.75 * glow) + lerp(LayTone[i], 1.0, 0.58) * hair * (0.45 + 0.55 * glow)) * reach;
        face += (LayTone[i] * soft * 0.24 + lerp(LayTone[i], 1.0, 0.5) * hair * 0.22) * glow * reach;
    }
    float side = saturate(abs(p.x) / 32.0);
    float shadow = 1.0 - 0.58 * exp(-max(d, 0.0) / 2.2);
    float3 pane = back * cell * shadow + float3(1.0, 0.90, 0.95) * Band(t + 0.6, 0.3) * 0.26 * (0.4 + 0.6 * side);
    float a = saturate(max(cell * 0.86, max(pane.r, max(pane.g, pane.b))));
    float4 c = Over(icon, float4(pane, a));
    // on the face the bands are strongest at the flanks and leave the middle of the icon readable
    float where = Fill(d) * icon.a * (0.30 + 0.70 * smoothstep(8.0, 26.0, length(p)));
    c.rgb += face * where;
    return c * Room(p);
}
