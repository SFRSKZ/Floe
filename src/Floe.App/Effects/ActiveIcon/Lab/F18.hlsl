// F18 The click that goes with F11, a 0.9 s one-shot: the icon bursts into smoke from its middle, the smoke is thrown out on
// every side and is gone, and the icon stands there again under it. It never runs backwards. SMOKE_STYLE: 1 leaning with the
// wind to the right, 2 leaning upwards, 3 out from a slit of fire. Mode carries the seed of this click.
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

#define WHOLE 0.9
#define LIFE 0.55
#define STEPS 30

// when each place lets go: the middle first, the rim right after it
float Tau(float2 x)
{
    float2 q = x + C1.x * 7.0;
    float n = NZ(q * 1.7).b * 0.65 + NZ(q * 5.3 + 71.0).b * 0.35;
    return 0.03 + 0.13 * length(x) / 27.0 + (n - 0.5) * 0.12;
}

// thrown out from the middle, hard at first and slower as it thins
float2 Vel(float2 x, float t)
{
    float2 q = x + C1.x * 7.0;
    float2 c = (NZ(q * 1.7 + float2(-t * 40.0, t * 50.0)).xy - 0.5) * 2.0 + (NZ(q * 4.1 + float2(t * 60.0, t * 45.0)).xy - 0.5) * 0.9;
    float2 v = x / (length(x) + 1.5) * (46.0 + 170.0 * exp(-max(t, 0.0) * 6.0)) + c * 84.0;
#if SMOKE_STYLE == 1
    return v + float2(12.0, -5.0);
#elif SMOKE_STYLE == 2
    return v + float2(0.0, -12.0);
#else
    return v;
#endif
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    // the field's clock only runs forwards, fastest at the start
    float u = saturate(AGE / WHOLE);
    float T = 0.70 * (1.0 - pow(1.0 - u, 1.7));
    float room = Room(p);
    float drain = smoothstep(0.0, 0.12, T);

    float t0 = Tau(p);
    float near = smoothstep(0.16, 0.0, t0 - T) * drain;
    float4 body = ICON(saturate(ToUv(p - (NZ(p * 5.0 + T * 200.0).xy - 0.5) * 9.0 * near)));
    body.rgb = Cool(body.rgb / max(body.a, 0.003), drain * 0.4) * body.a;
    body *= 1.0 - smoothstep(-0.03, 0.03, T - t0) * drain;
    // and the icon is back in its place, from the middle out, while the last of the smoke still leaves
    float back = smoothstep(0.0, 1.0, saturate((u - 0.46 - 0.12 * length(p) / 27.0) / 0.28));
    body = lerp(body, icon, back);

    float4 s = 0;
    float h = LIFE / STEPS;
    float age = h * H21(floor(p * 3.0) + 5.0);
    float2 x = p - Vel(p, T) * age;
    [loop]
    for (int i = 0; i < STEPS; i++)
    {
        float at = T - age;
        float4 d = ICON(saturate(ToUv(x)));
        if (at > 0.0 && d.a > 0.02)
        {
            float r = (at - Tau(x)) / 0.045;
            float w = exp(-r * r) * h / 0.08 * pow(max(1.0 - age / LIFE, 0.0), 0.9);
            float3 c = d.rgb / max(d.a, 0.003);
            float l = Luma(c);
            c = lerp(c, Pair(c, NZ(x * 2.1 + C1.x * 5.0).b), smoothstep(0.0, 0.18, age));
#if SMOKE_STYLE == 3
            c = lerp(Fire(l * 0.45 + 0.58), c, smoothstep(0.10, 0.48, age));
#endif
            // it leaves in strands, not as one sheet
            float strand = NZ(x * 3.4 + C1.x * 9.0).b * 0.55 + NZ(x * 8.0 + 40.0).b * 0.45;
            w *= lerp(1.0, 1.9 * smoothstep(0.40, 0.64, strand), smoothstep(0.03, 0.16, age));
            float a = d.a * w * (0.7 + 0.7 * l);
            s += float4(c * a, a);
        }
        x -= Vel(x, at) * h;
        age += h;
    }
    s /= max(1.0, s.a);
    // thinned out well inside the box: a tail that reaches its edge must not end in a straight cut
    s *= smoothstep(-1.0, 13.0, 0.5 * TOTAL - length(p)) * (1.0 - smoothstep(0.66, 0.94, u));
    float4 q = Over(s, body);

    float cut = (T - t0) / 0.03;
    float e = exp(-cut * cut) * icon.a * drain * (1.0 - back);
#if SMOKE_STYLE == 3
    q = Add(q, float3(1.0, 0.55, 0.12) * e * 0.9, e * 0.55);
    float open = smoothstep(0.03, 0.16, T) * (1.0 - smoothstep(0.34, 0.52, T));
    float rr = length(p / float2(1.15, 1.0));
    float2 dir = p / max(length(p), 0.001);
    float fl = NZ(dir * 40.0 + rr * 0.6 - T * 160.0).b * 0.6 + NZ(dir * 90.0 + 20.0).b * 0.55;
    float iris = smoothstep(31.0, 5.0, rr + (fl - 0.55) * 30.0) * saturate(fl * 1.7 - 0.2) * open * room;
    q = Over(Lit(Fire(0.45 + iris * 0.7), iris * 1.15), q);
    float tall = p.y / 25.0;
    float wide = 3.2 * open * sqrt(saturate(1.0 - tall * tall));
    float slit = (1.0 - smoothstep(wide - 0.5, wide + 0.9, abs(p.x + (NZ(float2(p.y * 5.0, T * 200.0)).b - 0.5) * 3.0))) * open * step(abs(tall), 1.0);
    q = lerp(q, float4(0.02, 0.012, 0.008, 1.0), slit * 0.95);
#else
    q = Add(q, float3(0.90, 0.95, 1.0) * e * 0.5, e * 0.3);
#endif
    // exactly the icon at both ends
    return lerp(icon, q, smoothstep(0.0, 0.03, T) * (1.0 - smoothstep(0.94, 1.0, u)));
}
