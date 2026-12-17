// F18 Wraith World click, a 0.9 s one-shot to go with F11: the wisps are drawn into the rim, then a shriek
// bursts out as a ragged front of the same feathery wisps, the icon goes pale and doubled like a thing seen
// in the wraith world, and the shreds drift up and thin out until the plain icon is back.

#define LIFE 0.9

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float u = saturate(AGE / LIFE);
    float room = Room(p);
    float len = length(p);
    float2 dir = p / max(len, 1e-3);

    float inhale = sin(saturate(u / 0.20) * PI);              // 0 -> 1 -> 0 as the mist is drawn in
    float go = saturate((u - 0.16) / 0.72);                   // the burst's own clock
    float burst = 1.0 - pow(1.0 - go, 2.6);                   // fast out, slowing
    float fade = 1.0 - smoothstep(0.35, 1.0, go);
    float ghost = smoothstep(0.10, 0.26, u) * (1.0 - smoothstep(0.55, 0.95, u));

    // the icon shivers in the wraith world: rows of it waver while the ghost holds
    float2 wob = float2((VNoise(float2(p.y * 0.16, AGE * 14.0)) - 0.5) * 3.2 * ghost, 0.0) / TOTAL;
    float2 body = (uv - 0.5) * (1.0 + 0.07 * inhale) + 0.5 + wob;
    float4 ic = ICON(saturate(body));

    float d = Dist(uv);
    float dExt = d > 13.0 ? max(d, length(max(abs(p) - HALF, 0.0))) : d;

    // the icon's own outer colour, read just inside the rim along the ray from the centre (as F11 wears it)
    float rim = max(0.0, len - max(dExt, 0.0));
    float4 s1 = ICON(saturate(ToUv(dir * max(rim - 3.0, 0.0))));
    float4 s2 = ICON(saturate(ToUv(dir * max(rim - 6.0, 0.0))));
    float3 iconCol = (s1.rgb + s2.rgb) / max(s1.a + s2.a, 1e-3);
    float luma = dot(iconCol, float3(0.299, 0.587, 0.114));
    iconCol = saturate(lerp(luma.xxx, iconCol, 1.35));
    float3 bright = saturate(iconCol * 1.20 + 0.14);
    float3 deep = iconCol * 0.28 + 0.03;
    float3 pale = saturate(lerp(bright, float3(0.86, 0.93, 0.96), 0.55));

    // the wraith body: drained of colour, pale, with the shape thrown outward twice
    float3 flat = Unpremul(ic);
    float grey = dot(flat, float3(0.299, 0.587, 0.114));
    float3 drained = lerp(flat, saturate(grey * 0.75 + pale * 0.35), ghost * 0.72);
    float4 result = float4(drained * ic.a, ic.a);

    // the shape thrown outward once, torn by noise so it reads as a ghost and not a second disc
    float echo = ICON(saturate((uv - 0.5) / (1.08 + 0.16 * burst) + 0.5 - wob * 1.6)).a;
    float echoA = echo * (1.0 - ic.a) * ghost * smoothstep(0.25, 0.75, VNoise(dir * 7.0 + float2(AGE * 3.0, p.y * 0.08))) * 0.30 * room;
    result = Over(float4(pale * echoA, echoA), result);

    // the burst: a ragged front running out from the rim, long wisps trailing behind it
    float swirl = (VNoise(dir * 3.0 + float2(AGE * 2.1, -AGE * 1.7)) - 0.5) * 2.3;
    float rn = saturate((dExt + 4.0) / 22.0);
    float2 q = Rot(dir, swirl * rn * (0.35 + rn));
    float tear = VNoise(q * 6.5 + 2.3);
    float front = lerp(-2.0, 13.0, burst) + (tear - 0.5) * 8.0 * go;
    float behind = front - dExt;                              // > 0 inside the front
    float tail = lerp(4.0, 10.0, go);
    float shell = smoothstep(-2.2, 0.6, behind) * (1.0 - smoothstep(1.0, tail, behind));
    // the shreds lift as they die, smoke rather than a ring
    float rise = go * go * 2.6;
    float n = VNoise(q * 9.0 + float2(1.7, (dExt * 0.09) - AGE * 5.0 + rise)) * 0.62
            + VNoise(q * 17.0 + float2(4.1, (dExt * 0.14) - AGE * 7.0 + rise * 1.4)) * 0.38;
    float thresh = 0.28 + 0.34 * go;
    float wisp = smoothstep(thresh - 0.12, thresh + 0.16, n) * shell;
    float soft = smoothstep(thresh - 0.30, thresh + 0.10, n) * shell * 0.42;
    float crest = Glow(behind - 0.6, 1.3) * smoothstep(0.30, 0.62, n);

    float live = step(0.001, go) * fade * smoothstep(-4.2, -0.8, d) * room
               * (1.0 - smoothstep(13.0, 20.0, dExt));              // thins out well inside the box
    float3 smoke = lerp(lerp(deep, iconCol, 0.65), bright, saturate(wisp * 1.1 + crest));
    smoke = lerp(smoke, pale, saturate(crest * 0.75));
    float smokeA = saturate(max(max(wisp, soft), crest * 0.9)) * live;
    result = Over(Lit(smoke, smokeA), result);

    // the inhale: the mist gathers tight on the rim, then the flash as it lets go
    float gather = inhale * exp(-pow((d - (1.0 - u / 0.20) * 9.0) / 3.0, 2.0)) * smoothstep(-4.0, -0.6, d)
                 * smoothstep(0.30, 0.70, VNoise(dir * 8.0 + float2(AGE * 6.0, AGE * 3.0)));
    float snap = exp(-pow((u - 0.18) / 0.07, 2.0));
    float edge = saturate(gather + snap * Glow(d, 2.2)) * room;
    result = Add(result, bright * edge * 0.9, edge * 0.55);
    return result;
}
