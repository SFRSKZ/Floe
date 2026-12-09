// S08 The Matrix, code rain in depth. Three layers of falling glyph columns: the far ones small, slow and dim
// behind the icon, the middle ones between, the near ones large and bright and crossing in front of the icon
// (thinly, so it still reads). Every column has a white leading glyph and a green trail that fades as it falls,
// and the glyphs keep changing. Once per six-second loop one brighter stream crosses the icon from left to
// right, so the depth through the icon reads at a glance; the icon's rim takes the green.

float Glyph(float2 f, float2 cell, float seed, float2 grid)
{
    // a glyph with a structure: a stem or a bar most of them have, dead pixels in between
    float2 g = floor(f * grid);
    float2 fp = frac(f * grid);
    float r = H21(g + cell * 7.13 + seed * 13.7);
    float stem = step(abs(g.x - floor(grid.x * 0.5)), 0.1) * step(0.4, H21(cell + seed));
    float bar = step(abs(g.y - floor(H21(cell * 1.3 + seed) * grid.y)), 0.1) * step(0.55, H21(cell + 2.0 + seed));
    float on = max(step(0.55, r), stem * step(0.3, r));
    on = max(on, bar * step(0.55, r));
    float pix = step(0.12, fp.x) * step(fp.x, 0.88) * step(0.1, fp.y) * step(fp.y, 0.9);
    float inside = step(0.05, f.x) * step(f.x, 0.95) * step(0.04, f.y) * step(f.y, 0.88);
    return on * pix * inside;
}

// one depth layer: cw is a column's width in DIP, grid the glyph's pixels, fall in DIP/s, tail in glyph rows
float2 Layer(float2 p, float cw, float2 grid, float fall, float seed, float tail, float t)
{
    float ch = cw * 1.5;
    float2 q = p + float2(seed * 4.7, 0);
    float col = floor(q.x / cw);
    // the column indices are scaled hard, so neighbouring columns do not share a phase and the heads never
    // line up into a band
    float r = H11(col * 31.7 + seed);
    float r2 = H11(col * 12.31 + seed * 3.0);
    float rowF = q.y / ch;
    tail += 5.0 * r;
    float top = -HALF / ch - 3.0;
    float travel = 2.0 * HALF / ch + tail + 3.0;
    float head = top + frac((t * fall * (0.72 + 0.6 * r2) / ch + r * 37.0) / travel) * travel;
    float behind = head - rowF;
    float trail = step(0.0, behind) * step(behind, tail) * pow(saturate(1.0 - behind / tail), 1.6);
    float isHead = step(0.0, behind) * step(behind, 1.0);
    float row = floor(rowF);
    float swap = floor(t * (2.0 + 4.0 * H21(float2(col, row))) + H21(float2(row, col)) * 17.0);
    float g = Glyph(float2(frac(q.x / cw), frac(rowF)), float2(col, row), swap + seed, grid);
    // not every column runs, so the rain has gaps and the icon can breathe through it
    return float2(g * trail, g * isHead) * step(0.3, frac(r * 7.0));
}

// the one brighter stream: a glyph column of its own, at x on the screen, falling through the whole box
float2 Stream(float2 p, float x, float t)
{
    float cw = 6.2;
    float ch = cw * 1.45;
    float2 q = p - float2(x, 0.0);
    float rowF = q.y / ch;
    float row = floor(rowF);
    float tail = 9.0;
    float top = -HALF / ch - 3.0;
    float travel = 2.0 * HALF / ch + tail + 3.0;
    float head = top + frac((t * 26.0 / ch + 0.37) / travel) * travel;
    float behind = head - rowF;
    float trail = step(0.0, behind) * step(behind, tail) * pow(saturate(1.0 - behind / tail), 1.4);
    float isHead = step(0.0, behind) * step(behind, 1.0);
    float swap = floor(t * 7.0 + H21(float2(row, 4.0)) * 13.0);
    float g = Glyph(float2(frac(q.x / cw + 0.5), frac(rowF)), float2(4.0, row), swap, float2(3.0, 4.0));
    // only its own column: the glyph lattice repeats every cw, so the band keeps one of them
    return float2(g * trail, g * isHead) * Band(q.x, cw * 0.45);
}

float4 Shade(float2 uv, float2 p, float4 icon)
{
    float t = Time;
    float d = Dist(uv);
    float3 green = float3(0.22, 1.0, 0.42);
    float3 white = float3(0.86, 1.0, 0.92);
    float2 far = Layer(p, 3.2, float2(2.0, 3.0), 11.0, 1.0, 4.5, t);
    float2 mid = Layer(p, 4.4, float2(3.0, 4.0), 17.0, 5.0, 6.0, t);
    float2 near = Layer(p, 4.8, float2(3.0, 4.0), 26.0, 9.0, 8.0, t);
    float2 hero = Stream(p, (-0.55 + frac(t / 6.0) * 1.7) * TOTAL, t);

    // the far layer sits deep: small, slow, dim and tinted toward the dark
    float4 back = Lit(float3(0.1, 0.5, 0.28), far.x * 0.3);
    back = Over(Lit(lerp(green, white, mid.y), mid.x * 0.5), back);
    float4 c = Over(icon, back);
    // the icon's rim takes the green
    float rim = Band(d + 0.5, 0.55) * icon.a * 0.4;
    c = Add(c, green * rim, 0.0);
    // the near layer crosses over the icon: solid rain outside it, light on its face
    float4 nearLit = Lit(lerp(green * 1.15, white, near.y), near.x * 0.8);
    c = Over(nearLit * (1.0 - icon.a * 0.86), c);
    c = Add(c, nearLit.rgb * icon.a * 0.4, 0.0);
    // and the bright stream goes over everything, thinnest of all
    float4 heroLit = Lit(lerp(green * 1.5, white, hero.y), hero.x);
    c = Over(heroLit * (1.0 - icon.a * 0.8), c);
    c = Add(c, heroLit.rgb * icon.a * 0.55, 0.0);
    return lerp(icon, c, Room(p));
}
