// F01 The Lord of the Rings, the One Ring, with the real ring's shape (measured from ring_lotr_12mm6.stl:
// inner radius 6.3 mm, outer 8.29, band 4.64 mm wide, both faces domed: an elliptical section, 2.0 x 4.64 mm).
// Ray-marched per pixel, so as it tumbles slowly round the icon its inner face shows too; the near half crosses
// over the icon, the far half goes behind. Deep 22-carat gold, mirror-polished, reflecting a soft warm room;
// the ring verse in Tengwar (Alcarin Tengwar, baked by RingScript) cut round the outside and the inside. Every
// few seconds the ring warms and the letters glow up from inside the metal, slowly, and fade the same way.

// the measured ring scaled to the icon: outer radius 32.5 DIP
#define K (32.5 / 8.29)
#define RC (7.295 * K)
#define RA (0.995 * K)
#define RB (2.321 * K)
#define HEAT_PERIOD 9.0
// RingScript: 2048 x 160, a row of 80 px a face
#define ROW_SHARE (80.0 / 2048.0)

// the inscription's coverage at a point of the band: u round the ring (0..1), z across it in DIP, w the
// filter half-width in DIP; four taps on a tilted square so a letter's strokes keep their edge at dock size
float Ink(float u, float z, float rowDip, float row, float uPerDip, float w)
{
    float s = 0.0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float2 o = float2(k == 0 || k == 3 ? -0.5 : 0.5, k < 2 ? -0.5 : 0.5) * w;
        o = float2(o.x * 0.92 - o.y * 0.38, o.x * 0.38 + o.y * 0.92);
        float v = (z + o.y) / rowDip + 0.5;
        float inside = step(0.0, v) * step(v, 1.0);
        s += SCRIPT(float2(frac(u + o.x * uPerDip), (saturate(v) + row) * 0.5)) * inside;
    }
    return s * 0.25;
}

float3 Room3(float3 n)
{
    // reflect the view in the normal and look up a dark room with a few strong lights: polished metal is all
    // contrast, near-black reflections beside bright ones, and round a ring they run as streaks along the band
    float3 r = reflect(float3(0, 0, -1), n);
    float up = -r.y;
    float side = r.x;
    // warm walls: never black, so the gold stays gold in its darkest reflections
    float env = 0.16 + 0.22 * smoothstep(-0.35, 0.3, up);
    // a bright ceiling with a crisp edge
    env += 0.95 * smoothstep(0.26, 0.4, up);
    // a lit horizon line: the bright stripe round the middle of the band
    env += 0.85 * Glow(up - 0.04, 0.055);
    // a faint lit table far below
    env += 0.3 * Glow(up + 0.58, 0.1);
    // two tall windows, one each side, narrow and sharp-edged
    env += 1.2 * smoothstep(0.11, 0.05, abs(side - 0.62)) * smoothstep(0.55, 0.4, abs(up - 0.12));
    env += 0.65 * smoothstep(0.09, 0.04, abs(side + 0.58)) * smoothstep(0.5, 0.36, abs(up - 0.2));
    // deep 22 carat: red-brown in the dark reflections, rich gold in the lit ones, pale only at the brightest
    float3 gold = lerp(float3(0.62, 0.3, 0.07), float3(1.0, 0.72, 0.3), saturate(env));
    gold = lerp(gold, float3(1.0, 0.93, 0.72), saturate(env - 1.0));
    return gold * min(env, 1.25);
}

// distance to the ring in its own frame (l.xy in its plane, l.z along its axis)
float RingSdf(float3 l)
{
    // the ellipse's level set divided by its gradient: a true distance near the surface on the narrow and the
    // wide sides alike, so the anti-aliased edge is as soft all round the silhouette
    float2 q = float2(length(l.xy) - RC, l.z);
    float e = length(q / float2(RA, RB));
    float grad = length(q / float2(RA * RA, RB * RB)) / max(e, 1e-3);
    return (e - 1.0) / max(grad, 1e-3);
}

// the ring's closest approach to the ray between t0 - 3 and t0 + 3 (golden-section search): the march's steps
// skip past it on a grazing pass, and the silhouette's fade needs the true distance to be smooth
float Closest(float2 p, float3 u, float3 v, float3 w, float z0, float t0, float tMax, float d0, inout float bestT)
{
    float best = d0;
    float lo = max(0.0, t0 - 3.0);
    float hi = min(tMax, t0 + 3.0);
    [loop] for (int j = 0; j < 9; j++)
    {
        float m1 = lerp(lo, hi, 0.382);
        float m2 = lerp(lo, hi, 0.618);
        float3 P1 = float3(p, z0 - m1);
        float3 P2 = float3(p, z0 - m2);
        float d1 = RingSdf(float3(dot(P1, u), dot(P1, v), dot(P1, w)));
        float d2 = RingSdf(float3(dot(P2, u), dot(P2, v), dot(P2, w)));
        if (d1 < d2) hi = m2; else lo = m1;
        if (min(d1, d2) < best) { best = min(d1, d2); bestT = d1 < d2 ? m1 : m2; }
    }
    return best;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float incl = 1.05 + 0.25 * sin(t * 0.29);
    float node = 0.35 * sin(t * 0.21) + 0.15;
    float3 u, v;
    Basis(incl, node, u, v);
    float3 w = cross(u, v);

    // march straight into the screen from in front of everything
    float z0 = 42.0;
    float tt = 0.0;
    float best = 1e3;
    float bestT = 0.0;
    float hit = 0.0;
    // the closest pass by the near half, for a ray that goes on to hit the far half behind the icon
    float nearBest = 1e3;
    float nearT = 0.0;
    [loop] for (int i = 0; i < 44; i++)
    {
        float3 P = float3(p, z0 - tt);
        float3 l = float3(dot(P, u), dot(P, v), dot(P, w));
        float dd = RingSdf(l);
        if (dd < best) { best = dd; bestT = tt; }
        if (P.z > 0.0 && dd < nearBest) { nearBest = dd; nearT = tt; }
        if (dd < 0.02) { hit = 1.0; break; }
        tt += max(dd * 0.85, 0.08);
        if (tt > 2.0 * z0) break;
    }
    if (hit < 0.5 && best < 3.0) best = Closest(p, u, v, w, z0, bestT, 2.0 * z0, best, bestT);
    // a ray that hits is covered; one that passes close fades out over two device pixels of true distance
    float cover = max(hit, 1.0 - smoothstep(0.0, 1.6 * AA, max(best, 0.0)));
    // a hit on the far half just past the near half's edge: that edge still needs its fade over the icon
    float nearEdge = 0.0;
    if (hit > 0.5 && z0 - bestT <= 0.0 && nearBest < 3.0)
    {
        float unused = nearT;
        nearEdge = 1.0 - smoothstep(0.0, 1.6 * AA, max(Closest(p, u, v, w, z0, nearT, z0, nearBest, unused), 0.0));
    }

    float3 P = float3(p, z0 - bestT);
    float3 l = float3(dot(P, u), dot(P, v), dot(P, w));
    float rr = length(l.xy);
    float2 radial = l.xy / max(rr, 1e-3);
    float2 q = float2(rr - RC, l.z);
    float2 g = q / (float2(RA, RB) * float2(RA, RB));
    float3 nl = normalize(float3(radial * g.x, g.y));
    float3 n = normalize(nl.x * u + nl.y * v + nl.z * w);
    float outer = step(0.0, q.x);

    float3 rgb = Room3(n);
    // a tight hot highlight: the mark of a polished surface
    rgb += float3(1.0, 0.93, 0.78) * pow(saturate(dot(n, normalize(float3(-0.35, -0.7, 0.6)))), 140.0) * 1.6;
    // the inside of the band sees less of the room
    rgb *= lerp(0.72, 1.0, outer);
    // a thin dark contour where the band turns away: the edge stays crisp against the icon
    rgb *= lerp(0.42, 1.0, smoothstep(0.0, 0.5, abs(n.z)));

    // the inscription: the verse's first half round the outside, the second round the inside, each read the
    // right way from where it is seen; the ring turns slowly about its axis
    float th = atan2(l.y, l.x) + t * 0.25;
    float along = frac(th / TAU);
    along = lerp(along, 1.0 - along, outer);
    float rowDip = TAU * rr * ROW_SHARE;
    float uPerDip = 1.0 / (TAU * rr);
    float z = -l.z;
    // a low threshold over a wider filter thickens the strokes a little, so the letters still read at dock size
    float core = smoothstep(0.12, 0.5, Ink(along, z, rowDip, 1.0 - outer, uPerDip, 0.45));
    float halo = Ink(along, z, rowDip, 1.0 - outer, uPerDip, 0.9);

    // the heat rises over two seconds, holds, and sinks as slowly; the glow breathes a little along the band
    float ht = frac(t / HEAT_PERIOD) * HEAT_PERIOD;
    float heat = smoothstep(0.4, 2.6, ht) * (1.0 - smoothstep(4.4, 6.8, ht));
    float breathe = 0.78 + 0.22 * VNoise(float2(along * 18.0, t * 0.8));
    float e = heat * breathe;
    // from deep red inside the metal, through orange, to pale gold at the hottest
    float3 fire = lerp(float3(0.42, 0.03, 0.0), float3(1.0, 0.3, 0.04), saturate(e * 1.7));
    fire = lerp(fire, float3(1.0, 0.8, 0.42), saturate(e * 1.7 - 0.85));

    // cut into the gold when cool; as it warms the cut darkens and the light comes up through it
    rgb *= 1.0 - core * lerp(0.42, 0.6, heat);
    rgb *= 1.0 - 0.2 * heat;
    rgb += fire * (core * 1.5 + halo * 0.22) * e;
    float4 ring = float4(rgb * cover, cover);

    float front = step(0.0, P.z);
    float4 c = Over(icon, ring * (1.0 - front));
    c = Over(ring * front, c);
    // the near half's grazed edge over whatever lies behind: its dark contour, faded by true distance
    c = Over(float4(float3(0.3, 0.14, 0.03) * nearEdge, nearEdge), c);
    return lerp(icon, c, Room(p));
}
