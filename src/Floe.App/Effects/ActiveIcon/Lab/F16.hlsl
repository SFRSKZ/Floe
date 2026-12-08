// F16 Cyberpunk 2077: Phantom Liberty, the Blackwall click. One shot of 0.8 s (AGE, driven by the click), read off the
// Blackwall Gateway kills: the hit tears the picture (rows jump sideways, red parts from blue), then the Blackwall burns
// the icon from the inside: F14's red lattice flares into a data fire that climbs its bars, white-hot where it is
// thickest, with whole cells blinking solid; red streaks climb off its top and sparks spit out and fall. The fire sinks
// to the foot, the icon is left charred with red data dashes flicking across it, and by 0.8 s it is back, untouched.
// Everything stays inside the icon and 7 DIP round it, and crisp: no glow. C1.x (Mode) is the click's seed.

#define SEED C1.x

static const float3 BwRed = float3(1.0, 0.0, 0.235);
static const float3 BwFire = float3(1.0, 0.27, 0.05);
static const float3 BwCore = float3(1.0, 0.88, 0.66);

float Mod(float x, float y) { return x - y * floor(x / y); }

float Seg(float2 p, float2 a, float2 b)
{
    float2 pa = p - a, ba = b - a;
    float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-4));
    return length(pa - ba * h);
}

float4 Shade(float2 uv, float2 p, float4 icon0)
{
    float t = AGE;
    if (t >= 0.8) return icon0;
    float s = SEED;
    float k = HALF / 24.0;
    float lim = HALF + 7.0;
    if (max(abs(p.x), abs(p.y)) > lim) return icon0;
    float done = 1.0 - smoothstep(0.66, 0.8, t);               // everything hands back to the icon by 0.8 s
    float frame = floor(t * 30.0);

    // the hit: rows jump sideways and red parts from blue, hard at first, then a few flickers
    float tear = (1.0 - smoothstep(0.0, 0.16, t)) + 0.6 * step(0.7, H21(float2(frame, s + 3.0))) * (1.0 - smoothstep(0.2, 0.55, t));
    float row = floor((p.y + 64.0) / (2.5 * k));
    float jump = (H21(float2(row, s + frame * 0.37)) - 0.5) * 9.0 * k * step(0.55, H21(float2(row + 0.5, s + 1.7 + frame))) * tear;
    float burn = smoothstep(0.03, 0.12, t) * (1.0 - smoothstep(0.42, 0.66, t));
    float ca = (2.2 * tear + 0.8 * burn) * k;
    float2 q = p + float2(jump, 0);
    float4 sr = ICON(ToUv(q + float2(ca, 0)));
    float4 sg = ICON(ToUv(q));
    float4 sb = ICON(ToUv(q - float2(ca, 0)));
    float4 icon = float4(sr.r, sg.g, sb.b, max(sg.a, max(sr.a, sb.a)));

    // F14's lattice flares into a data fire rising up its bars, a bar every 3 DIP
    float sp = 3.0 * k;
    float lx = Mod(p.x + 60.0, sp) - 0.5 * sp;
    float ci = floor((p.x + 60.0) / sp);
    float low = saturate(p.y / HALF * 0.5 + 0.5);              // 0 at the icon's top, 1 at its foot
    float f = Fbm(float2(ci * 0.41 + s, p.y / k * 0.11 + t * 9.0)) + 0.45 * low;
    float sink = smoothstep(0.38, 0.66, t);                    // the fire falls back to the foot
    float th = lerp(0.95, 0.5, smoothstep(0.03, 0.16, t)) + sink * (0.9 - 0.6 * low);
    float lit = smoothstep(th, th + 0.18, f);
    float hot = smoothstep(th + 0.22, th + 0.42, f);
    float bar = Band(lx, lerp(0.18, 1.5, lit) * k);
    // glitch cells: whole 3 DIP blocks blink solid red or white while it burns
    float2 cell = floor((p + 64.0) / (3.0 * k));
    float blk = step(0.9, H21(cell + float2(frame * 7.1, s))) * step(0.5, lit + 0.3);
    float3 blkC = lerp(BwRed, BwCore, step(0.6, H21(cell + s + 9.0)));

    // under the fire the icon chars, and comes back as the fire sinks
    float soot = burn * 0.78 + 0.22 * smoothstep(0.05, 0.2, t) * (1.0 - smoothstep(0.55, 0.78, t));
    float4 c = float4(icon.rgb * (1.0 - soot) + float3(0.10, 0.0, 0.02) * icon.a * soot, icon.a);
    float3 fire = lerp(lerp(BwRed, BwFire, lit), BwCore * 1.25, hot);
    float m = saturate(bar * (0.35 + 0.65 * lit)) * burn;
    c.rgb = lerp(c.rgb, fire * icon.a, m);
    c.rgb = lerp(c.rgb, blkC * icon.a, blk * burn);

    // red streaks climb off the fire, one bar wide, out past the icon's top
    float t0 = 0.06 + 0.2 * H11(ci * 5.3 + s);
    float y0 = HALF * (0.7 - 0.9 * H11(ci * 7.7 + s));
    float hd = y0 - (70.0 + 60.0 * H11(ci * 2.9 + s)) * k * max(t - t0, 0.0);
    float along = (p.y - hd) / ((8.0 + 14.0 * H11(ci * 3.1 + s)) * k);
    float streak = step(0.62, H11(ci * 1.37 + s)) * step(t0, t) * step(p.y, y0) * Band(lx, 0.5 * k) * step(0.0, along) * saturate(1.0 - along)
        * (1.0 - smoothstep(0.48, 0.7, t));

    // sparks spit out of the icon, mostly up and out, and fall; short hard tails along their flight
    float sparks = 0, young = 0;
    [unroll] for (int i = 0; i < 8; i++)
    {
        float fi = i + s * 13.0;
        float ts = t - (0.05 + 0.22 * H11(fi * 1.7));
        float2 dir = H22(float2(fi, 4.2)) - 0.5 + float2(0, -0.18);
        dir /= max(length(dir), 0.05);
        float2 o = (H22(float2(fi, 9.1)) - 0.5) * HALF;
        float2 vel = dir * (55.0 + 70.0 * H11(fi * 3.3)) * k;
        float2 g = float2(0, 110.0 * k);
        float2 at = o + vel * ts + 0.5 * g * ts * ts;
        float d = Seg(p, at, at - (vel + g * ts) * 0.03);
        float a = Band(d, 0.55 * k) * step(0.0, ts) * (1.0 - smoothstep(0.2, 0.34, ts));
        sparks = max(sparks, a);
        young = max(young, a * (1.0 - saturate(ts / 0.3)));
    }

    // the cinders: red data dashes flick across and slide out as the fire dies
    float dr = floor((p.y + 64.0) / (4.0 * k));
    float dk = H21(float2(dr, s + 5.0));
    float dx = (H21(float2(dr, s + 6.0)) - 0.5) * HALF * 1.4 + (dk < 0.5 ? -1.0 : 1.0) * smoothstep(0.35, 0.8, t) * 18.0 * k;
    float dl = (3.0 + 6.0 * H21(float2(dr, s + 7.0))) * k;
    float dy = Mod(p.y + 64.0, 4.0 * k) - 2.0 * k;
    float dash = Band(dy, 0.5 * k) * Fill(abs(p.x - dx) - dl * 0.5) * step(0.45, H21(float2(dr, s + 8.0)))
        * step(0.3, H21(float2(dr, frame + s))) * smoothstep(0.3, 0.42, t) * (1.0 - smoothstep(0.62, 0.78, t));

    c = Over(Lit(BwRed, dash * 0.95), c);
    c = Over(Lit(lerp(BwRed, BwCore, saturate(1.0 - along * 3.0)), streak), c);
    c = Over(Lit(lerp(BwFire, BwCore * 1.2, young), sparks), c);

    float room = smoothstep(0.0, 1.5, lim - max(abs(p.x), abs(p.y)));
    return lerp(icon0, c, done * room);
}
