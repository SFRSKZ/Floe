// F12 The Lord of the Rings, Gondor: the White Tree's leaves. Inside the icon's own shape the tree's wind turns: a
// slow vortex carries a handful of long narrow leaves round and down, each lying across its own path, so the swirl
// reads in still frames, each rocking about its length and rolling between its pale silver underside and its deep
// green top, so the two faces take turns as it sinks. The vortex tightens as it sinks, and the leaves nearer the
// viewer are larger, brighter and sharper than the ones behind. Now and then a white blossom follows them down,
// turning flat in the air. Each leaf casts a thin crisp shadow on the icon, so a pale leaf still separates from a
// white icon. The leaves are a baked atlas (LeafAtlas) with hand-made mip levels: the level is picked from the
// pixel's size, so the veins stay sharp and never shimmer.

// the leaf's cell on the screen, in DIP (the blade is about nine tenths of it), and the blossom's width
#define LEAF 16.0
#define BLOSSOM 9.5
#define LEAVES 9
// one descent of a leaf, in seconds: the study's own loop, so the tree breathes with the clock
#define FALL 6.0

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

    // the wind turns the whole icon once per loop; each leaf rides that turn at its own radius, so the nine of them
    // circle the same vortex and sink through it at the same time
    float swirl = t * (TAU / FALL);
    float sc = cos(swirl), ss = sin(swirl);
    // how bright the icon is under them: over a pale icon a leaf has to turn to its deep green to stay a leaf
    float back = saturate(dot(icon.rgb, float3(0.3, 0.4, 0.3)) * 1.8);

    [loop] for (int i = 0; i < LEAVES; i++)
    {
        float fi = (float)i;
        // The nine are spaced evenly through one descent, so three or four are always in sight; a leaf takes a new
        // seed only while it is out of sight above the icon, so the drop never jumps
        float tt = t / FALL + fi / LEAVES;
        float cycle = floor(tt);
        float f = frac(tt);
        float seed = fi * 17.0 + cycle * 1.37;

        // its radius and angle on the vortex, its place on that circle this instant
        float ra = TAU * H11(seed + 2.0) + fi * 2.4;
        float rr = 4.0 + 12.0 * H11(seed + 3.0);
        float2 o = float2(cos(ra) * rr, sin(ra) * rr);
        o = float2(sc * o.x - ss * o.y, ss * o.x + sc * o.y);
        // the vortex tightens as the leaf sinks, so the swirl is a funnel rather than a flat wheel
        float funnel = lerp(1.1, 0.62, f);
        float2 c = float2(o.x * funnel, lerp(-HALF - 1.4 * LEAF, HALF + 1.4 * LEAF, f) + o.y * 0.6 * funnel);

        // it lies across its path: the wind is in its angle, and it rocks a little as it goes
        float ang = swirl + ra + PI * 0.5 + 0.5 * sin(f * TAU * 1.5 + ra);
        // it rocks about its length between two thirds and the full face, so it never folds to a bare line: at dock
        // size a leaf has to keep its body, or it reads as a scratch rather than as a leaf
        float w = 0.62 + 0.38 * (0.5 + 0.5 * sin(f * TAU * 0.8 + ra));
        // and it rolls as it sinks, so the pale silver underside and the deep green top take turns. Over a bright
        // icon it stays on the green face, because a pale leaf on white is no leaf at all
        float green = max(1.0 - (0.5 + 0.5 * sin(f * TAU * 0.8 + ra + 1.9)), back);
        // its depth on the vortex: the leaves in front are larger, brighter and sharper than the ones behind
        float depth = 0.5 + 0.5 * sin(swirl + ra);
        float size = LEAF * (0.86 + 0.24 * H11(seed + 10.0)) * lerp(0.84, 1.1, depth);

        float2 d = p - c;
        if (dot(d, d) > 0.36 * (size + 3.0) * (size + 3.0)) continue;

        // the level: texels across the leaf per device pixel near one; squeezed flat it takes a coarser one
        float lod = clamp(log2(256.0 / (size * px)) - 0.6 + 0.35 * (1.0 - depth)
                          + 0.5 * log2(1.0 / max(w, 0.5)), 0.0, 3.0);

        float2 q = Rot(d, -ang);
        float4 leaf = Sprite(float2(q.x / size + 0.5, q.y / (w * size * 0.5) + 0.5), 1.0, lod);

        // the shadow: the same leaf a little down and right, on the icon, tight enough to edge the blade
        float2 qs = Rot(d - float2(0.45, 0.7), -ang);
        shadow = max(shadow, Sprite(float2(qs.x / (size * 0.94) + 0.5, qs.y / (w * size * 0.47) + 0.5), 1.0, lod).a);

        if (leaf.a > 0.0)
        {
            // the face's normal: leaned back by the rock, turned with the leaf
            float2 n2 = Rot(float2(0.0, -sqrt(1.0 - w * w)), ang);
            float3 n = float3(n2, w);
            float dif = saturate(dot(n, light));
            float3 rgb = leaf.rgb * (0.52 + 0.7 * dif) * lerp(0.78, 1.1, depth);
            // seen nearly edge-on the blade darkens into its own thickness
            rgb *= lerp(0.72, 1.0, smoothstep(0.62, 0.9, w));
            // the silver face stays as the atlas drew it; the green face is that same pale blade in deep shade
            rgb = lerp(rgb, rgb * float3(0.25, 0.45, 0.32), green);
            // the waxy top glints tight, the hairy underside gives a broad sheen; either way the edge reads
            float spec = pow(saturate(dot(n, halfway)), lerp(9.0, 40.0, green)) * lerp(0.55, 0.8, green);
            rgb += float3(0.92, 0.97, 0.96) * spec * leaf.a;
            leaves = Over(float4(rgb, leaf.a), leaves);
        }
    }

    // a blossom now and then: two in a loop, slower, turning flat in the air and riding the vortex further out
    {
        float period = FALL * 0.5;
        float tt = t / period + 0.42;
        float cycle = floor(tt);
        float f = frac(tt);
        float seed = 91.0 + cycle * 2.13;
        float ra = TAU * H11(seed + 1.0);
        float2 o = float2(cos(ra), sin(ra)) * (9.0 + 6.0 * H11(seed + 4.0));
        // it rides the same wind, at half its speed
        float hc = cos(swirl * 0.5), hs = sin(swirl * 0.5);
        o = float2(hc * o.x - hs * o.y, hs * o.x + hc * o.y);
        float2 c = float2(o.x, lerp(-HALF - BLOSSOM, HALF + BLOSSOM, f) + o.y * 0.5);
        float2 d = p - c;
        if (dot(d, d) < BLOSSOM * BLOSSOM)
        {
            float rot = TAU * H11(seed + 3.0) + f * TAU * 0.7;
            // it tips about one axis as it falls, foreshortening to an ellipse, never quite edge-on
            float tilt = 0.6 + 0.45 * sin(f * TAU + ra);
            float wb = max(cos(tilt), 0.25);
            float2 q = Rot(d, -rot);
            float cellH = BLOSSOM / 0.92;
            float2 cell = float2(0.25 + 0.5 * (q.x / cellH + 0.5), (q.y / (wb * cellH)) + 0.5);
            float lod = clamp(log2(128.0 / (cellH * px)) - 0.6, 0.0, 3.0);
            float4 bloom = Sprite(cell, 2.0, lod);
            float3 n = float3(Rot(float2(0.0, -sin(tilt)), rot), wb);
            float3 rgb = bloom.rgb * (0.8 + 0.4 * saturate(dot(n, light)));
            rgb += float3(1.0, 0.98, 0.9) * pow(saturate(dot(n, halfway)), 22.0) * 0.35 * bloom.a;
            // and the same trick: on a bright icon the white petals take a little shade so they still read
            rgb = lerp(rgb, rgb * float3(0.55, 0.62, 0.55), back * 0.85);
            leaves = Over(float4(rgb, bloom.a), leaves);
            float2 qs = Rot(d - float2(0.6, 1.1), -rot);
            shadow = max(shadow, Sprite(float2(0.25 + 0.5 * (qs.x / cellH + 0.5), (qs.y / (wb * cellH)) + 0.5), 2.0, lod).a);
        }
    }

    float4 c = icon;
    // a thin dark backing under every leaf, so a pale one still separates from a white icon
    c.rgb *= 1.0 - 0.62 * shadow * mask;
    return Over(leaves * mask, c);
}


