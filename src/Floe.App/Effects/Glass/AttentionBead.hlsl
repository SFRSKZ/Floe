// The notification bead: a small clear drop of glass over the icon's corner, and a soft green light that drifts
// round on top of it like a shadow. The drop really bends what is under it (the input is the icon as it lies beneath the bead) and has
// no drawn frame: its edge is only what refraction and one small glint make of it.

sampler2D Input : register(s0);
float Turn : register(c0);       // where the light is, in turns (0 .. 1), clockwise
float Radius : register(c1);     // the bead's radius as a share of the element

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = (uv - 0.5) / Radius;                // the rim is at length 1
    float r2 = dot(p, p);
    float r = sqrt(r2);

    // a strong lens: much magnified in the middle, the picture swept in and squeezed hard toward the rim, red and
    // blue parting there
    float bend = 0.32 + 1.45 * r2 * r2;
    float2 q = p * Radius;
    float4 under = tex2D(Input, 0.5 + q * bend);
    under.r = tex2D(Input, 0.5 + q * (bend + 0.22 * r2)).r;
    under.b = tex2D(Input, 0.5 + q * (bend - 0.22 * r2)).b;
    float3 col = under.rgb + (1.0 - under.a) * float3(0.09, 0.12, 0.15);
    col *= 1.0 - 0.30 * r2 * r2 * saturate(0.6 - p.y);
    col += r2 * r2 * r2 * 0.16 + saturate(p.y) * r2 * r2 * 0.30;   // soft fresnel, light gathered along the floor
    float2 h = (p - float2(-0.34, -0.48)) * float2(3.0, 4.6);
    float glint = saturate(1.0 - dot(h, h));
    col += glint * glint * 0.9;

    // the light: a soft green shade sliding round over the glass, no head, no tail, no edge of its own
    float2 head;
    sincos(Turn * 6.2831853, head.y, head.x);
    float2 d = p - head * 0.55;
    float far = dot(d, d);
    float light = exp(-far * 1.7) * 0.82;
    float3 green = float3(0.16, 0.95, 0.46) + exp(-far * 6.0) * float3(0.40, 0.05, 0.28);

    float inside = saturate((1.0 - r) * 9.0);
    float a = max(under.a, 0.60);
    col = lerp(saturate(col), saturate(green), light);
    float4 body = float4(col, 1.0) * max(a, light) * inside;

    // outside: the same shade spilling past the rim, and a soft shadow that lifts the drop off the icon
    float away = saturate(1.0 - (r - 1.0) * 1.35);
    float spill = away * away * light * 0.55;
    float4 around = float4(float3(0.20, 1.0, 0.50) * spill, saturate(spill + away * away * away * 0.25));
    return body + around * (1.0 - inside);
}
