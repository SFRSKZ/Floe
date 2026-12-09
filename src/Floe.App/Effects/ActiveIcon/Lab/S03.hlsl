// S03 Interstellar, Gargantua. A thin accretion disk seen almost edge-on crosses in front of the icon's lower
// third: its near half runs over the icon, its far half goes behind it. The far side of the disk, bent over the
// hole, shows as a hot arc riding above the icon's top edge, thick over the middle and thinning down the sides,
// with a hairline photon ring in the dark gap between the two. Inner gas turns faster and burns whiter, the side
// coming toward us is brighter (Doppler), one hot knot runs round the disk and the ring breathes: over six
// seconds the knot comes round the front, the ring swells and falls back, and it starts again.

#define RIN 7.0
#define ROUT 31.5
#define TILT 0.19
#define YSHIFT 6.0
#define LOOP 6.0

float3 Heat(float x)
{
    float3 c = lerp(float3(0.48, 0.09, 0.015), float3(1.0, 0.46, 0.1), saturate(x * 1.7));
    c = lerp(c, float3(1.0, 0.83, 0.5), saturate(x * 1.7 - 0.65));
    return lerp(c, float3(1.0, 0.97, 0.93), saturate(x * 2.1 - 1.45));
}

// the gas pattern at radius fraction rr and angle phi; the spin only uses t, so it never jumps
float Gas(float phi, float rr, float t)
{
    float spin = t * (0.62 / (0.3 + rr));
    float n = Fbm(float2((phi + spin) * 2.4, rr * 4.2));
    float fil = VNoise(float2((phi + spin) * 9.0, rr * 19.0));
    float gaps = 0.6 + 0.4 * step(0.22, abs(frac(rr * 6.0 + n * 0.6) - 0.5) * 2.0);
    return saturate((n * 1.6 - 0.2) * (0.7 + 0.6 * fil)) * gaps;
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float ph = t * TAU / LOOP;   // one turn per loop: every periodic term below lands on itself
    float d = Dist(uv);
    float birth = smoothstep(0.0, 0.7, AGE);

    // ------------------------------------------------------------ the disk in its own plane
    float2 q = float2(p.x, (p.y - YSHIFT) / TILT);
    float r = length(q);
    float rr = (r - RIN) / (ROUT - RIN);
    float phi = atan2(-q.x, q.y);
    float inDisk = smoothstep(-0.04, 0.05, rr) * (1.0 - smoothstep(0.88, 1.0, rr));
    float gas = Gas(phi, rr, t);
    // the hot knot the eye can follow: it runs round the disk once a loop
    float knot = Glow(Ang(phi + ph - 0.9), 0.5);
    // Doppler: the side coming toward us burns white, the receding side stays deep amber
    float dop = 0.42 + 1.1 * saturate(0.5 + 0.5 * sin(phi));
    float heat = saturate(gas * (1.0 + knot) * dop * (1.35 - rr * 0.8));
    float3 diskRgb = Heat(heat) * (0.3 + heat * 1.6);
    // the inner rim is the hottest gas of all, with a crisp lip on the ring's inside edge
    float lip = (1.0 - smoothstep(0.0, 0.06, abs(rr))) * 0.85;
    diskRgb += Heat(1.0) * lip;
    float diskA = saturate(0.1 + heat * 1.5 + lip * 0.6) * inDisk;
    float4 disk = float4(diskRgb * inDisk, diskA);
    // the near half crosses in front of the icon, the far half goes behind it
    float front = step(YSHIFT, p.y);

    // ------------------------------------------------------------ the bent far side over the top
    float top = -p.y / HALF;
    float gate = smoothstep(0.05, 0.72, top);
    float width = lerp(1.3, 5.0, saturate(top) * saturate(top));
    float arcBand = smoothstep(0.9, 1.7, d) * (1.0 - smoothstep(width, width + 1.0, d)) * gate;
    // a soft halo on the arc's outer side, so the band reads as light and not as a drawn outline
    float halo = smoothstep(0.9, 1.7, d) * (1.0 - smoothstep(width, width + 5.0, d)) * gate;
    float aa = atan2(-p.x, -p.y);
    float arcGas = Gas(aa, 0.1 + 0.55 * saturate((d - 0.9) / 4.2), t);
    float arcDop = 0.45 + 0.85 * saturate(0.5 + 0.5 * sin(aa));
    float arcHeat = saturate(arcGas * arcDop * (0.5 + 0.6 * saturate(top)));
    float3 arcRgb = Heat(arcHeat) * (0.35 + arcHeat * 1.1) * arcBand + Heat(arcHeat) * 0.12 * arcHeat * halo;
    float arcA = saturate(0.16 + arcHeat * 1.4) * arcBand + 0.12 * arcHeat * halo;

    // the photon ring: a hairline in the dark gap between the arc and the icon's edge, breathing once a loop
    float ring = Band(d - 0.42, 0.14) * (0.72 + 0.3 * cos(ph));

    // a few lensed stars behind it all, crisp, drifting a touch so the hole feels near
    float2 sp = p - float2(0.25 * t, 0.0);
    float2 sc = floor(sp / 5.0);
    float2 sr = H22(sc + 3.0);
    float star = Star(sp - (sc + sr) * 5.0, 0.9) * step(0.84, H21(sc)) * smoothstep(5.0, 9.0, d)
               * saturate(0.45 + 0.55 * sin(ph * 2.0 + sr.x * 9.0));

    float4 c = float4(float3(0.86, 0.88, 1.0) * star * 0.55, star * 0.55);
    c = Over(disk * (1.0 - front) * birth, c);
    c = Over(float4(arcRgb, arcA) * birth, c);
    c = Over(icon, c);
    c = Add(c, float3(1.0, 0.94, 0.86) * ring, ring * 0.85 * smoothstep(-0.3, 0.35, d) * birth);
    // light from the arc spilling onto the icon's top edge (the falloff masks the light itself, not just its alpha)
    float spill = Glow(d - 0.35, 2.2) * 0.5 * arcHeat * gate;
    c = Add(c, float3(1.0, 0.72, 0.4) * spill * birth, spill * 0.55 * birth);
    c = Over(disk * front * birth, c);
    return lerp(icon, c, Room(p));
}
