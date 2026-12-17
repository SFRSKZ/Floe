// S02 Tron: Legacy, the identity disc. The icon sits on its own identity disc: a dark plate behind it, a razor
// rim of white-cyan light, and inside the rim a segmented track. Two charges run the rim opposite each other, half a
// turn per six-second loop, and every track segment they pass flares white and settles back to a low cyan hum, so the
// disc looks powered, never spinning. The icon stands in front of the disc; only the lens glint at a charge's head is
// drawn over everything, and it hides when the head runs behind the icon. When the icon becomes active a laser draws
// the rim from the top round both sides in 0.6 s and the disc lights from it.

static const float3 TrCyan = float3(0.30, 0.90, 1.00);
static const float3 TrIce = float3(0.80, 0.98, 1.00);
static const float LOOP = 6.0;
static const float RIM = 31.6;     // the lit rim
static const float TRACK = 29.2;   // the segmented track inside it
static const float BODY = 33.0;    // the dark plate's edge
// the disc follows the icon's own outline: these are distances out from its silhouette (a circle icon gives the
// radii above), so a square or wide icon gets a rounded square or wide disc and no corner pokes out of the rim
static const float RIMD = 4.6;
static const float TRACKD = 2.3;
static const float BODYD = 6.2;
static const float SEGS = 16.0;

float Wrap(float x, float y) { return x - y * floor(x / y); }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float room = Room(p);
    float r = length(p);
    float d = Dist(uv);                             // distance out from the icon silhouette
    float a = atan2(p.y, p.x);                      // y down: increasing a runs clockwise, -PI/2 is the top
    float ph = frac(Time / LOOP);

    // the lock-in: a laser draws the rim from the top round both sides, then the disc lights
    float k = saturate(AGE / 0.6);
    k = 1.0 - (1.0 - k) * (1.0 - k);
    float fromTop = abs(Ang(a + 0.5 * PI));        // 0 at the top, PI at the bottom
    float drawn = Fill(fromTop * RIM - k * PI * RIM - 0.5);
    float lit = smoothstep(0.35, 1.0, AGE / 0.6);   // the plate and track follow the laser
    float flash = Glow(AGE - 0.62, 0.16);          // the ring closing at the bottom
    float tip = (1.0 - step(1.0, AGE / 0.6)) * Glow(fromTop * RIM - k * PI * RIM, 1.4) * Glow(d - RIMD, 1.4);

    // the two charges: half a turn per loop each, opposite, so the loop closes on itself
    float head = -0.5 * PI + ph * PI;
    float s = Wrap(a - head + 0.5 * PI, PI) - 0.5 * PI;   // signed angle to the nearer head, + is ahead of it
    float along = s * RIM;
    float behind = Wrap(head - a, PI);                     // angle the head has run since it passed here
    float tail = (s <= 0.0 ? exp(along / 22.0) : Glow(along, 1.2));
    float hot = Glow(along, 1.6);

    // the dark plate of the disc
    float body = Fill(d - BODYD) * 0.46 * lit;
    float4 c = float4(0, 0, 0, body);

    // the segmented track: sixteen arcs with hard gaps, each flares as a charge passes and settles back over ~1 s
    float pitch = TAU / SEGS;
    float ta = Wrap(a + PI, TAU);
    float seg = floor(ta / pitch);
    float inSeg = (frac(ta / pitch) - 0.5) * pitch * TRACK;   // DIP from the segment's middle along the arc
    float segMid = (seg + 0.5) * pitch - PI;
    float since = Wrap(head - segMid, PI) / PI * LOOP;        // seconds since a head passed this segment's middle
    float charge = exp(-since / 1.1);
    float segShape = Band(inSeg, 0.5 * pitch * TRACK - 1.1) * Band(d - TRACKD, 0.75);
    float segI = segShape * (0.16 + 1.0 * charge) * lit;
    float3 segCol = lerp(TrCyan, TrIce, saturate(charge * 1.6));
    c = Add(c, segCol * segI, segI * 0.85);
    float segHalo = Glow(d - TRACKD, 1.8) * (0.03 + 0.3 * charge) * lit;
    c = Add(c, TrCyan * segHalo, segHalo * 0.3);

    // the rim: a white core hairline and a tight cyan halo, brighter in the charges' wake
    float hum = 0.92 + 0.08 * cos(ph * TAU * 2.0);
    float rimLine = Band(d - RIMD, 0.34) * drawn;
    float rimHalo = Glow(d - RIMD, 2.2) * drawn;
    float rimI = (0.42 + 0.85 * tail) * hum + 1.2 * flash;
    c = Add(c, lerp(TrCyan, TrIce, saturate(0.45 + 0.6 * tail)) * rimLine * rimI, rimLine * 0.9);
    c = Add(c, TrCyan * rimHalo * (0.14 + 0.55 * tail + 0.6 * flash) * hum, rimHalo * 0.25);
    c = Add(c, TrIce * hot * Glow(d - RIMD, 1.0) * 0.9 * lit, hot * Glow(d - RIMD, 1.0) * 0.6 * lit);
    c = Add(c, TrIce * tip * 1.6, tip);
    c *= room;

    // the icon stands in front of its disc
    c = Over(icon, c);

    // the lens glint at each head: a thin anamorphic streak and a small bloom, drawn over all, hidden behind the icon
    for (int i = 0; i < 2; i++)
    {
        float h = head + PI * i;
        // the point of the rim at this angle: walk out along the ray until the outline distance matches
        float2 dir = float2(cos(h), sin(h));
        float tt = HALF;
        [unroll] for (int j = 0; j < 4; j++) tt += RIMD - DistP(dir * tt);
        float2 hp = dir * tt;
        float occl = 1.0 - smoothstep(0.1, 0.6, ICON(ToUv(hp)).a);
        float2 q = p - hp;
        // the glint flares as the head crosses the top or the bottom and keeps to the disc at the sides
        float flare = pow(abs(sin(h)), 4.0);
        float streak = Glow(q.y, 0.4) * Glow(q.x, 6.5) * flare;
        float bloom = Glow(length(q), 1.7) * (0.5 + 0.5 * flare);
        float g = (streak * 0.85 + bloom * 0.55) * occl * lit * room;
        c = Add(c, lerp(TrCyan, TrIce, 0.6) * g, g * 0.5);
    }
    return c;
}
