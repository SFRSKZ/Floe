// S07 Arrival, the logogram. A ring of ink round the icon is written in one stroke, thick and thin by turns as
// the brush presses and lifts, bowing outward where tendrils leave it, with fine splatter; it holds, then breaks
// into smoke threads and drifts off, and a new one, different, is already welling up. One six-second loop:
// the pen lands, writes, the ink holds, dissolves, and the next drop of ink grows before the loop turns over.

#define CYCLE 6.0

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float u = frac(t / CYCLE);
    float k = floor(t / CYCLE);
    float ct = u * CYCLE;                       // seconds into this logogram
    float d = Dist(uv);

    // the ink hangs on its own plane and sways a little: a parallax against the icon behind it
    float sway = sin(TAU * u) * 0.5;
    float2 q = p - float2(sway * 0.9, sway * 0.3);
    float rho = length(q);
    float a = atan2(q.y, q.x);
    float2 cir = float2(cos(a), sin(a));
    float2 seed = float2(k * 3.1, k * 1.7);

    // ---- the shape: a circle the brush never quite keeps, weight from three press knots and the paper grain
    float R = HALF + 8.0;
    float press = pow(0.5 + 0.5 * cos(3.0 * a + H11(k * 4.3) * TAU), 3.0);
    float grain = VNoise(cir * 2.6 + seed);
    float w = 0.35 + 2.2 * press + 1.1 * grain * grain;
    float wander = 0.8 * sin(2.0 * a + H11(k * 2.7) * TAU) + 0.45 * sin(3.0 * a + 1.7);

    // ---- one stroke: the pen starts at `begin`, runs a turn and a little over, and finishes curling inward
    float begin = H11(k * 9.1) * TAU;
    float along = frac((a - begin) / TAU);
    float e = saturate((ct - 0.12) / 1.95);
    float sweep = 1.02 * e * e * (3.0 - 2.0 * e);     // slow off the mark, quick through, slow into the close
    float curl = smoothstep(0.90, 1.02, along);       // the tail never closes the ring: it turns in

    // ---- tendrils: the stroke bends out where the brush swings round, and two thin hairs reach off it, each
    // ending in a drop of ink
    float reach = 0.0;
    float hair = 0.0;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float ai = begin + (0.28 + 0.44 * i + 0.12 * H11(k * 5.0 + i)) * TAU;
        float da = Ang(a - ai);
        float born = saturate((sweep - frac((ai - begin) / TAU)) * 9.0);
        float len = 5.5 + 3.0 * H11(k * 3.0 + i);
        reach = max(reach, exp(-da * da / 0.004) * born * (2.5 + 1.5 * H11(k * 3.0 + i)));
        // the hair: a ray running out of the stroke, thinning to a point; its tip holds a drop
        float away = rho - R;
        float wd = 0.45 * saturate(1.0 - away / len) + 0.16;
        float2 tip = (R + len) * float2(cos(ai), sin(ai));
        float r = length(q - tip);
        hair = max(hair, Fill(abs(da) * rho - wd) * saturate(away / 0.8) * step(away, len) * born);
        hair = max(hair, (Fill(r - 0.45) + 0.4 * Glow(r, 1.0)) * born);
    }

    float off = rho - R - wander + 5.5 * curl - reach;
    float taper = 0.5 * max(0.0, rho - R - 0.6);
    // the brush lifts at both ends of the stroke: it starts and finishes with a point
    float lift = max(smoothstep(0.05, 0.0, along), smoothstep(0.05, 0.0, sweep - along));
    float wq = max((w - taper) * (1.0 - 0.7 * lift), 0.35);
    float body = wq - abs(off);
    // dry brush: the edge of the stroke is ragged, not a stencil
    body += (VNoise(q * 1.7 + seed * 2.3) - 0.5) * 0.55;

    // ---- the ink holds, then dissolves: from 3.6 s it thins, tears and fades, lifting off as smoke
    float dis = smoothstep(3.6, 4.95, ct);
    float puff = 4.0 * dis * (1.0 - dis);
    float2 sq = q * (1.0 - 0.05 * dis);
    float air = VNoise(sq * 0.35 + float2(0.0, ct * 0.5) + seed);
    float keep = (1.0 - dis) * (1.0 - puff * smoothstep(0.48, 0.86, air));
    float ink = smoothstep(-AA, AA, body - 0.6 * dis) * smoothstep(0.0, 0.02, sweep - along) * keep;

    // ---- wet ink, matte: it has thickness, so one side of the stroke is turned from the light
    float lam = saturate(0.78 + 0.30 * (off / wq) * dot(cir, float2(-0.55, -0.83)));
    float3 inkRgb = lerp(float3(0.62, 0.63, 0.62), float3(0.94, 0.93, 0.88), lam);

    // splatter: fine drops thrown off the brush, gone with the ink
    float2 sc = floor(q / 1.7);
    float2 sr = H22(sc + seed);
    float splat = Fill(length(q - (sc + sr) * 1.7) - 0.35 * sr.y) * step(0.9, H21(sc + seed * 2.0));
    splat *= Glow(rho - R, 6.0) * smoothstep(0.05, 0.6, sweep) * keep;
    float alpha = saturate(ink + splat * 0.85 + hair * keep);

    // ---- smoke: long isolines of the drifting field, curling off the ring only while the ink leaves
    float smoke = Band(frac(air * 2.0) - 0.5, 0.05) * Glow(rho - R, 3.0) * 0.4 * puff * smoothstep(0.0, 0.1, sweep);

    // ---- the brush head: a wet bright point that leads the stroke
    float active = step(0.003, sweep) * step(sweep, 1.0);
    float tipA = begin + sweep * TAU;
    float glint = Glow(length(q - (R + 1.0) * float2(cos(tipA), sin(tipA))), 1.5) * active;

    // ---- the next logogram is already welling up: a drop of ink that grows as this one leaves
    float pre = smoothstep(4.95, 5.95, ct);
    float nA = H11((k + 1.0) * 9.1) * TAU;
    float rd = length(q - (R + 0.5) * float2(cos(nA), sin(nA)));
    float dab = (Fill(rd - (0.4 + 1.2 * pre)) + 0.5 * Glow(rd, 1.5) * pre) * pre;

    float4 inkLayer = Lit(inkRgb, saturate(alpha + dab));
    inkLayer += Lit(float3(0.86, 0.86, 0.83), smoke);
    float4 c = Over(icon, inkLayer);                // the ink hangs behind the icon, which stays readable
    c = Add(c, float3(1.0, 0.99, 0.95) * glint, glint * 0.75);
    return lerp(icon, c, Room(p));
}
