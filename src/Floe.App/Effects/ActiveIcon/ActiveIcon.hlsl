// Effects for the active dock icon, drawn on the icon itself with padding around it.
// Field holds the icon's signed distance in DIP ((r - 0.5) * 32; positive outside),
// so the neon and the glass follow each icon's real silhouette, round or square.
sampler2D Input : register(s0);
sampler2D Field : register(s1);
float Time : register(c0);
float Mode : register(c1);      // 0 neon tube, 1 liquid glass frame
float4 ColorA : register(c2);
float4 ColorB : register(c3);
float Strength : register(c4);
float2 Box : register(c5);      // x: padded size in DIP

float Dist(float2 uv)
{
    return (tex2D(Field, uv).r - 0.5) * 32.0;
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float total = max(Box.x, 1.0);
    float px = 1.0 / total;
    float4 icon = tex2D(Input, uv);
    float d = Dist(uv);
    float2 p = (uv - 0.5) * total;
    float a = atan2(p.y, p.x);
    // 2 DIP apart: the 8-bit field is too coarse for a smooth normal over 1 DIP
    float2 g = float2(Dist(uv + float2(2 * px, 0)) - Dist(uv - float2(2 * px, 0)),
                      Dist(uv + float2(0, 2 * px)) - Dist(uv - float2(0, 2 * px)));
    g = g / max(length(g), 1e-4);
    float k = saturate(Strength);

    if (Mode < 0.5)
    {
        // a tube hugging the edge 3 DIP out, built in layers: a white-hot filament inside the coloured glass,
        // a bloom leaving it, then a coloured haze. Two hues chase each other round the loop, one bead runs it
        // and catches the light as it passes, and the tube breathes so it never reads as a printed outline.
        float wobble = 0.14 * sin(a * 2.0 + Time * 0.7);
        float tb = d - 3.0 - wobble;
        float hot = exp(-tb * tb * 6.0);        // the filament, under a third of a DIP
        float body = exp(-tb * tb * 2.2);       // the glass of the tube, just over half a DIP
        float bloom = exp(-abs(tb) / 1.9);      // light leaving the tube
        float haze = exp(-abs(tb) / 5.5);       // the coloured room around it
        // the eased mix holds each hue longer than a plain sine, so the colour reads as two or three bands
        float flow = saturate(0.5 + 0.5 * sin(a * 1.6 + Time * 1.35));
        flow = flow * flow * (3.0 - 2.0 * flow);
        float3 tint = lerp(ColorA.rgb, ColorB.rgb, flow);
        // one bead runs the loop: a moving bright catch, the thing that says the tube is lit and alive
        float bead = pow(saturate(0.5 + 0.5 * cos(a - Time * 1.6)), 12.0);
        // the odd flicker, on its own beat, over a slow hum so the tube never sits perfectly still
        float h = frac(sin(floor(Time * 15.0) * 12.9898) * 43758.5453);
        float flick = (1.0 - (0.15 * step(0.93, h)) - (0.05 * step(0.78, h))) * (0.97 + 0.03 * sin(Time * 2.3));
        // the wide glow still carries light where the padded box ends: fade it out before that edge, or the
        // box shows as a faint square around the icon every time the tube flares
        float edge = 0.5 * total - max(abs(p.x), abs(p.y));
        // and it dies out by its distance from the icon, well inside the box: the haze keeps the icon's own
        // outline instead of filling the square it is drawn in
        float reach = 1.0 - smoothstep(5.5, 10.0, d);
        float outside = smoothstep(-0.5, 1.0, d) * smoothstep(0.0, 5.0, edge) * reach * k;
        float3 neon = (tint * (body * (1.00 + 0.80 * bead) + bloom * 0.80 + haze * 0.28)
                     + float3(1, 1, 1) * hot * (0.28 + 0.50 * bead)) * flick * outside;
        float alpha = saturate(body * 0.85 + (hot * 0.42) + (bloom * 0.45)) * outside;
        // premultiplied: rgb above alpha adds light, which is what a neon should do
        return float4(icon.rgb * (1 - alpha) + neon, saturate(icon.a * (1 - alpha) + alpha));
    }

    // the click's glass rings, carried on: light ripples run out from the icon's edge and come back, again
    // and again. They only light the space around the icon; the icon itself is never bent or covered.
    float2 key = normalize(float2(-0.486, -0.874));
    // each ripple is lit from the key side: the crest catches the light, the far side keeps a thin cooler edge,
    // so it reads as a lit ring seen from one side rather than a grey outline
    float facing = saturate(0.5 + 0.5 * dot(g, key));
    float lit = facing * facing * facing;
    float fill = pow(saturate(0.5 + 0.5 * dot(g, float2(0.8, 0.6))), 6.0);
    float back = pow(saturate(0.5 - 0.5 * dot(g, key)), 9.0);
    float shade = 0.22 + (1.20 * lit) + (0.30 * fill) + (0.14 * back);

    float waves = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        // every ripple keeps its own pace and beat: the outer ones start later, run slower and fade as they go,
        // and the crest wanders a little round the rim, so the pattern repeats without ever marching in step
        float swing = 0.5 - 0.5 * cos(Time * (1.43 + (0.18 * i)) + (i * 2.1));
        float at = 2.0 + (i * 1.9) + (swing * (2.1 - (0.15 * i)));
        float path = (0.30 * sin((a * 2.0) + (Time * 0.8) + (i * 1.3))) + (0.14 * sin((a * 5.0) - (Time * 1.1) + (i * 0.7)));
        float x = (d - at - path) / (0.55 + (0.12 * i));
        // a slower surge on its own period: some rings brighten while the others are still travelling
        float surge = 0.78 + (0.22 * sin((Time * (0.62 + (0.23 * i))) + i));
        // the light glints round the rim as it goes: one side of a ring catches, the rest stays quiet glass
        float glint = 0.22 + (0.78 * pow(saturate(0.5 + 0.5 * cos((a * 1.5) - (Time * (1.0 + (0.2 * i))) + (i * 1.9))), 5.0));
        // the crest, with a softer skirt behind it: a ripple of light has a body, a hairline does not
        waves += (exp(-x * x) + (exp(-abs(x) * 1.35) * 0.28)) * glint * pow(0.68, i) * (0.45 + 0.55 * swing) * surge;
    }

    // the light climbs and fades round the rim as it travels, so no ring ever reads as a printed circle
    waves *= 0.86 + (0.14 * sin((a * 3.0) - (Time * 1.3)));

    // a breath of light held at the icon's rim: the rings need a frame to come out of, or the space stays empty
    float held = exp(-max(d - 0.9, 0.0) * 1.4) * (0.55 + 0.45 * sin(Time * 0.55));

    // outside the icon only, fading out before the edge of the room the effect may draw in
    float room = 0.5 * total - max(abs(p.x), abs(p.y));
    float outside = smoothstep(0.2, 1.4, d) * smoothstep(0.0, 3.0, room) * k;
    float3 tint = lerp(float3(0.62, 0.78, 0.96), lerp(ColorA.rgb, ColorB.rgb, 0.5 + 0.5 * sin(a + Time * 0.7)), 0.55);
    float3 glow = (tint * ((shade * waves * 1.85) + (held * 0.07)) + float3(1, 1, 1) * (lit * waves * 0.6)) * outside;
    float alpha = saturate(max(glow.r, max(glow.g, glow.b)));
    // inside the icon the click's own glass drop keeps going (DockWindow.ClickGlass); this effect only
    // lights the space around it
    float4 inner = icon;

    // premultiplied: the light adds over whatever is behind
    return float4(inner.rgb * (1 - alpha * (1 - inner.a)) + glow * (1 - inner.a), saturate(inner.a + alpha * (1 - inner.a)));
}
