// S02 Tron, light cycles. Two cycles chase round the icon on a lane just outside its silhouette: the cyan one
// makes a lap in the six-second loop, the amber one two, so they pass three times, two seconds apart, and the
// loop closes on itself. Each drags a light wall that leaps up behind the head, carries a bright top rail and
// ribs scanning through its body, and dies into square pixels at the tail. The back half of the wall is drawn
// behind the icon and the front half in front, so the chase reads as a ring round it. Floor grid and rings light
// only where the light falls, each head throws a pool of light onto the lane, and each pass bursts into sparks.

#define LANE 4.2
#define WALL 5.2
#define SPARK_R 31.0

float4 Cycle(float2 p, float d0, float a, float head, float dir, float trail, float3 col, float t)
{
    // how far behind its head this pixel's angle is, along the way the cycle came
    float behind = Ang((head - a) * dir);
    behind = behind < -0.06 ? behind + TAU : behind;
    float age = saturate(behind / trail);
    float on = step(-0.06, behind) * step(behind, trail);

    // the wall: the lane line lifted up on screen, full height just behind the head, thinning as it dies
    float hgt = WALL * smoothstep(0.0, 0.3, behind) * (1.0 - 0.45 * smoothstep(0.45, 1.0, age));
    float d1 = DistP(p + float2(0.0, hgt));
    float base = Band(d0 - LANE, 0.42);
    float top = Band(d1 - LANE, 0.5);
    float inside = step((d0 - LANE) * (d1 - LANE), 0.0);
    float rise = saturate((d0 - LANE) / (d0 - d1 + 1e-3));
    float ribs = Band(Ang(a * 12.0), 0.2) * 0.3;
    float scan = 0.55 + 0.45 * step(0.5, frac(rise * 2.5 + t * 1.4));
    float body = (inside * (0.34 + 0.5 * rise * rise) * scan + ribs * inside) * (1.0 - age * 0.4);

    // the tail breaks into square pixels that wink out
    float2 cell = floor(p);
    float n = H21(cell + floor(t * 6.0) * 0.31);
    float crumble = step(n, 1.0 - smoothstep(0.45, 1.0, age) * 1.1);
    float fade = on * crumble;

    float3 rgb = (col * (body + base * 1.1) + (col * 0.55 + 0.6) * top) * fade;
    float alpha = saturate(body + base * 0.95 + top) * fade;

    // a tight halo on the rails, so the wall still reads at the dock's 54 DIP
    float halo = (Glow(d0 - LANE, 1.3) * 0.5 + Glow(d1 - LANE, 1.3) * 0.4) * fade;
    rgb += col * halo;
    alpha = saturate(alpha + halo * 0.8);

    // the cycle itself: a white-hot core in a coloured shell, a short capsule on the lane
    float near = abs(Ang(a - head));
    float bike = smoothstep(0.15, 0.08, near) * (Band(d0 - LANE, 0.8) + inside * step(behind, 0.3) * 0.5);
    float core = smoothstep(0.08, 0.04, near) * Band(d0 - LANE, 0.38);
    rgb += col * bike * 1.3 + core * 1.35;
    alpha = saturate(alpha + bike + core);
    return float4(rgb, alpha);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float d0 = Dist(uv);
    float a = atan2(p.y, p.x);

    // a lap and two laps per loop: three passes, two seconds apart, and the loop closes on itself
    float h1 = TAU * t / 6.0;
    float h2 = -TAU * t / 3.0 + 2.2;
    float3 cyan = float3(0.28, 0.9, 1.0);
    float3 amber = float3(1.0, 0.52, 0.1);
    float4 w1 = Cycle(p, d0, a, h1, 1.0, 2.4, cyan, t);
    float4 w2 = Cycle(p, d0, a, h2, -1.0, 1.8, amber, t);

    // the floor: a square grid and rings round the icon, alight only near the light
    float2 g = abs(frac(p / 3.0) - 0.5) * 3.0;
    float grid = max(Band(g.x, 0.1), Band(g.y, 0.1));
    float rings = Band(frac(d0 / 3.6) * 3.6 - 1.8, 0.1);
    float lit = saturate(w1.a + w2.a);
    float3 floorRgb = (cyan * w1.a + amber * w2.a + (cyan + amber) * 0.09) * (grid + rings) * (0.22 + 0.8 * lit);
    float floorA = (grid + rings) * saturate(0.05 + lit * 0.4) * smoothstep(0.4, 2.2, d0);

    // a hairline of the lane, so the ring reads even where no wall stands
    float laneLine = Band(d0 - LANE, 0.12) * 0.26;

    // each head throws a pool of its light down onto the lane
    float spot1 = Glow(Ang(a - h1) * SPARK_R, 7.0) * Glow(d0 - LANE, 4.5);
    float spot2 = Glow(Ang(a - h2) * SPARK_R, 7.0) * Glow(d0 - LANE, 4.5);

    // sparks where the heads pass each other
    float meet = Ang(h1 - h2);
    float burst = saturate(1.0 - abs(meet) / 0.4);
    burst *= burst;
    float ma = h1 - meet * 0.5;
    float2 mp = float2(cos(ma), sin(ma)) * SPARK_R;
    float spark = 0.0;
    [unroll] for (int i = 0; i < 5; i++)
    {
        float sa = ma + (H11(i + floor(t * 7.0)) - 0.5) * 2.6;
        float2 q = p - mp - float2(cos(sa), sin(sa)) * burst * (2.0 + 5.0 * H11(i * 3.0));
        spark += Star(q, 2.2);
    }
    spark *= burst;

    // the floor and the back half of the walls pass behind the icon, the front half in front of it
    float4 back = Add(float4(0, 0, 0, 0), floorRgb, floorA);
    back = Add(back, float3(0.55, 0.8, 0.95) * laneLine, laneLine);
    back = Add(back, cyan * spot1, spot1 * 0.7);
    back = Add(back, amber * spot2, spot2 * 0.6);
    float4 wall = Over(w1, w2);
    float front = smoothstep(-5.0, 5.0, p.y);
    float4 c = Over(icon, Over(wall * (1.0 - front), back));
    c = Over(wall * front, c);
    c = Add(c, float3(1.0, 0.95, 0.85) * spark, spark);
    return lerp(icon, c, Room(p));
}
