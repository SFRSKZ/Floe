// The album cover of the glass dock's song card, in two looks of two parts each; CoverEffect puts COVER_PART in front:
// 1 the light a crystal block throws on the card, 2 the block itself, 3 the grooves of a glass record, 4 its label.
sampler2D Input : register(s0);
sampler2D SoftA : register(s1);   // the cover before the change and the one after it, blurred ...
sampler2D SoftB : register(s2);
sampler2D Noise : register(s3);   // 64 random values a side, the first ones again at the far end
sampler2D SharpA : register(s4);  // ... and as they are
sampler2D SharpB : register(s5);
float4 Frame : register(c0);      // width and height (DIP), where the buttons start, the kick 0..1
float4 State : register(c1);      // the music's clock, the change 0..1 (1: settled), the opening 0..1, the record's angle
float4 MeanA : register(c2);
float4 MeanB : register(c3);
float4 Beat : register(c4);       // four bands, low to high

static const float PI = 3.14159265;

float Ez(float t) { t = saturate(t); return t * t * t * (t * (t * 6 - 15) + 10); }
float Top(float3 c) { return max(c.r, max(c.g, c.b)); }
float3 Sat(float3 c, float s) { return max(lerp(dot(c, float3(.25, .6, .15)).xxx, c, s), 0); }
float2 Mirror(float2 u) { return abs(u - 2 * round(u * .5)); }
float3 Read(sampler2D s, float2 u) { float3 c = tex2Dlod(s, float4(Mirror(u), 0, 0)).rgb; return c * c; }
float3 Soft(float2 u, float k) { return lerp(Read(SoftA, u), Read(SoftB, u), k); }
float3 Mean(float k) { return lerp(MeanA.rgb * MeanA.rgb, MeanB.rgb * MeanB.rgb, k); }
float Rand(float2 p)
{
    float2 i = floor(p), f = p - i;
    f = f * f * f * (f * (f * 6 - 15) + 10);
    i -= 64 * floor(i / 64);
    return tex2Dlod(Noise, float4((i + f + .5) / 65, 0, 0)).r;
}
float Box(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return min(max(q.x, q.y), 0) + length(max(q, 0)) - r; }
float Card(float2 p) { return smoothstep(.4, -.4, Box(p - Frame.xy * .5, Frame.xy * .5, 12)); }

// under the title and the buttons the light is held down to what white text reads on
float3 Readable(float3 c, float a, float x)
{
    float end = Frame.z;
    float z = smoothstep(56, 65, x) * smoothstep(end + 6, end - 34, x) * .9 + smoothstep(end - 4, end + 12, x) * .62;
    return c * lerp(1, min(1, .13 / max(Top(c) / max(a, .05), .001) + .10), z);
}

// linear light with its coverage to WPF's premultiplied colour, with a grain under the 8 bits' steps
float4 Show(float3 c, float a, float2 uv)
{
    a = saturate(max(a, Top(c)));
    float3 o = min(sqrt(max(c, 0) / max(a, 1e-4)), 1);
    o += (frac(sin(dot(uv, float2(1271.9, 3117.3))) * 43758.5) - .5) / 255;
    return float4(saturate(o) * a, a);
}

#if COVER_PART == 1
float Ridge(float x) { return 1 - abs(x * 2 - 1); }
float Caustic(float2 q, float t)
{
    q.y += 1.1 * (Rand(float2(q.x * 1.1 - t * .25, q.y * .8 + t * .12)) - .5);
    float a = Ridge(Rand(float2(q.x * .75 - t * .22, q.y * 2.3 + t * .10)));
    float b = Ridge(Rand(float2(q.x * 1.05 + t * .16 + 9, q.y * 3.1 - t * .13 + q.x * .5)));
    a = pow(abs(a), 9);
    b = pow(abs(b), 11);
    return a * 1.1 + b * .9 + 2 * a * b;
}
float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Frame.xy, at = float2(29, 28);
    float P = State.x, e = Ez(State.y), turn = PI * (1 - e), open = State.z;
    float lit = pow(abs(cos(turn)), 1.5) * smoothstep(.15, 1, open);
    float d = p.x - at.x - 14 - 26 * sin(turn), sp = max(d, 0), y = p.y - 28;
    float2 u = float2(.97 - sp / 290, .5 + y / (48 + sp * .55));
    float3 mean = Mean(e);
    float3 tone = Sat(Soft(u, e) * .65 + (Soft(u * float2(1, .7) + float2(0, .15), e) * .5 + mean * .5) * .5, 1.45);
    // a dark cover still has to light the glass: its colours are brought up to about what a bright one gives
    tone = (tone + .012) / (.14 + .95 * Top(mean));
    float2 q = float2(sp / 46 + 3, y / (24 + sp * .16) * 1.15 + 7);
    float t = P * .55 + 4;
    float3 ca = float3(Caustic(q + .03, t), Caustic(q, t), Caustic(q - .03, t));
    float fall = smoothstep(-6, 16, d) * exp(-sp / 175) * smoothstep(Frame.x, Frame.x - 50, p.x);
    float beat = lerp(Beat.y, Beat.z, saturate(sp / 200));
    float3 c = tone * (.10 + .07 * Frame.w + min(ca, 2) * (.62 + 1.5 * beat)) * fall * lit * lerp(1, .62, smoothstep(20, 40, d));
    c += tone * exp(-dot(p - at, p - at) / 900) * .22 * lit;
    float a = .34 * smoothstep(0, 40, p.x) * smoothstep(Frame.x, Frame.x - 70, p.x) * open;
    float card = Card(p);
    c *= card;
    a *= card;
    return Show(Readable(c, a, p.x), a, uv);
}
#endif

#if COVER_PART == 2
static const float3 Half = float3(21, 21, 5);
// the cover is a print in the middle of a thick block of glass, the old one seen from behind; each colour bends its own way
float4 Block(float2 q, float s, float k)
{
    float3 v = normalize(float3(q, -170));
    float3 o = float3(170 * s, 0, 170 * k), d = float3(k * v.x + s * v.z, v.y, -s * v.x + k * v.z);
    d += (abs(d) < 1e-4) * 1e-4;
    float3 inv = 1 / d, n = inv * o, h = abs(inv) * Half, near = -n - h, far = -n + h;
    float enter = max(max(near.x, near.y), near.z), leave = min(min(far.x, far.y), far.z);
    float hit = step(enter, leave);
    float3 face = -sign(d) * step(near.yzx, near.xyz) * step(near.zxy, near.xyz);
    float3 x = o + d * enter, e = Half - abs(x);
    float front = step(.5, abs(face.z));
    float edge = front > .5 ? min(e.x, e.y) : min(e.z, e.y);
    float3 bevel = front > .5
        ? float3(sign(x.x) * .85 * smoothstep(2.4, 0, e.x), sign(x.y) * .85 * smoothstep(2.4, 0, e.y), 0)
        : float3(0, 0, sign(x.z) * .7 * smoothstep(1.6, 0, e.z));
    float3 m = normalize(face + bevel);
    float back = step(0, d.z);
    float3 r = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float3 f = refract(d, m, 1 / (1.44 + .05 * i));
        float depth = abs(f.z) < .02 ? .02 : abs(f.z);
        float t = clamp(-x.z * sign(f.z) / depth, 0, 70);
        float2 w = x.xy + f.xy * t;
        float2 u = w / (2 * Half.xy) + .5;
        float bounced = saturate(step(Half.x, abs(w.x)) + step(Half.y, abs(w.y)));
        float3 seen = lerp(Read(SharpB, u), Read(SharpA, float2(1 - u.x, u.y)), back);
        r[i] = seen[i] * (1 + .35 * bounced);
    }
    float3 g = reflect(d, m);
    g = float3(k * g.x - s * g.z, g.y, s * g.x + k * g.z);
    float fresnel = .045 + .95 * pow(saturate(1 - max(dot(-d, m), 0)), 5);
    float window = smoothstep(.80, .93, dot(g, normalize(float3(-.55, -.62, .55)))) + .7 * smoothstep(.95, .99, dot(g, normalize(float3(.72, -.10, .68))));
    float glare = smoothstep(.10, 0, abs((x.x + x.y * .55) / 42 + .12 - s * 1.6)) * .10 * front;
    r = r * (1.06 + .18 * Frame.w) + window * (fresnel * 2 + .10) + fresnel * .10 + glare;
    r += (.10 + .9 * MeanB.rgb * MeanB.rgb) * exp(-edge / .35) * .42;
    return float4(r, 1) * hit;
}
float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Frame.xy - float2(29, 28);
    float open = Ez(State.z * 1.25);
    float turn = .34 * sin(State.x * .42) + .05 * Frame.w - PI * (1 - Ez(State.y)) + 1.5 * (1 - open);
    float s, k;
    sincos(turn, s, k);
    float2 px = float2(ddx(p.x), ddy(p.y)) * .25;
    // four looks inside the pixel, so its edges are smooth while it turns
    float4 b = 0;
    [loop] for (int i = 0; i < 4; i++)
    {
        float2 corner = float2(frac(i * .5) * 4 - 1, i < 2 ? -1 : 1);
        b += Block(p + corner * px, s, k);
    }
    b *= .25 * smoothstep(0, .25, State.z);
    return Show(b.rgb, b.a, uv);
}
#endif

#if COVER_PART == 3
float3 Spectrum(float t)
{
    float3 d = (t - float3(.80, .50, .20)) / float3(.20, .19, .18);
    float w = (t - .02) / .10;
    return exp(-d * d) + float3(.30, 0, .05) * exp(-w * w);
}
float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Frame.xy, q = p - float2(29, 28);
    float P = State.x, r = length(q), R0 = 23;
    float2 e = q / max(r, .01);
    float spin = sin(PI * State.y);
    spin *= spin;
    float m = smoothstep(.38, .62, State.y), grown = Ez(State.z) * 340;
    float s, k;
    sincos(State.w, s, k);
    float2 turned = float2(e.x * k + e.y * s, e.y * k - e.x * s);
    float3 mean = Sat(Mean(m), 1.4);
    float3 tone = lerp(Sat(Soft(.5 + .36 * turned, m), 1.5), mean, .25);
    tone /= .35 + Top(tone);
    // four lamps: along each one's fan the grooves split the light by colour, as a CD does
    float2 view = float2(Frame.x * .5, 28) - p;
    view /= sqrt(dot(view, view) + 260 * 260);
    float3 rainbow = 0;
    float white = 0;
    [loop] for (int j = 0; j < 4; j++)
    {
        float ph = -.30 + .21 * j + .10 * sin(P * .19 + j * 2.3), ss = .62 + .16 * sin(P * .13 + j * 1.7) + .10 * j;
        float2 lamp;
        sincos(ph, lamp.y, lamp.x);
        lamp *= ss;
        float across = dot(float2(-e.y, e.x), lamp), along = abs(dot(e, lamp + view)) * 1.15;
        float fan = exp(-across * across / .0042);
        [unroll] for (int n = 1; n < 4; n++)
        {
            float w = along / n;
            rainbow += Spectrum((w - .36) / .36) * (smoothstep(.28, .36, w) * smoothstep(.80, .70, w) * fan / sqrt((float)n));
        }
        white += exp(-across * across / .0004) * .6;
    }
    float groove = lerp(.5, .5 + .5 * cos(r * 2 * PI / 1.7), smoothstep(1.2, .5, fwidth(r)));
    float gap = smoothstep(0, .9, abs(frac((r - R0) / 41) * 41 - 20) - .6);
    float sound = pow(abs(Rand(float2(r * .13 - P * 2.1, 2)) * .6 + Rand(float2(r * .42 - P * 4, 7)) * .4), 1.8);
    float beat = lerp(Beat.x, Beat.w, saturate((r - R0) / 220));
    float disc = smoothstep(R0 + 1.2, R0 + 2.2, r);
    float glow = (.30 + .70 * groove) * lerp(.55, 1, gap) * (.42 + 2.6 * sound * beat + .30 * Frame.w * exp(-(r - R0) / 60));
    glow *= exp(-(r - R0) / 260) * smoothstep(Frame.x, Frame.x - 46, p.x) * disc * lerp(1, .66, smoothstep(56, 74, p.x)) * (1 + spin * .8);
    float3 c = (rainbow * lerp(1, tone * 1.5, .55) * 1.45 + white * (.14 + tone * .25) + tone * .07) * glow;
    float a = .42 * disc * smoothstep(Frame.x, Frame.x - 60, p.x);
    c += (tone + .3) * exp(-abs(r - grown) / 3) * step(State.z, .98) * .8;
    float shape = smoothstep(grown + 1, grown - 1, r) * Card(p);
    c *= shape;
    a *= shape;
    return Show(Readable(c, a, p.x), a, uv);
}
#endif

#if COVER_PART == 4
float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 q = uv * Frame.xy - float2(29, 28);
    float r = length(q), R0 = 23;
    float spin = sin(PI * State.y);
    spin *= spin;
    float m = smoothstep(.38, .62, State.y);
    // while the record races from one song to the next the label smears along its turn
    float3 c = 0;
    [loop] for (int i = 0; i < 13; i++)
    {
        float s, k;
        sincos(State.w + (i / 12.0 - .5) * spin * 2.6, s, k);
        float2 u = float2(k * q.x + s * q.y, k * q.y - s * q.x) / (2 * R0) + .5;
        c += lerp(Read(SharpA, u), Read(SharpB, u), m);
    }
    c /= 13;
    float2 e = q / max(r, .01);
    // two opposite glints: cos of twice the angle to the lamp
    float2 lamp = float2(.6216, -.7833);
    float along = dot(e, lamp);
    c += pow(saturate(2 * along * along - 1), 14) * .10 * smoothstep(3, 20, r);
    c = lerp(c, .004, smoothstep(2.0, 1.6, r));
    float ring = (r - 2.2) / .35, rim = (r - R0 + .2) / .5;
    c += .5 * exp(-ring * ring);
    c = c * (1 - .35 * smoothstep(R0 - 2.5, R0, r)) + (Sat(Mean(m), 1.4) + .2) * exp(-rim * rim) * .7;
    float a = smoothstep(R0 + .4, R0 - .4, r) * smoothstep(0, .3, State.z);
    return Show(c * a, a, uv);
}
#endif
