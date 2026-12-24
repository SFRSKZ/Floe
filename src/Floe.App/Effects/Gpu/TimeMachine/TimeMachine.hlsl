// The time machine: real parts (gears, lens wheels, glass columns, counter drums) lit as polished brass.
// One file, several entry points; TimeMachineGpuScene.cs compiles each of them.

cbuffer Frame : register(b0)
{
    float4 Screen;   // output width, height in pixels, pixels per dip, supersampling
    float4 Cam;      // sin pitch, cos pitch, shear, base height (dip)
    float4 Wing;     // middle of the left wing, of the right wing (dip), half width, charge 0..1
    float4 Key;      // direction to the lamp, its strength
    float4 KeyTint;  // lamp colour, time
    float4 Cols;     // first column's x: left wing, right wing; pitch; count
    float4 Hub;      // wheel hub x: left, right; y; glow
    float4 Misc;     // fade, kick, environment turn, level
    float4 Dock;     // dock left, right (dip); lens radius; strip width in dips
    float4 Heat[12]; // glow of each column
    float4 Lift[12]; // height of each column's glass (dip)
};

Texture2D Brass : register(t0);
Texture2D Env : register(t1);
Texture2D Marks : register(t2);
Texture2D ShadowMap : register(t3);
Texture2D Source : register(t4);
Texture2D Glow : register(t5);
Texture2D Wide : register(t6);
Texture2D DepthMap : register(t7);
SamplerState Wrap : register(s0);
SamplerState Clamp : register(s1);
SamplerComparisonState Compare : register(s2);

static const float PI = 3.14159265;

struct VSIn
{
    float3 p : POSITION;
    float3 n : NORMAL;
    float2 am : TEXCOORD0;
    float4 r0 : INSTANCE0;
    float4 r1 : INSTANCE1;
    float4 r2 : INSTANCE2;
    float4 a : INSTANCE3;    // glow, wing (0/1), opacity, seed
    float4 b : INSTANCE4;    // counter drum: value, blur, faces, atlas column
};

struct VSOut
{
    float4 pos : SV_Position;
    float3 w : TEXCOORD0;
    float3 n : TEXCOORD1;
    float3 l : TEXCOORD2;
    float3 ln : TEXCOORD3;
    float2 am : TEXCOORD4;
    nointerpolation float4 a : TEXCOORD5;
    nointerpolation float4 b : TEXCOORD6;
    float3 rad : TEXCOORD7;
};

float3 ShadowSpace(float3 w, float wing)
{
    float3 L = Key.xyz;
    float3 R = normalize(float3(1, 0, 0) - L * L.x);
    float3 U = cross(L, R);
    if (U.y < 0) U = -U;
    float3 q = w - float3(wing > .5 ? Wing.y : Wing.x, 34, 0);
    float2 s = float2(dot(q, R) / (Wing.z + 70), dot(q, U) / 100);
    return float3(s.x * .5 + .5, (.5 - s.y * .5) * .5 + (wing > .5 ? .5 : 0), .5 - dot(q, L) / 500);
}

VSOut MainVs(VSIn i)
{
    VSOut o;
    float4 p = float4(i.p, 1);
    float3 w = float3(dot(i.r0, p), dot(i.r1, p), dot(i.r2, p));
    o.n = normalize(float3(dot(i.r0.xyz, i.n), dot(i.r1.xyz, i.n), dot(i.r2.xyz, i.n)));
    float side = i.a.y > .5 ? 1 : -1;
    float sx = w.x - w.z * Cam.z * side;
    float sy = w.y * Cam.y - w.z * Cam.x + Cam.w;
    float d = w.z * Cam.y + w.y * Cam.x;
    float H = Screen.y / Screen.z;
    o.pos = float4(sx / Dock.w * 2 - 1, sy / H * 2 - 1, saturate(.5 - d / 300), 1);
    o.w = w; o.l = i.p; o.ln = i.n; o.am = i.am; o.a = i.a; o.b = i.b;
    o.rad = float3(dot(i.r0.xy, i.p.xy), dot(i.r1.xy, i.p.xy), dot(i.r2.xy, i.p.xy));
    return o;
}

float4 ShadowVs(VSIn i) : SV_Position
{
    float4 p = float4(i.p, 1);
    float3 s = ShadowSpace(float3(dot(i.r0, p), dot(i.r1, p), dot(i.r2, p)), i.a.y);
    return float4(s.x * 2 - 1, 1 - s.y * 2, s.z, 1);
}

float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float Noise(float x) { float i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(Hash(float2(i, 7)), Hash(float2(i + 1, 7)), f); }
float Noise2(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
}

float3 Sky(float3 r, float lod)
{
    float a = Misc.z; float c = cos(a), s = sin(a);
    r = float3(r.x * c + r.z * s, r.y, r.z * c - r.x * s);
    float2 uv = float2(atan2(r.x, r.z) / (2 * PI) + .5, acos(clamp(r.y, -1, 1)) / PI);
    // the seam of atan2 would pick the smallest mip, so the level is always given
    float3 e = Env.SampleLevel(Wrap, uv, lod).rgb;
    // the workshop's own warm lamps, turning to the cold light of the machine as it charges
    return e * lerp(float3(1.12, .96, .78), float3(.72, .92, 1.32), Wing.w * .30);
}

float Shadow(float3 w, float3 n, float wing, float2 pix)
{
    float3 s = ShadowSpace(w + n * .35, wing);
    float a = Hash(pix) * 6.283; float2 t = float2(cos(a), sin(a));
    float2 px = float2(1 / 4096.0, 1 / 1024.0);
    float sum = 0;
    static const float2 K[8] = { float2(-.33,-.62), float2(.55,-.38), float2(-.82,.12), float2(.1,.2), float2(.86,.3), float2(-.4,.75), float2(.35,.85), float2(.05,-.95) };
    [unroll] for (int i = 0; i < 8; i++)
    {
        float2 k = K[i]; k = float2(k.x * t.x - k.y * t.y, k.x * t.y + k.y * t.x);
        sum += ShadowMap.SampleCmpLevelZero(Compare, s.xy + k * px * float2(5, 3), s.z - .0012);
    }
    return sum / 8;
}

float3 Specular(float3 n, float3 v, float3 l, float3 f0, float rough)
{
    float a = rough * rough, a2 = a * a;
    float3 h = normalize(v + l);
    float nh = saturate(dot(n, h)), nl = saturate(dot(n, l)), nv = saturate(dot(n, v)) + 1e-3, vh = saturate(dot(v, h));
    float d = nh * nh * (a2 - 1) + 1; d = a2 / (PI * d * d);
    float g = .5 / (nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2) + 1e-4);
    return (f0 + (1 - f0) * pow(1 - vh, 5)) * (d * g * nl);
}

float3 AmbientSpec(float3 f0, float rough, float nv)
{
    float4 r = rough * float4(-1, -.0275, -.572, .022) + float4(1, .0425, 1.04, -.04);
    float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    float2 ab = float2(-1.04, 1.04) * a + r.zw;
    return f0 * ab.x + ab.y;
}

float3 ViewAt(float3 w, float wing)
{
    float mid = wing > .5 ? Wing.y : Wing.x;
    return normalize(float3((mid - w.x) * .0018 + Cam.z * (wing > .5 ? 1 : -1), Cam.x + (34 - w.y) * .004, Cam.y));
}

float At(float4 t[12], int i) { i = clamp(i, 0, 47); return t[i >> 2][i & 3]; }

float3 Filament(float heat)
{
    // a tungsten wire: dull red, amber, then the blue-white of the machine
    float3 c = lerp(float3(1, .16, .02), float3(1, .46, .12), saturate(heat * 1.5));
    c = lerp(c, float3(1, .68, .34), saturate(heat * 2 - 1.1));
    c = lerp(c, float3(.80, .92, 1.12), saturate(heat * 2.6 - 1.9) * Wing.w * .6);
    return c;
}

// light of the glowing columns and of the lens on a surface
float3 Lamps(float3 w, float3 n, float3 v, float3 f0, float3 dif, float rough, float wing)
{
    float3 sum = 0;
    float dir = wing > .5 ? 1 : -1;
    float at = (w.x - (wing > .5 ? Cols.y : Cols.x)) * dir / Cols.z;
    int mid = (int)floor(at + .5);
    [unroll] for (int k = -2; k <= 2; k++)
    {
        int i = mid + k;
        if (i < 0 || i >= (int)Cols.w) continue;
        float h = At(Heat, i);
        float x = (wing > .5 ? Cols.y : Cols.x) + dir * i * Cols.z;
        float3 q = float3(x, clamp(w.y, 26, 26 + At(Lift, i)), -5);
        float3 d = q - w; float r2 = dot(d, d);
        float3 l = d / sqrt(r2 + .01);
        float fall = 1 / (1 + r2 * .012); fall *= fall;
        float len = At(Lift, i) / 42;
        float3 c = Filament(h) * (h * h * 13 * fall * (.15 + len));
        sum += c * (Specular(n, v, l, f0, max(rough, .42)) * 1.7 + (dif + f0 * .10) * saturate(dot(n, l) * .7 + .3));
    }
    float3 d2 = float3(wing > .5 ? Hub.y : Hub.x, Hub.z, 10) - w; float r3 = dot(d2, d2);
    float3 l2 = d2 / sqrt(r3 + .01);
    float f2 = 1 / (1 + r3 * .0012); f2 *= f2;
    sum += lerp(float3(1, .74, .42), float3(.68, .86, 1.2), saturate(Wing.w * 1.4)) * Hub.w * 7 * f2 * (Specular(n, v, l2, f0, max(rough, .38)) * 1.6 + (dif + f0 * .08) * saturate(dot(n, l2)));
    return sum;
}

float Mark(float t, float across, float faces, float col)
{
    float cell = floor(t + .5), f = t + .5 - cell;
    cell = cell - faces * floor(cell / faces);
    float2 uv = float2(col > .5 ? lerp(.4, 1, across) : lerp(0, .4, across), (cell + 1 - f) / 12);
    return Marks.Sample(Clamp, uv).r;
}

float4 MainPs(VSOut i, bool front : SV_IsFrontFace) : SV_Target
{
    int mat = (int)(i.am.y + .5);
    float wing = i.a.y;
    float3 v = ViewAt(i.w, wing);
    float3 n = normalize(i.n);
    if (dot(n, v) < -.25) n = -n;
    float ao = i.am.x;

    // the brass sheet, laid on by the part's own flattest side
    float3 an = abs(i.ln);
    float2 uv = (an.z > an.x && an.z > an.y ? i.l.xy : an.y > an.x ? i.l.xz : i.l.zy) * .021 + i.a.w * float2(.37, .61);
    float4 sheet = Brass.SampleBias(Wrap, uv, -.6);
    float wear = dot(sheet.rgb, .333) / .36;            // about 1
    float scratch = (sheet.a - .16) * 4;                 // -.4 .. .8
    float3 f0 = 0, dif = 0, coat = 0; float rough = .3, coatRough = .1, emit = 0;
    float r = length(i.l.xy);

    if (mat == 0) { f0 = sheet.rgb * float3(1.30, 1.24, 1.02); rough = .30 + scratch * .22; }
    else if (mat == 1) { f0 = lerp(sheet.rgb * 1.3, float3(.98, .77, .42), .62); rough = .17 + scratch * .16; }
    else if (mat == 2) { f0 = float3(.80, .36, .17) * lerp(.55, 1.05, saturate(wear * .8)); rough = .28 + scratch * .22; }
    else if (mat == 3) { f0 = float3(.40, .40, .43) * lerp(.7, 1.1, saturate(wear * .7)); rough = .27 + scratch * .2; }
    else if (mat == 4)
    {
        float grain = Noise2(float2(i.w.x * .11, i.w.y * 1.7 + i.w.z * 1.9)) * .6 + Noise2(float2(i.w.x * .35, i.w.y * 5 + i.w.z * 5)) * .4;
        dif = lerp(float3(.030, .008, .004), float3(.150, .045, .018), grain); f0 = .045; rough = .22;
    }
    else if (mat == 5) { dif = float3(.24, .010, .014); f0 = .05; rough = .12; }
    else if (mat == 7)
    {
        float hot = i.a.x;
        float turn = .75 + .25 * sin(i.l.y * 5.2 + atan2(i.l.x, i.l.z));
        return float4(Filament(hot) * (.05 + hot * hot * 9) * turn, 1);
    }
    else if (mat == 8)
    {
        // a counter drum: silvered metal, cut and filled with black
        float phi = atan2(i.l.y, i.l.x);
        float t = i.b.x + phi / 1.02;
        float across = saturate(i.l.z / 10.4 + .5);
        float ink = 0;
        [unroll] for (int k = 0; k < 5; k++) ink += Mark(t + (k - 2) * .25 * i.b.y, across, i.b.z, i.b.w);
        ink /= 5;
        float edge = smoothstep(4.55, 4.75, abs(i.l.z));
        float line2 = 1 - smoothstep(.02, .06, abs(frac(t) - .5));
        ink = max(ink, line2 * .35 * (1 - saturate(i.b.y)));
        ink *= 1 - edge;
        float3 silver = lerp(float3(.86, .82, .72), sheet.rgb * 1.5, .22);
        f0 = lerp(silver, float3(.02, .018, .015), ink); f0 = lerp(f0, float3(.95, .74, .40), edge);
        dif = lerp(silver * .34, .004, saturate(ink + edge)); rough = lerp(.36, .55, ink) + scratch * .15;
    }
    else if (mat == 9)
    {
        // the engraved ring: a dial of hours, minutes and fine divisions, filled dark
        f0 = lerp(sheet.rgb * 1.3, float3(1.0, .80, .44), .75); rough = .20 + scratch * .2;
        float ang = atan2(i.l.y, i.l.x) / (2 * PI);
        float aa = fwidth(r) * .9 + .02;
        float arc = 2 * PI * r;
        float fine = 1 - smoothstep(.20, .20 + aa, abs(frac(ang * 60) - .5) * arc / 60);
        float five = 1 - smoothstep(.45, .45 + aa, abs(frac(ang * 12) - .5) * arc / 12);
        float m = fine * step(35.2, r) + five * step(33.2, r) * step(r, 36.7);
        m = max(m, 1 - smoothstep(.10, .10 + aa, abs(r - 32.6)));
        m = max(m, 1 - smoothstep(.10, .10 + aa, abs(r - 36.8)));
        m = saturate(m) * lerp(.85, .22, saturate(aa * 1.2 - .2));
        f0 *= 1 - m; rough += m * .3; ao *= 1 - m * .4;
    }
    rough = clamp(rough, .09, .9);

    // turned faces: the lathe's rings pull the light into rays round the axle
    if (mat <= 3 && an.z > .92 && r > .5)
    {
        float ringNoise = Noise(r * 9.0) + Noise(r * 21.0) * .5 - .75;
        float3 radial = normalize(i.rad + 1e-4);
        n = normalize(n + radial * ringNoise * .16 / (1 + fwidth(r) * 6));
        rough = max(rough, .24);
    }
    // what the pixel cannot show of a bent surface becomes roughness, so the glints do not crawl
    float3 dx = ddx(n), dy = ddy(n);
    rough = sqrt(saturate(rough * rough + min(.18, (dot(dx, dx) + dot(dy, dy)) * .25)));

    // dirt and brown patina where parts meet
    float crev = saturate(1 - ao);
    if (mat != 8) f0 *= lerp(1, float3(.42, .30, .20), saturate(crev * 1.5));
    rough = lerp(rough, .62, saturate(crev * 1.1) * .7);

    float nv = saturate(dot(n, v)) + 1e-3;
    float3 refl = reflect(-v, n);
    float horizon = saturate(1 + 1.2 * dot(refl, normalize(i.n) * (dot(i.n, v) < -.25 ? -1 : 1)));
    float shade = Shadow(i.w, n, wing, i.pos.xy);
    float occ = saturate(pow(nv + ao, exp2(-8 * rough - 1)) - 1 + ao);

    // reflections close to the deck see the machine itself, not the room
    float self = lerp(.42, 1, saturate((i.w.y + refl.y * 22 - 2) / 30));
    float3 c = Sky(refl, rough * 5) * AmbientSpec(f0, rough, nv) * occ * horizon * self;
    c += Sky(n, 5) * dif * ao * self;
    float3 lamp = KeyTint.rgb * Key.w * shade;
    c += lamp * (Specular(n, v, Key.xyz, f0, max(rough, .16)) + dif / PI * saturate(dot(n, Key.xyz))) * lerp(1, ao, .5);
    // a dim second lamp from behind draws the edges
    float3 back = normalize(float3(wing > .5 ? .75 : -.75, .35, -.42));
    c += float3(1, .72, .44) * 1.3 * Specular(n, v, back, f0, max(rough, .3)) * ao;
    // the glow of the seat's side of the machine, from the dock
    float3 seat = normalize(float3(wing > .5 ? -.80 : .80, .30, .62));
    c += lerp(float3(1, .76, .46), float3(.70, .86, 1.15), Wing.w * .8) * (1.5 + 1.2 * Wing.w) * exp(-abs(i.w.x - (wing > .5 ? Hub.y : Hub.x)) / 260) * (Specular(n, v, seat, f0, max(rough, .4)) * 1.5 + dif * saturate(dot(n, seat)) * .3) * ao;
    c += Lamps(i.w, n, v, f0, dif, rough, wing) * lerp(1, ao, .8);
    if (mat == 4 || mat == 5) c += (Sky(refl, .6) * AmbientSpec(.04, .12, nv) + lamp * Specular(n, v, Key.xyz, .04, .14)) * occ * self;
    // the train stands back in the dark of the frame, so the columns read in front of it
    float behind = 1 - saturate((i.w.z + 22) / 14);
    c *= lerp(1, .42, behind);
    c /= 1 + max(0, max(c.r, max(c.g, c.b)) - .55) * 1.1 * behind;
    return float4(c, 1);
}

float4 GlassPs(VSOut i) : SV_Target
{
    float wing = i.a.y;
    float3 v = ViewAt(i.w, wing);
    float3 n = normalize(i.n);
    // a tube shows its near wall only: two walls of ribs would cross into a mesh
    bool tube = i.a.w > 8;
    if (tube) clip(dot(n, v));
    if (dot(n, v) < 0) n = -n;
    float nv = saturate(dot(n, v));
    float fres = .045 + .955 * pow(1 - nv, 4.2);
    float3 refl = reflect(-v, n), through = refract(-v, n, .66);
    float3 clear = lerp(float3(.96, .97, .93), float3(.84, .95, 1.10), Wing.w);
    // glass is mostly what it mirrors: deep darks between hard lights
    float3 e = Sky(refl, .3); e = e * e / (e + .55);
    float quiet = tube ? .38 : 1;
    float3 c = e * (fres * 1.5 + .06) * quiet;
    float3 body = Sky(through, 1.2); body = body * body / (body + .5);
    c += clear * body * .13 * quiet;
    float shade = lerp(.35, 1, Shadow(i.w, n, wing, i.pos.xy));
    c += KeyTint.rgb * Key.w * (Specular(n, v, Key.xyz, .08, .16) * 1.6 + pow(saturate(dot(through, Key.xyz)), 6) * .10) * shade * lerp(1, quiet, .6);
    // the light inside: it gathers at the edges of the ribs, as in a real tube
    float hot = i.a.x;
    float rim = pow(1 - nv, 1.6);
    c += (tube ? Filament(hot * .8) : lerp(float3(1, .70, .36), float3(.66, .86, 1.25), saturate(Wing.w * 1.6))) * hot * hot * (.34 + 1.7 * rim);
    c += Lamps(i.w, n, v, .07, clear * .018, .3, wing) * (tube ? 1 : .35);
    float a = saturate(.08 + fres * .8 + rim * .22) * i.a.z * (tube ? .7 : 1);
    return float4(c * i.a.z, a);
}

// ---- full-screen passes ----

struct Full { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

Full FullVs(uint id : SV_VertexID)
{
    Full o; o.uv = float2((id << 1) & 2, id & 2);
    o.pos = float4(o.uv.x * 2 - 1, 1 - o.uv.y * 2, 0, 1);
    return o;
}

float4 AoPs(Full i) : SV_Target
{
    int2 p = int2(i.pos.xy);
    float z = DepthMap.Load(int3(p, 0)).r;
    if (z >= 1) return 1;
    float d = (.5 - z) * 300;
    float dip = Screen.z * Screen.w;
    float a = Hash(i.pos.xy) * 6.283, sum = 0;
    int2 lim = int2(Screen.xy * Screen.w) - 1;
    [unroll] for (int k = 0; k < 14; k++)
    {
        float rad = (k + .5) / 14.0; float ang = a + k * 2.39996;
        float R = 1 + rad * 8;
        float2 off = float2(cos(ang), sin(ang)) * R * dip;
        float zz = DepthMap.Load(int3(clamp(p + int2(off), 0, lim), 0)).r;
        if (zz >= 1) continue;
        float dd = (.5 - zz) * 300 - d;
        sum += saturate((dd - .25 - R * .16) / (R * .7)) * saturate(1 - (dd - 9) / 14);
    }
    float o = saturate(1 - sum / 14 * 1.35);
    return float4(lerp(float3(.10, .07, .05), 1, o), 1);
}

float4 BrightPs(Full i) : SV_Target
{
    float2 t = 1 / (Screen.xy * Screen.w);
    float4 s = 0;
    [unroll] for (int y = -1; y <= 1; y += 2) [unroll] for (int x = -1; x <= 1; x += 2)
    {
        float4 c = Source.SampleLevel(Clamp, i.uv + float2(x, y) * t * Screen.w * .5, 0);
        c.rgb = min(c.rgb, 24); c.rgb /= 1 + max(c.r, max(c.g, c.b)) * .12;
        s += c;
    }
    s *= .25;
    float l = max(s.r, max(s.g, s.b));
    s.rgb *= smoothstep(.55, 2.2, l);
    return s;
}

float4 DownPs(Full i) : SV_Target
{
    float w, h; Source.GetDimensions(w, h); float2 t = 1 / float2(w, h);
    float4 s = Source.SampleLevel(Clamp, i.uv, 0) * .25;
    s += (Source.SampleLevel(Clamp, i.uv + t * float2(1, 1), 0) + Source.SampleLevel(Clamp, i.uv + t * float2(-1, 1), 0)
        + Source.SampleLevel(Clamp, i.uv + t * float2(1, -1), 0) + Source.SampleLevel(Clamp, i.uv + t * float2(-1, -1), 0)) * .1875;
    return s;
}

float4 UpPs(Full i) : SV_Target
{
    float w, h; Source.GetDimensions(w, h); float2 t = 1 / float2(w, h);
    float4 s = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
        s += Source.SampleLevel(Clamp, i.uv + t * float2(x, y), 0) * ((2 - abs(x)) * (2 - abs(y))) / 16.0;
    return float4(s.rgb * .8, 0);
}

float3 Film(float3 x)
{
    // ACES fitted (Hill): highlights go to cream white, as the lamps do in the film
    x = mul(float3x3(.59719, .35458, .04823, .07600, .90834, .01566, .02840, .13383, .83777), x);
    x = (x * (x + .0245786) - .000090537) / (x * (.983729 * x + .4329510) + .238081);
    return saturate(mul(float3x3(1.60475, -.53108, -.07367, -.10208, 1.10813, -.00605, -.00327, -.07276, 1.07602), x));
}

float4 ShowPs(Full i) : SV_Target
{
    int ss = (int)(Screen.w + .5); int2 p = int2(i.pos.xy) * ss;
    float4 c = 0; float wsum = 0, cover = 0;
    for (int y = 0; y < ss; y++) for (int x = 0; x < ss; x++)
    {
        float4 s = Source.Load(int3(p + int2(x, y), 0));
        float w = 1 / (1 + max(s.r, max(s.g, s.b)));
        c.rgb += s.rgb * w; wsum += w; cover += saturate(s.a);
    }
    c.rgb /= wsum; cover /= ss * ss;
    float2 q = float2(i.uv.x * Dock.w, (1 - i.uv.y) * Screen.y / Screen.z);     // dips, y up

    float4 g = Glow.SampleLevel(Clamp, i.uv, 0);
    float3 light = g.rgb * .13;

    // the beam that leaves the lens, and the bubble of light it folds round the traveller's seat (the dock)
    float mid = (Dock.x + Dock.y) * .5;
    float side = q.x < mid ? 1 : -1;
    float hub = q.x < mid ? Hub.x : Hub.y;
    float along = (q.x - hub) * side;                      // towards the dock
    float ch = Wing.w;
    float hy = Hub.z * Cam.y + Cam.w;
    float3 cold = lerp(float3(1, .80, .52), float3(.62, .82, 1.25), saturate(ch * 1.5));
    float core = Hub.w * Hub.w;
    float yy = q.y - hy;
    float flick = .85 + .15 * Noise(KeyTint.w * 19);
    float bw = 2.0 + 1.6 * ch;
    float beam = (exp(-yy * yy / (bw * bw)) + .22 * exp(-abs(yy) / 7)) * smoothstep(-2, 5, along) * exp(-max(along, 0) / 60);
    light += cold * beam * core * 1.7 * flick;
    float star = exp(-(along * along + yy * yy) / 40) * 1.4 + exp(-abs(yy) * .9 - abs(along) * .03) * .30;
    light += cold * star * core * flick;
    float R = Dock.z;
    float arc = length(float2(along - 8, yy * .92)) - R;
    float wob = Noise2(float2(yy * .10 + KeyTint.w * .7, KeyTint.w * .5)) * .7 + .5;
    float shell = exp(-arc * arc / 2.6) * .5 + exp(-abs(arc) / 5) * .16;
    float caust = pow(Noise2(float2(atan2(yy, along) * 5 + KeyTint.w * .9, arc * .16 - KeyTint.w * .6)), 3);
    light += cold * (shell * wob + caust * .35 * smoothstep(0, -10, arc)) * ch * ch * .75 * smoothstep(-R - 6, -R + 12, along + R * .25);

    // tone the machine and its light together, so glow over brass burns out and does not wash
    float a0 = max(cover, .0001);
    float3 col = Film((c.rgb + light) * .92);
    float lum = max(col.r, max(col.g, col.b));
    // light over the bare wallpaper is only as opaque as it is bright
    float alpha = max(cover, saturate(lum * 1.05));
    // the soft shadow the machine lays on what is behind it
    float sh = Wide.SampleLevel(Clamp, i.uv - float2(.0008, .05), 0).a;
    alpha = max(alpha, alpha + (1 - alpha) * saturate(sh) * .42);

    float fade = Misc.x;
    fade *= smoothstep(0, 26, q.x) * smoothstep(0, 26, Dock.w - q.x) * smoothstep(0, .045, i.uv.y);
    float inDock = min(q.x - Dock.x, Dock.y - q.x);
    fade *= lerp(1, .30, smoothstep(-2, 10, inDock));
    float dither = (Hash(i.pos.xy) - .5) / 255;
    return float4(saturate(pow(col, 1 / 2.2) + dither) * fade, alpha * fade);
}
