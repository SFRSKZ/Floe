// F14 Cyberpunk 2077, Blackwall: something alive behind a lattice, inside the icon. A hard vertical lattice of red
// threads stands over the icon; a flow climbs it from the bottom, and where the flow is hot the thread swells from a
// hairline into a spindle, so a tilted front of spindles travels up the icon while the rows it has passed settle back
// to threads. The flow never draws itself, it only sets the width and the heat, and the heat is where the red turns
// white. The wall dims and cools with height, so it stands in depth rather than lying flat on the icon. When the icon
// becomes active the flow floods it up from the bottom in 0.8 s and calms down. A crisp red hairline runs the icon's
// own silhouette, so the mesh never leaves the shape.

static const float3 BwRed = float3(1.0, 0.0, 0.235);
static const float3 BwHot = float3(1.0, 0.36, 0.34);

float Mod(float x, float y) { return x - y * floor(x / y); }
float Under(float x, float edge) { return 1.0 - smoothstep(edge - AA, edge + AA, x); }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    // the icon where it is really opaque and clear of its own halo, so no red ever spills past the shape
    float solid = smoothstep(0.02, 0.3, icon.a);
    if (solid <= 0.0) return icon;
    float d = DistP(p);
    float mask = (1.0 - smoothstep(-1.3, -0.2, d)) * solid;

    float t = Time;
    // the lock-in: 0 .. 0.8 s, a surge that settles by 1.4 s
    float x0 = saturate(AGE / 0.8);
    float lk = 1.0 - (1.0 - x0) * (1.0 - x0) * (1.0 - x0);
    float burst = 1.0 - smoothstep(0.5, 1.4, AGE);
    float amp = 1.0 + 0.45 * burst;

    // the lattice: a thread every 3 DIP
    float sp = 3.0;
    float xc = p.x + 60.0;
    float lx = Mod(xc, sp) - 0.5 * sp;
    float ci = floor(xc / sp);
    // neighbouring columns climb together and the front tilts across the icon: a wall, not noise. One climb per loop
    float rise = Mod(t / 6.0 + 0.14 * H11(floor(ci / 4.0) * 1.31 + 0.5) + 0.06 * p.x / HALF, 1.0);
    float crest = lerp(HALF + 7.0, -HALF - 7.0, rise);
    // the heat at the front: a sharp edge where the flow climbs and a long wake below it, so each thread draws out
    // into a spindle that trails downward and the wall reads as rising rather than as a row of beads
    float dy = p.y - crest;
    float heat = (dy < 0.0 ? Glow(dy, 3.0) : Glow(dy, 13.0)) * (0.55 + 0.6 * H11(ci * 2.71 + 9.3));
    // a thread is a hairline until the flow reaches it; at the front it swells into a spindle
    float hw = lerp(0.2, 1.5, saturate(heat * 1.1));
    float bar = Band(lx, hw);
    // the hot spots: a narrower, brighter core inside the swell
    float core = Band(lx, hw * 0.3) * smoothstep(0.45, 0.95, heat);

    // it floods up from the bottom as the icon locks
    float reveal = 1.0 - Under(p.y, HALF - lk * 2.2 * HALF);
    float a = saturate(bar * amp * reveal) * mask;

    // the wall stands in depth: nearer and hotter at the bottom, cooler and dimmer up the icon
    float3 color = lerp(BwRed, BwHot, saturate(heat * 1.2)) * lerp(0.72, 1.0, saturate(0.5 + 0.5 * p.y / HALF));
    // behind the mesh the icon steps back, so the red reads on any icon and the icon still reads through it
    float4 c = float4(icon.rgb * lerp(1.0, 0.48, mask), icon.a);
    c.rgb = lerp(c.rgb, color * c.a, a);
    c = Add(c, BwHot * core * 0.9 * mask, core * 0.3 * mask);

    // a crisp red hairline on the icon's own silhouette
    float rim = Band(d + 0.55, 0.32) * solid;
    c = Add(c, lerp(BwRed, BwHot, 0.35) * rim * 1.15, rim * 0.8);

    return c;
}
