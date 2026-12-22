// F11 The Lord of the Rings, the unseen world: the icon wears away at its edges and the wind carries it off as smoke,
// the way things do while the Ring is on. Each pixel follows the wind back and gathers what the icon shed on the way.
// SMOKE_STYLE: 1 a wind to the right, 2 the drained icon smoking upwards all round, 3 the same shreds burning.
#ifndef SMOKE_STYLE
#define SMOKE_STYLE 1
#endif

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

// SmokeNoise: rg a divergence-free wind, b a cloud
float3 NZ(float2 q) { return ATLAS((frac(q / 256.0) * 256.0 + 1.0) / 258.0).rgb; }

#define LIFE 0.95
#define STEPS 26

float2 Vel(float2 x, float t)
{
    float2 c = (NZ(x * 1.9 + float2(-t * 22.0, t * 30.0)).xy - 0.5) * 2.0 + (NZ(x * 4.3 + float2(t * 40.0, t * 25.0)).xy - 0.5) * 0.9;
#if SMOKE_STYLE == 1
    return float2(24.0, -9.0) + c * 34.0;
#elif SMOKE_STYLE == 2
    return float2(1.0, -23.0) + c * 30.0;
#else
    return x / max(length(x), 1.0) * 13.0 + float2(0.0, -15.0) + c * 32.0;
#endif
}

// where the icon is wearing away at time t: patches that wander along it
float Shed(float2 x, float t) { return smoothstep(0.42, 0.68, NZ(x * 2.3 + float2(-t * 26.0, t * 17.0)).b); }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float grow = smoothstep(0.0, 0.6, AGE);
    float room = Room(p);
    float4 s = 0;
    float h = LIFE / STEPS;
    float age = h * H21(floor(p * 3.0) + 9.0);
    float2 x = p - Vel(p, Time) * age;
    [loop]
    for (int i = 0; i < STEPS; i++)
    {
        float4 d = ICON(saturate(ToUv(x)));
        if (d.a > 0.05)
        {
            float rim = smoothstep(-11.0, -2.0, DistP(x));
            float w = Shed(x, Time - age) * rim * pow(max(1.0 - age / LIFE, 0.0), 1.2) * h * 4.4;
            float3 c = d.rgb / max(d.a, 0.003);
            float l = Luma(c);
            c = lerp(c, Pair(c, NZ(x * 2.1 + 40.0).b), smoothstep(0.0, 0.25, age));
#if SMOKE_STYLE == 3
            c = lerp(Fire(l * 0.4 + 0.62), c, smoothstep(0.15, 0.9, age));
#endif
            float a = d.a * w * (0.7 + 0.6 * l);
            s += float4(c * a, a);
        }
        x -= Vel(x, Time - age) * h;
        age += h;
    }
    s /= max(1.0, s.a);
    // thinned out well inside the box: a tail that reaches its edge must not end in a straight cut
    s *= smoothstep(0.0, 13.0, 0.5 * TOTAL - max(abs(p.x), abs(p.y))) * grow;

    // the icon itself: its middle stays sharp, its edge is thin where it is wearing away
    float d0 = Dist(uv);
    float worn = Shed(p, Time) * smoothstep(-6.5, -0.5, d0) * grow;
    float3 flat = Unpremul(icon);
#if SMOKE_STYLE == 2
    float drain = (0.34 + 0.12 * sin(Time * 1.7)) * grow;
#else
    float drain = 0.35 * smoothstep(-13.0, -1.0, d0) * grow;
#endif
    float4 body = float4(Cool(flat, drain) * icon.a, icon.a) * (1.0 - worn * 0.72);
    float inner = smoothstep(-15.0, -4.0, d0);
    float4 q = Over(s * lerp(0.35, 1.0, inner), body);
#if SMOKE_STYLE == 3
    // embers along the edge that is burning off
    float ember = Glow(d0 + 1.2, 2.2) * Shed(p, Time) * grow * room;
    q = Add(q, float3(1.0, 0.50, 0.10) * ember * 0.95, ember * 0.6);
#else
    float glint = Glow(d0 + 1.0, 1.6) * Shed(p, Time) * grow * room;
    q = Add(q, float3(0.90, 0.95, 1.0) * glint * 0.4, glint * 0.25);
#endif
    return q;
}
