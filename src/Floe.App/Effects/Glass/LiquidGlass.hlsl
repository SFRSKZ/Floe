sampler2D Input : register(s0);
float2 Size : register(c0);
// capsule at rest: left, top, width, height (window DIPs)
float4 Capsule : register(c1);
float Radius : register(c2);
float Hover : register(c3);
float Bulge : register(c4);
float Plateau : register(c5);
float Sigma : register(c6);
// × the bend at the rim (1: Liquid Glass UI's own, 44 design units at the very edge)
float Refraction : register(c7);
// how far red and blue part along the bend (Liquid Glass UI's default 0.12)
float Dispersion : register(c8);
// × the bevel's width (1: Liquid Glass UI's own, 0.42 of the glass's height, kept within the corner)
float Bevel : register(c9);
// how much the rim mirrors what lies around the dock (0: nothing)
float Mirror : register(c10);
// the light's strength: rim light, inner shading, top reflection, caustic (0: plain refracting glass)
float Light : register(c11);
// the dock colour picked in the settings (rgb 0..1) and how much of it the glass takes (a; 0: clear glass)
float4 Tint : register(c12);
// how far the left (x) and right (y) sides reach out at the top while the cursor is near that end
float2 Stretch : register(c13);

// The look is Liquid Glass UI's (github.com/bilalgursen/liquid-glass, MIT, (c) 2026 Bilal Abdullah Gursen):
// its clear glass's bevel height field, inward bend, inner shading, rim light, top reflection, rim mirror and
// caustic, with its exact values. Its lengths are in design units, 120 to the glass's height: U below.

// the top edge rises under the cursor the same way the rim warp lifts it
float Top(float x)
{
    float d = max(0, abs(x - Hover) - Plateau);
    return Capsule.y - Bulge * exp(-d * d / (2 * Sigma * Sigma));
}

// signed distance to the rounded capsule, negative inside
float Distance(float2 p)
{
    float top = Top(p.x);
    float bottom = Capsule.y + Capsule.w;
    // the sides stretch as the drawn outline does (DockWindow.ApplySideStretch): nothing at the foot, all at the top;
    // without it the rim light stayed at the resting end, a second line inside the stretched one
    float2 reach = Stretch * smoothstep(0, 1, (bottom - p.y) / Capsule.w);
    float left = Capsule.x - reach.x;
    float right = Capsule.x + Capsule.z + reach.y;
    float2 centre = float2((left + right) * 0.5, (top + bottom) * 0.5);
    float2 extent = float2((right - left) * 0.5, (bottom - top) * 0.5);
    float2 q = abs(p - centre) - extent + Radius;
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - Radius;
}

// the bevel's height: 0 on the rim, rising to 1 a bevel's width in, round like a drop's edge
float Height(float d, float bevel)
{
    float t = pow(saturate(-d / bevel), 1 / 1.4);
    return sqrt(1 - (1 - t) * (1 - t));
}

// how far the glass shifts what is seen through it, in bevel widths, at x bevel widths in from the rim
float Bend(float x)
{
    float u = 1 - x;
    float u3 = u * u * u;
    // the squircle's height, (1 - u^4)^(1/4), and its slope (also the tangent of the ray's angle to the surface)
    float inside = max(1 - u3 * u, 0.0001);
    float height = sqrt(sqrt(inside));
    float slope = u3 * height / inside;
    // Snell: sin in the glass is sin outside over 1.5; the ray leaves the straight line by the difference
    float sine = slope / sqrt(1 + slope * slope) / 1.5;
    float inGlass = sine / sqrt(1 - sine * sine);
    float turned = (slope - inGlass) / (1 + slope * inGlass);
    // the glass is a bevel thick at the face, on a slab of 0.6 more
    return (height + 0.6) * turned;
}

float3 Dim(float3 k) { return pow(saturate(k), 1 / 2.2); }

float3 Back(float2 p) { return tex2D(Input, saturate(p / Size)).rgb; }

float3 Patch(float2 p, float2 across)
{
    return Back(p) * 0.4 + Back(p + across) * 0.3 + Back(p - across) * 0.3;
}

float3 Vibrant(float3 color)
{
    float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
    // lift deep wallpaper tones, keep the hue; as saturated as the kit's CSS glass (backdrop-saturate 150%)
    return saturate(0.06 + luminance * 0.88 + (color - luminance) * 1.5);
}

// Coloured glass: the desktop comes through filtered by the glass's hue, so it stays seen through the colour, and a
// little of the colour's own light is scattered in, so a dark desktop still reads as the colour. A darker colour lets
// less through.
float3 Stain(float3 color)
{
    float v = max(max(Tint.r, Tint.g), Tint.b);
    float3 filter = Tint.rgb / max(v, 0.001);
    float3 stained = color * filter * (0.5 + 0.8 * v) + Tint.rgb * 0.32;
    return lerp(color, saturate(stained), Tint.a);
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Size;
    float alpha = tex2D(Input, uv).a;
    float U = Capsule.w / 120;
    float e = 1.25 * U;
    float d = Distance(p);
    float dx = Distance(p + float2(e, 0));
    float dy = Distance(p + float2(0, e));
    // outwards, across the rim
    float2 dir = normalize(float2(dx - d, dy - d) + 0.000001);

    // a rounded box's bevel stays within its corner; square (the taskbar) has no corner to keep to, so it takes
    // the whole of it, or the glass shows no bend at all
    // Apple's bars bend in a band a little over a quarter of their height; the face between stays flat and true
    float bevel = (Radius < 0.5 ? 50.4 * U : max(min(34 * U, Radius), 2 * U)) * Bevel;
    float h = Height(d, bevel);
    float2 grad = float2(Height(dx, bevel) - h, Height(dy, bevel) - h) / 1.25;
    float3 normal = normalize(float3(-grad * 42, 1));
    float depth = saturate(1 - h);

    // Refraction: the bend of a real slab of glass with a convex squircle bezel (the profile Apple's Liquid Glass
    // recreations use, kube.io/blog/liquid-glass-css-svg), traced with Snell's law into glass of index 1.5. The
    // face is flat, so the middle stays true; the bezel pulls in what lies further inside, steeply at the very rim,
    // where the picture turns over, easing to nothing a bevel's width in.
    float bend_ = Bend(saturate(-d / bevel)) * bevel * Refraction;
    float2 bend = -dir * bend_;
    // a little colour split: more would fringe white text into a rainbow
    float split = Dispersion * 0.12;
    float3 glass = float3(Back(p + bend * (1 + split)).r, Back(p + bend).g, Back(p + bend * (1 - split)).b);
    // the colour goes into what the glass lets through; the rim light and reflections on top stay white
    glass = Stain(Vibrant(glass / max(alpha, 0.0001)));
    float3 plain = Stain(Vibrant(Back(p) / max(alpha, 0.0001)));

    // Light, the way Apple's bars carry it: no shading across the face, only the rim. A hairline specular where a
    // light from the upper left lands (the top-left arc brightest, the straight top edge a little) and its echo
    // from inside the glass on the opposite arc; a soft glow a few pixels wide under it; and a faint darker edge
    // just inside, where the glass is thickest, so the rim reads as a lens and not as a drawn outline.
    float rimW = max(U, 0.8);
    float2 lightDir = normalize(float2(-1, -1.15));
    float facing = dot(dir, lightDir);
    float lit = pow(saturate(facing), 3) + pow(saturate(-facing), 3) * 0.55;
    float hair = 1 - smoothstep(0, rimW * 1.3, abs(d + rimW * 0.9));
    float glow = exp(-(d + rimW) * (d + rimW) / (36 * rimW * rimW)) * step(d, 0);
    float edgeDark = smoothstep(-bevel * 0.45, -rimW * 2.5, d) * (1 - smoothstep(-rimW * 2.5, 0, d));

    // The rim takes the colour of what lies just outside it, a thin band only (the bend already shows what lies
    // under it): at the dock's top over a bright window the rim catches that light, over the dark it stays dark.
    float2 rimAt = p - dir * d;
    float2 across = float2(-dir.y, dir.x) * 12 * U;
    float3 seen = Patch(rimAt + dir * 10 * U, across);
    float seenMax = max(max(seen.r, seen.g), seen.b);
    float3 bounce = lerp(1, seen / max(seenMax, 0.001), smoothstep(0.08, 0.5, seenMax));
    float near = 1 - smoothstep(0, bevel * 0.3, -d);

    glass *= 1 - edgeDark * 0.18 * Light;
    glass += seen * near * 0.28 * Mirror;
    glass += lerp(1, bounce, 0.5 * saturate(Mirror)) * (hair * (0.12 + lit * 0.75) + glow * (0.03 + lit * 0.10)) * Light;

    // outside the capsule nothing is bent or lit: the clip may lag the shape by a frame
    float3 color = lerp(plain, saturate(glass), saturate(0.5 - d));
    return float4(color * alpha, alpha);
}
