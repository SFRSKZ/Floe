// The dock's smoke sleep: every piece of the dock lets go at its own moment and is carried off by the wind.
// There is no state: each pixel follows the wind back and gathers what was let go on the way, so the same field runs
// backwards to put the dock together. SMOKE_STYLE is defined by whoever compiles it (SmokeEffect, compile-shaders.py):
// 1 a wind from left to right, 2 the whole dock at once, upwards, 3 out from an eye of fire in its middle.
sampler2D Input : register(s0);
sampler2D Dock : register(s1);   // the dock's picture, over the capsule
sampler2D Soft : register(s2);   // what of it turns to smoke, PAD around it
sampler2D Haze : register(s3);   // the same, blurred wide: old smoke has spread
sampler2D Noise : register(s4);  // SmokeNoise: rg a divergence-free wind, b a cloud
float Time : register(c0);
float2 Region : register(c1);    // this layer's size, in dock units
float4 Capsule : register(c2);   // the dock in it: left, top, width, height

#define PAD 12.0
#define LIFE 1.35
#define STEPS 60

float3 Grade(float l, float3 a, float3 b, float3 c, float3 d, float3 e)
{
    float3 r = lerp(a, b, saturate(l / 0.2));
    r = lerp(r, c, saturate((l - 0.2) / 0.2));
    r = lerp(r, d, saturate((l - 0.4) / 0.25));
    return lerp(r, e, saturate((l - 0.65) / 0.35));
}
// the two palettes measured off the film: the unseen world's teal and the Eye's fire
float3 Teal(float l) { return Grade(saturate(l), float3(0.004, 0.03, 0.03), float3(0.05, 0.243, 0.231), float3(0.196, 0.38, 0.369), float3(0.40, 0.62, 0.59), float3(0.85, 0.95, 0.91)); }
float3 Fire(float l) { return Grade(saturate(l), float3(0.03, 0.027, 0.02), float3(0.486, 0.227, 0.059), float3(0.70, 0.41, 0.11), float3(0.86, 0.65, 0.14), float3(1.0, 0.93, 0.65)); }
float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }
// a straight colour drained to teal by k; what is warm keeps its own colour, as the lit door does in the film
float3 Cool(float3 c, float k)
{
    float warm = saturate((c.r - c.b * 1.5) * 2.0) * step(0.35, c.r);
    return lerp(c, lerp(Teal(Luma(c) * 1.05), c, warm * 0.7), k);
}
// the smoke's two colours: strands of white and strands of the icon's own colour at its brightest (a grey or black one has
// none, so it smokes white)
float3 Pair(float3 c, float n)
{
    float hi = max(c.r, max(c.g, c.b)), lo = min(c.r, min(c.g, c.b));
    float3 own = saturate(c / max(hi, 0.02));
    own = saturate(lerp(Luma(own), own, 1.2));
    own = lerp(1.0, own, smoothstep(0.12, 0.38, (hi - lo) / max(hi, 0.02)) * smoothstep(0.10, 0.28, hi));
    return lerp(own, float3(0.94, 0.97, 1.0), smoothstep(0.50, 0.63, n));
}

float3 NZ(float2 q) { return tex2Dlod(Noise, float4((frac(q / 256.0) * 256.0 + 1.0) / 258.0, 0, 0)).rgb; }

float4 Lay(float2 p)
{
    float2 u = (p - Capsule.xy) / Capsule.zw;
    float inside = step(0.0, u.x) * step(u.x, 1.0) * step(0.0, u.y) * step(u.y, 1.0);
    return tex2Dlod(Dock, float4(u, 0, 0)) * inside;
}

// when the piece at p lets go
float Tau(float2 p)
{
    float2 q = p - Capsule.xy;
    float n = NZ(q * 0.9).b * 0.65 + NZ(q * 3.1 + 71.0).b * 0.35;
#if SMOKE_STYLE == 1
    return 0.4 + 1.2 * q.x / Capsule.z + (n - 0.5) * 0.75;
#elif SMOKE_STYLE == 2
    return 0.55 + (n - 0.2) * 1.35 + q.y / Capsule.w * 0.22;
#else
    return 0.6 + 1.1 * abs(q.x / Capsule.z - 0.5) * 2.0 + (n - 0.5) * 0.6;
#endif
}

float2 Vel(float2 p, float t)
{
    float2 q = p - Capsule.xy;
    float2 c = (NZ(q * 0.55 + float2(-t * 22.0, t * 30.0)).xy - 0.5) * 2.0 + (NZ(q * 1.5 + float2(t * 40.0, t * 25.0)).xy - 0.5) * 0.9;
#if SMOKE_STYLE == 1
    return float2(165.0, -62.0) + c * 190.0;
#elif SMOKE_STYLE == 2
    return float2(14.0, -88.0) + c * 170.0;
#else
    return float2((q.x / Capsule.z - 0.5) * 240.0, -82.0) + c * 180.0;
#endif
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Region;
    float drain = smoothstep(0.0, 0.45, Time);

    // what still stands: drained, and trembling just before it goes
    float t0 = Tau(p);
    float near = smoothstep(0.45, 0.0, t0 - Time) * drain;
    float4 whole = Lay(p);
    float4 body = Lay(p - (NZ(p * 2.0 + Time * 90.0).xy - 0.5) * 16.0 * near);
    body.rgb = Cool(body.rgb / max(body.a, 0.003), drain * 0.45) * body.a;
    body *= 1.0 - smoothstep(-0.05, 0.06, Time - t0);

    // the smoke: back along the wind, gathering what let go on the way
    float4 s = 0;
    float h = LIFE / STEPS;
    float age = 0.4 * h * frac(52.98 * frac(dot(p * 1.5, float2(0.0671, 0.00584))));
    float2 x = p - Vel(p, Time) * age;
    float2 span = Capsule.zw + 2.0 * PAD;
    [loop]
    for (int i = 0; i < STEPS; i++)
    {
        float at = Time - age;
        float2 u = (x - Capsule.xy + PAD) / span;
        if (at > 0.0 && u.x > 0.0 && u.x < 1.0 && u.y > 0.0 && u.y < 1.0)
        {
            float4 d = lerp(tex2Dlod(Soft, float4(u, 0, 0)), tex2Dlod(Haze, float4(u, 0, 0)), smoothstep(0.05, 0.8, age));
            float r = (at - Tau(x)) / 0.075;
            float w = exp(-r * r) * h / 0.133 * pow(max(1.0 - age / LIFE, 0.0), 1.4);
            float3 c = d.rgb / max(d.a, 0.003);
            float l = Luma(c);
            c = lerp(c, Pair(c, NZ((x - Capsule.xy) * 1.1 + 40.0).b), smoothstep(0.0, 0.35, age));
#if SMOKE_STYLE == 3
            c = lerp(Fire(l * 0.55 + 0.5), c, smoothstep(0.12, 0.85, age));
#endif
            float a = d.a * w * (0.6 + 0.75 * l);
            s += float4(c * a, a);
        }
        x -= Vel(x, at) * h;
        age += h;
    }
    s /= max(1.0, s.a);
    float4 q = s + body * (1.0 - s.a);

    // a thin light where it is letting go now
    float cut = (Time - t0) / 0.055;
    float e = exp(-cut * cut) * whole.a * drain;
#if SMOKE_STYLE == 3
    q = float4(q.rgb + float3(1.0, 0.55, 0.12) * e * 0.9, saturate(q.a + e * 0.54));

    // the eye: a slit in a burning iris over the dock's middle, gone before the fire reaches the ends
    float open = smoothstep(0.12, 0.5, Time) * (1.0 - smoothstep(1.0, 1.5, Time));
    float2 v = p - float2(Capsule.x + Capsule.z * 0.5, Capsule.y - 20.0);
    float2 vr = v / float2(1.45, 1.0);
    float rr = length(vr);
    float R = 30.0 + 44.0 * open;
    float2 dir = vr / max(rr, 0.001);
    float fl = NZ(dir * 46.0 + rr * 0.22 - Time * 60.0).b * 0.6 + NZ(dir * 95.0 + 20.0 - Time * 35.0).b * 0.55;
    float iris = smoothstep(R * 1.35, R * 0.2, rr + (fl - 0.55) * R * 1.3) * saturate(fl * 1.7 - 0.25);
    float flare = v.y / 6.0;
    float halo = exp(-rr / 95.0) * 0.45 * smoothstep(210.0, 90.0, rr) + exp(-flare * flare) * exp(-abs(v.x) / 330.0) * 0.3;
    float L = (iris + halo) * open;
    float a3 = saturate(L * 1.2);
    float3 lit = lerp(float3(1.0, 0.5, 0.1), Fire(L), smoothstep(0.25, 0.7, L)) * a3;
    q = float4(lit + q.rgb * (1.0 - a3 * 0.8), a3 + q.a * (1.0 - a3));
    float tall = v.y / (R * 0.92);
    float wide = 6.5 * open * sqrt(saturate(1.0 - tall * tall));
    float slit = (1.0 - smoothstep(wide - 1.0, wide + 2.5, abs(v.x + (NZ(float2(v.y * 2.0, Time * 80.0)).b - 0.5) * 6.0))) * open * step(abs(tall), 1.0);
    q = lerp(q, float4(0.02, 0.012, 0.008, 1.0), slit * 0.96);
#else
    q = float4(q.rgb + float3(0.90, 0.95, 1.0) * e * 0.45, saturate(q.a + e * 0.27));
#endif

    // nothing may end in a straight cut at the layer's own edge
    float2 edge = min(p, Region - p);
    q *= smoothstep(0.0, 14.0, min(edge.x, min(p.y, edge.y + 14.0)));
    return float4(min(q.rgb, 1.0), saturate(q.a));
}
