// S01 Blade Runner, rain on a neon sign. A two-colour tube hugs the icon and one stretch of it keeps failing,
// slanted rain catches its light, beads of water bend the icon like lenses, and the puddle under the sign holds
// it again, rippling. Every event reads off one six-second loop, so the sheet of rain and the fault never jump.

#define CYCLE 6.0

float3 TubeColor(float y)
{
    return lerp(float3(1.0, 0.16, 0.52), float3(0.12, 0.86, 1.0), smoothstep(-5.0, 5.0, y));
}

// One sheet of rain: drops in slanted columns. Each column's speed is rounded to whole periods per loop, so the
// sheet runs on without a seam. Returns how lit the drop at p is.
float RainLayer(float2 p, float spacing, float speed, float len, float w, float seed, float u)
{
    float2 q = float2(p.x + p.y * 0.30, p.y);
    float col = floor(q.x / spacing);
    float r = H11(col * 7.31 + seed);
    float r2 = H11(col * 3.17 + seed * 1.7);
    float x = (frac(q.x / spacing) - 0.5) * spacing - (r2 - 0.5) * spacing * 0.55;
    float period = 24.0 + r * 30.0;
    float travel = period * max(1.0, floor(speed * CYCLE / period + 0.5));
    float s = frac((u * travel + r * 97.0 - q.y) / period) * period;
    float body = step(s, len) * (1.0 - s / len);
    return Band(x, w) * body * step(0.32, r2);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float u = frac(t / CYCLE);          // the loop's clock: every event below is periodic in it
    float h = HALF;
    float d = Dist(uv);
    float a = atan2(p.y, p.x);

    // ---- the tube: two colours, thicker and nearer at the bottom; one stretch stutters, dies at half past the
    // loop, strikes once more and settles, so the failure has a head, a body and a decaying tail
    float deadWin = smoothstep(0.40, 0.44, u) * (1.0 - smoothstep(0.54, 0.58, u));
    float preWin = smoothstep(0.33, 0.40, u) * (1.0 - smoothstep(0.40, 0.44, u));
    float postWin = smoothstep(0.58, 0.61, u) * (1.0 - smoothstep(0.70, 0.82, u));
    float stut = step(0.45, H11(floor(t * 17.0)));
    float patch = smoothstep(0.11, 0.02, abs(Ang(a + 0.85)));
    float dead = patch * (deadWin * (1.0 - stut * 0.5) + preWin * stut * 0.6 + postWin * (0.35 + 0.45 * stut));
    float power = (1.0 - dead * 0.95) * (0.94 + 0.06 * H11(floor(t * 37.0)));
    float3 tint = TubeColor(p.y);
    float tb = d - 3.0;
    float w = 0.55 + 0.12 * saturate(p.y / h);
    float tube = Band(tb, w);
    float hot = Band(tb, w * 0.34);
    float halo = Glow(tb, 1.15) * 0.42 + Glow(tb, 2.7) * 0.13;
    float outside = smoothstep(0.3, 1.4, d);
    float3 neonRgb = (tint * (tube * 1.3 + halo) + hot * 0.9) * power * outside;
    float neonA = saturate(tube * 0.95 + halo) * power * outside;
    // the tube throws its colour onto the edge of the icon it stands on
    float spill = Glow(d + 2.0, 3.4) * power;

    // ---- the puddle: the sign again, compressed, streaked and rippling, and the tube's own arc in it
    float4 back = float4(0, 0, 0, 0);
    float below = p.y - h - 0.5 * sin(p.x * 0.4 + 1.3);      // the water line is not ruled
    if (below > 0.0)
    {
        float fall = saturate(1.0 - below / 16.0) * smoothstep(0.0, 0.8, below);
        // the reflection wobbles at 4 and 2 turns a loop, so the puddle never jumps at the seam
        float wob = sin(below * 1.9 - u * 25.13) * 0.5 + sin(below * 4.3 + p.x * 0.55 + u * 12.57) * 0.2;
        float2 mp = float2(p.x + wob * (0.25 + 0.45 * saturate(below / 9.0)), h - below * 0.92);
        float2 muv = ToUv(mp);
        float4 mirror = ICON(muv);
        // the water shines in streaks, not as a mirror
        float streak = 0.35 + 0.65 * step(0.42, frac(mp.y * 1.15 + H11(floor(p.x * 0.9)) * 5.0));
        back = float4(mirror.rgb * 0.55, mirror.a * 0.55) * (fall * fall * streak);
        // the tube is the brightest thing on the wet ground: its arc, and a pool of its colour at the base
        float mt = Glow(Dist(muv) - 3.0, 1.1) * power;
        back = Add(back, TubeColor(mp.y) * (mt * 1.1 + 0.10) * fall, (mt + 0.06) * fall * 0.6);
        // drops breaking the surface: small rings spreading from two places on the beat
        float rip = 0.0;
        [unroll] for (int i = 0; i < 2; i++)
        {
            float ph = frac(u * 2.0 + 0.5 * i + 0.17);
            float2 rc = float2(-8.0 + 17.0 * i, h + 2.0);
            float rr = length(float2((p.x - rc.x) * 0.72, p.y - rc.y));
            rip += Band(rr - ph * 6.0, 0.4) * (1.0 - ph) * (1.0 - ph);
        }
        back = Add(back, TubeColor(p.y) * rip * 0.45 * power * fall, rip * 0.3 * power * fall);
    }

    // ---- water on the glass: beads that bend the icon like lenses, a dark rim, a sky glint, the tube's colour
    float4 body = icon;
    float2 cell = floor(p / 7.0);
    float2 rnd = H22(cell + 11.0);
    // beads creep down the glass instead of jumping: a slow sway, periodic so nothing ever pops
    float creep = step(0.78, H21(cell + 5.0)) * (0.5 + 0.5 * sin(TAU * u + rnd.x * TAU)) * 2.4;
    float2 c = (cell + 0.25 + rnd * 0.5) * 7.0 + float2(0, creep);
    float rad = 1.0 + 1.0 * H21(cell + 2.0);
    float2 l = (p - c) / rad;
    float ll = length(l);
    if (ll < 1.0 && rnd.y > 0.45 && ICON(ToUv(c)).a > 0.55)
    {
        float4 bent = ICON(ToUv(c + l * rad * 0.8));
        float rim = smoothstep(0.62, 1.0, ll);
        float3 rgb = lerp(bent.rgb * 1.05, bent.rgb * 0.55, rim * 0.8);
        rgb += Fill(length(l - float2(-0.40, -0.44)) - 0.24) * 0.75;
        rgb += Fill(length(l - float2(0.30, 0.48)) - 0.18) * tint * 0.65;
        body = lerp(body, float4(rgb, max(bent.a, body.a)), 1.0 - smoothstep(0.94, 1.0, ll));
    }

    // ---- rain: a thin far sheet behind the icon's plane and a sparser near one that crosses in front of it
    float near = RainLayer(p, 3.4, 66.0, 10.0, 0.30, 1.0, u);
    float far = RainLayer(p + 1.7, 2.6, 40.0, 6.0, 0.15, 9.0, u) * 0.5;
    float lit = Glow(max(d - 3.0, 0.0), 3.2) * power;
    float3 rainRgb = lerp(float3(0.58, 0.66, 0.82), tint * 1.3 + 0.35, lit);
    float rain = (near + far) * (0.5 + 0.5 * lit) * lerp(1.0, 0.4, icon.a);

    float4 c0 = Over(body, back);
    c0 = Add(c0, tint * spill * 0.30, spill * 0.26);
    c0 = Add(c0, neonRgb, neonA);
    c0 = Add(c0, rainRgb * rain, rain * 0.7);
    return lerp(icon, c0, Room(p));
}
