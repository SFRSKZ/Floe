// F12 The Lord of the Rings, Gondor: the White Tree's leaves falling. Inside the icon's own shape, a few long narrow
// leaves drift down, swaying and slowly turning about their length, so the dark green-silver top and the pale silver
// underside take turns, the underside flashing as it tips into the light; now and then a small white blossom
// follows them. Each leaf casts a thin crisp shadow on the icon. The leaves are a baked atlas (LeafAtlas) with
// hand-made mip levels: the level is picked from the pixel's size, so the veins stay sharp and never shimmer.

// the leaf's cell on the screen, in DIP (the blade is about nine tenths of it), and the blossom's width
#define LEAF 19.0
#define BLOSSOM 10.0
#define LEAVES 5

// one level of the atlas: q in the cell (0..1), s the sprite (0 leaf top, 1 leaf underside, 2 blossom)
float4 AtlasAt(float2 q, float s, float level)
{
    float k = exp2(-level);
    q = clamp(q, 0.004, 0.996);
    return ATLAS(float2((s + q.x) / 3.0 * k, 1.0 - k + q.y * 0.5 * k));
}

// the sprite between the two levels that fit, empty outside its cell
float4 Sprite(float2 q, float s, float lod)
{
    float l0 = floor(lod);
    float4 c = lerp(AtlasAt(q, s, l0), AtlasAt(q, s, min(l0 + 1.0, 3.0)), lod - l0);
    float inside = step(0.0, q.x) * step(q.x, 1.0) * step(0.0, q.y) * step(q.y, 1.0);
    return c * inside;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    // device pixels per DIP, for the atlas level: the screen's scale, whatever the dock's DPI or the preview's zoom
    float px = 1.0 / max(length(ddx(p)), 1e-4);
    // inside the icon's shape only: the leaves fade out over the last DIP and a half before its edge
    float mask = 1.0 - smoothstep(-1.6, -0.15, DistP(p));
    if (mask <= 0.0) return icon;

    float3 light = normalize(float3(-0.45, -0.75, 0.5));
    float3 halfway = normalize(light + float3(0, 0, 1));
    float shadow = 0.0;
    float4 leaves = 0;

    [loop] for (int i = 0; i < LEAVES; i++)
    {
        float fi = (float)i;
        // each leaf falls through the icon in about four seconds, then a new one starts; the five are spaced evenly
        // through the fall, so three or four are always in sight and the icon is never bare or crowded
        float period = 4.0;
        float tt = t + period * (fi / LEAVES + 0.06 * H11(fi * 3.17 + 1.3));
        float cycle = floor(tt / period);
        float f = frac(tt / period);
        float seed = fi * 17.0 + cycle * 1.37;

        // a pendulum fall: it swings side to side, drifts with a light wind, and slows at the top of each swing
        float swayF = 1.05 + 0.45 * H11(seed + 3.0);
        float ph = TAU * H11(seed + 4.0);
        float swing = f * TAU * swayF + ph;
        float swayA = 2.5 + 3.0 * H11(seed + 2.0);
        float x0 = (H11(seed) - 0.5) * HALF * 1.25;
        float drift = 2.0 + (H11(seed + 1.0) - 0.5) * HALF * 0.5;
        float fall = f + 0.035 * sin(2.0 * swing);
        float2 c = float2(x0 + drift * f + swayA * sin(swing), lerp(-HALF - 0.6 * LEAF, HALF + 0.6 * LEAF, fall));
        // it lies near level and tips with its swing, nose first
        float ang = (H11(seed + 7.0) - 0.5) * 1.1 + 0.5 * cos(swing) + (H11(seed + 8.0) < 0.5 ? PI : 0.0);
        // and it rocks about its length with each swing, turning over once or not at all on the way down: mostly
        // its top shows, then its silver underside, and only for a moment its edge
        // about one in three turns over, quickly, somewhere on the way down
        float at = 0.15 + 0.55 * H11(seed + 6.0);
        float flip = H11(seed + 9.0) < 0.36 ? PI * smoothstep(at, at + 0.22, f) * (H11(seed + 11.0) < 0.5 ? -1.0 : 1.0) : 0.0;
        float phi = (H11(seed + 5.0) < 0.5 ? 0.0 : PI) + 0.8 * sin(swing + 0.7) + flip;
        float w = cos(phi);
        float size = LEAF * (0.85 + 0.3 * H11(seed + 10.0));

        float2 d = p - c;
        if (dot(d, d) > 0.36 * (size + 3.0) * (size + 3.0)) continue;

        float wl = (w < 0.0 ? -1.0 : 1.0) * max(abs(w), 0.07);
        float side = w < 0.0 ? 1.0 : 0.0;
        // the level: texels across the leaf per device pixel near one; squeezed edge-on it takes a coarser one
        float lod = clamp(log2(256.0 / (size * px)) - 0.6 + 0.5 * log2(1.0 / max(abs(w), 0.25)), 0.0, 3.0);

        float2 q = Rot(d, -ang);
        float2 cell = float2(q.x / size + 0.5, q.y / (wl * size * 0.5) + 0.5);
        float4 leaf = Sprite(cell, side, lod);

        // the shadow: the same leaf a little down and right, on the icon
        float2 qs = Rot(d - float2(0.9, 1.5), -ang);
        shadow = max(shadow, Sprite(float2(qs.x / size + 0.5, qs.y / (wl * size * 0.5) + 0.5), side, lod).a);

        if (leaf.a > 0.0)
        {
            // the face's normal: tilted about the leaf's length by phi, turned with the leaf; the side we see
            float2 n2 = Rot(float2(0.0, -sin(phi)), ang);
            float3 n = float3(n2, cos(phi)) * (w < 0.0 ? -1.0 : 1.0);
            float dif = saturate(dot(n, light));
            float3 rgb = leaf.rgb * (0.62 + 0.55 * dif);
            // the top is waxy and glints tight; the underside's fine hairs give a broad silver sheen
            float spec = side > 0.5 ? pow(saturate(dot(n, halfway)), 10.0) * 0.45 : pow(saturate(dot(n, halfway)), 44.0) * 0.6;
            rgb += float3(0.88, 0.95, 0.94) * spec * leaf.a;
            // seen nearly edge-on the blade darkens into its own thickness
            rgb *= lerp(0.7, 1.0, smoothstep(0.07, 0.35, abs(w)));
            leaves = Over(float4(rgb, leaf.a), leaves);
        }
    }

    // a blossom now and then: one in about two of every three passes, slower and turning flat in the air
    {
        float period = 8.0;
        float tt = t + 7.0;
        float cycle = floor(tt / period);
        float f = frac(tt / period) * period / 5.5;
        float seed = 91.0 + cycle * 2.13;
        if (f < 1.0 && frac(cycle / 3.0) < 0.6)
        {
            float swing = f * TAU * 0.9 + TAU * H11(seed + 1.0);
            float2 c = float2((H11(seed + 2.0) - 0.5) * HALF * 1.1 + 2.5 * f + 3.0 * sin(swing),
                              lerp(-HALF - BLOSSOM, HALF + BLOSSOM, f));
            float2 d = p - c;
            if (dot(d, d) < BLOSSOM * BLOSSOM)
            {
                float rot = TAU * H11(seed + 3.0) + f * TAU * 0.6;
                // it tips about one axis as it falls, foreshortening to an ellipse, never quite edge-on
                float tilt = 0.55 + 0.4 * sin(swing * 0.8);
                float wb = cos(tilt);
                float2 q = Rot(d, -rot);
                float cellH = BLOSSOM / 0.92;
                float2 cell = float2(0.25 + 0.5 * (q.x / cellH + 0.5), (q.y / (wb * cellH)) + 0.5);
                float lod = clamp(log2(128.0 / (cellH * px)) - 0.6, 0.0, 3.0);
                float4 bloom = Sprite(cell, 2.0, lod);
                float3 n = float3(Rot(float2(0.0, -sin(tilt)), rot), wb);
                float3 rgb = bloom.rgb * (0.72 + 0.4 * saturate(dot(n, light)));
                leaves = Over(float4(rgb, bloom.a), leaves);
                float2 qs = Rot(d - float2(0.7, 1.2), -rot);
                shadow = max(shadow, Sprite(float2(0.25 + 0.5 * (qs.x / cellH + 0.5), (qs.y / (wb * cellH)) + 0.5), 2.0, lod).a);
            }
        }
    }

    float4 c = icon;
    c.rgb *= 1.0 - 0.42 * shadow * mask;
    return Over(leaves * mask, c);
}
