// F19 Tron: Legacy, the rez click. One shot of 0.9 s (AGE, driven by the click; u = AGE / 0.9).
// One idea: the click derezzes the icon into its own light-circuit and a laser plane rezzes it back, bottom up.
// 0.00-0.30  a light pulse leaves the click point at the icon's foot and races both ways round the silhouette,
//            two white heads on a cyan hairline; the icon behind the trace goes dark glass, its own edges left
//            as thin cyan circuit lines. The heads meet at the top in a white flare with a flat anamorphic streak.
//            A power pulse runs down through the circuit from there.
// 0.36-0.82  a laser plane, a hairline with soft halo that runs out past the icon like a lens streak, climbs
//            from the foot to the top; below it the icon is solid again, overexposed cyan just behind the plane,
//            a row of square voxels winks on just ahead of it (laser-built), and it throws white nodes where it
//            cuts the outline.
// 0.80-1.00  the outline cools and fades; at u = 1 the icon is plain and untouched.
// Cyan and white only, crisp lines and tight halos; nothing leaves the padded room.

static const float3 TrCyan = float3(0.32, 0.86, 1.0);
static const float3 TrIce = float3(0.80, 0.97, 1.0);

float Luma(float4 c) { return dot(c.rgb, float3(0.299, 0.587, 0.114)); }

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float u = AGE / 0.9;
    if (u >= 1.0) return icon;
    float d = Dist(uv);
    float inside = Fill(d);

    // ---- the trace: angle from the foot, 0 at the bottom, PI at the top
    float r = max(length(p), 1e-3);
    float da = abs(Ang(atan2(p.y, p.x) - 0.5 * PI));
    float x = saturate(u / 0.30);
    float pr = (1.0 - (1.0 - x) * (1.0 - x)) * PI * 1.02;      // eases out as the heads near the top
    float ahead = (pr - da) * r;                                // arc length behind the head, DIP
    // near the centre the arc shrinks to nothing, so the cover is measured on a ring of at least 12 DIP there;
    // once the two heads meet at the top all of it counts as traced (no seam where they met)
    float covered = max(smoothstep(-0.5, 1.5, (pr - da) * max(r, 12.0)), smoothstep(0.27, 0.31, u));
    float head = Glow(ahead, 3.0) * step(u, 0.36);

    // ---- the rez plane climbs bottom to top
    float yf = lerp(HALF + 3.0, -HALF - 3.0, smoothstep(0.36, 0.82, u));
    float rez = smoothstep(-0.6, 0.6, p.y - yf) * step(0.36, u);   // 1 below the plane: solid again
    float plane = step(0.36, u) * (1.0 - smoothstep(0.78, 0.86, u));

    // ---- the derezzed icon: dark glass with its own edges as circuit lines
    float e = 1.0;
    float4 sx0 = ICON(ToUv(p - float2(e, 0))), sx1 = ICON(ToUv(p + float2(e, 0)));
    float4 sy0 = ICON(ToUv(p - float2(0, e))), sy1 = ICON(ToUv(p + float2(0, e)));
    float2 g = float2(Luma(sx1) - Luma(sx0), Luma(sy1) - Luma(sy0));
    float circuit = smoothstep(0.16, 0.34, length(g)) * inside;
    float dark = covered * (1.0 - rez) * (1.0 - smoothstep(0.84, 0.97, u));
    float gloss = 0.5 + 0.5 * saturate(-p.y / HALF);            // a little more light near the top, like a glossy floor
    float3 glass = icon.rgb * 0.10 + TrCyan * 0.05 * icon.a * gloss;
    float4 c = float4(lerp(icon.rgb, glass, dark), icon.a);

    // the outline's top on the centre column, where the heads meet
    float top = -HALF;
    float found = 0;
    [unroll] for (int i = 0; i < 14; i++)
    {
        float yy = -HALF - 4.0 + i * 1.5;
        float hit = step(DistP(float2(0, yy)), 0.0) * (1.0 - found);
        top = lerp(top, yy, hit);
        found = max(found, hit);
    }
    // as they meet, one power pulse runs down through the circuit from the top, like a suit lighting up
    float pulse = Glow(p.y - lerp(top, HALF + 4.0, smoothstep(0.27, 0.42, u)), 3.5) * smoothstep(0.26, 0.29, u) * (1.0 - smoothstep(0.40, 0.44, u));

    // ---- light, added
    float3 L = 0;
    float La = 0;

    // the outline hairline: on once traced, a touch brighter while the icon is dark, cools out at the end
    float edgeOn = covered * (1.0 - smoothstep(0.80, 0.98, u)) * (0.55 + 0.45 * dark);
    float hair = Band(d, 0.45) * edgeOn;
    float halo = Glow(d, 2.6) * edgeOn * 0.45;
    // just behind the heads the line is white-hot, then settles to cyan
    float hot = saturate(Glow(ahead, 7.0) * step(0.0, ahead) * step(u, 0.3) + pulse);
    L += lerp(TrCyan, TrIce, hot) * hair + TrCyan * halo;
    La = max(La, hair + halo * 0.6);

    // the heads: a bright comet on the outline
    float hd = Glow(d, 1.4) * head;
    L += TrIce * hd * 1.4 + TrCyan * Glow(d, 4.0) * head * 0.5;
    La = max(La, hd);

    // the icon's own edges as circuit, lit while it is dark
    float cl = circuit * dark * (0.55 + 0.45 * hot);
    L += TrCyan * cl * 0.85;
    La = max(La, cl * 0.85);

    float fl = smoothstep(0.24, 0.30, u) * (1.0 - smoothstep(0.30, 0.48, u));
    float2 q = p - float2(0, top);
    float core = Glow(length(q), 1.6);
    float streak = Glow(q.y, 0.55) * exp(-abs(q.x) / (10.0 + 14.0 * fl));
    float rays = Star(q, 7.0 * fl + 0.01);
    float flare = (core * 1.2 + streak * 0.9 + rays * 0.6) * fl;
    L += lerp(TrCyan, TrIce, saturate(core + rays)) * flare;
    La = max(La, saturate(flare));

    // the rez plane: a hairline across the icon that runs out past it as a lens streak, soft halo
    float dy = p.y - yf;
    float reach = inside + (1.0 - inside) * exp(-max(d, 0.0) / 9.0);
    float beam = (Band(dy, 0.4) * reach + Glow(dy, 2.2) * 0.35 * (inside + 0.3 * reach)) * plane;
    // white nodes where it cuts the outline
    float node = Glow(dy, 1.0) * Glow(d, 1.2) * plane * 1.6;
    // laser-built: a row of square voxels winks on just ahead of the plane, inside the silhouette
    float2 cq = p / 2.0;
    float2 cf = abs(frac(cq) - 0.5);
    float ahd = -dy;
    float vox = Fill(max(cf.x, cf.y) - 0.36) * step(0.62, H21(floor(cq) + floor(AGE * 30.0) * 0.37)) * Fill(d + 0.5)
        * step(0.0, ahd) * saturate(1.0 - ahd / 4.0) * plane * 0.9;
    // the solid icon overexposed just behind the plane, cooling within a few DIP
    float burn = Glow(max(dy, 0.0), 4.5) * step(0.0, dy) * plane * icon.a;
    L += TrIce * beam + TrIce * node + TrCyan * burn * 0.55 + TrCyan * vox;
    La = max(La, saturate(beam + node + vox));

    c.rgb += L;
    c.a = saturate(max(c.a, La));
    c = lerp(icon, c, Room(p));

    // hand back to the plain icon: exact at u = 1
    return lerp(icon, c, 1.0 - smoothstep(0.92, 1.0, u));
}
