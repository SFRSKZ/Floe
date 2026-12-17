// The 1982 dock seen through a Sony Trinitron: an aperture grille of RGB phosphor stripes, scanlines that crawl and
// roll, the red and blue guns out of register, and 35 mm halation, red light bleeding round whatever is bright.
sampler2D Input : register(s0);
float Time : register(c0);
float2 Box : register(c1);   // size in px
float Amount : register(c2); // 0..1
float Pulse : register(c3);  // 0..1, a click: the picture degausses

float4 Tap(float2 uv) { return tex2D(Input, uv); }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float t = Time;
    float2 sz = Box;
    float k = Amount;
    float2 one = 1.0 / sz;

    // a click degausses the picture: rows tear sideways, the picture shivers up and down, the guns fly apart and the phosphor flares
    float p = Pulse;
    float band = floor(uv.y * sz.y / 5.0) + floor(t * 40.0);
    float torn = frac(sin(band * 12.9898) * 43758.5453);
    float tear = (torn > 0.62 ? (torn - 0.8) : 0.0) * 0.045 * p;
    uv = float2(uv.x + tear, uv.y + 0.006 * p * sin(t * 90.0));
    float2 px = uv * sz;

    // guns out of register: red leans left, blue right, more towards the edges, breathing slowly
    float edge = (uv.x - 0.5) * 2.0;
    float drift = 1.1 + 0.5 * sin(t * 0.7) + 0.9 * edge + 9.0 * p;
    float4 cr = Tap(uv - float2(drift * one.x * k, 0));
    float4 cg = Tap(uv);
    float4 cb = Tap(uv + float2(drift * one.x * k, 0));
    float3 rgb = float3(cr.r, cg.g, cb.b);
    float a = max(cg.a, max(cr.a, cb.a));

    // halation: warm bloom from the bright parts, wide and faint
    float3 halo = 0;
    [unroll] for (int i = 0; i < 8; i++)
    {
        float an = 0.785398 * i;
        float2 d = float2(cos(an), sin(an));
        halo += max(Tap(uv + d * one * 5.0).rgb - 0.55, 0);
        halo += max(Tap(uv + d * one * 11.0).rgb - 0.55, 0) * 0.6;
    }
    halo *= 0.045 * k;
    float3 warm = float3(halo.r * 1.25 + halo.g * 0.35, halo.g * 0.45 + halo.r * 0.12, halo.b * 0.25);
    rgb += warm;
    a = max(a, saturate(dot(warm, float3(0.5, 0.4, 0.2)) * 1.4));

    // scanlines: one dark gap every three rows, the pattern creeping down, plus a slow soft hum bar rolling up
    float row = px.y / 3.0 - t * 0.9;
    float scan = 0.5 + 0.5 * cos(row * 6.2831853);
    float roll = 0.5 + 0.5 * cos((uv.y + t * 0.07) * 6.2831853 * 1.0);
    float lines = 1.0 - k * (0.22 * (1.0 - scan) + 0.05 * roll);

    // aperture grille: red, green, blue phosphor stripes, three pixels to the triad
    float c = fmod(floor(px.x), 3.0);
    float3 mask = float3(c < 0.5 ? 1.0 : 0.72, (c > 0.5 && c < 1.5) ? 1.0 : 0.72, c > 1.5 ? 1.0 : 0.72);
    mask = lerp(1.0.xxx, mask, 0.55 * k);

    rgb *= lines * mask;
    // the gun that lights the phosphor adds a hair of its own flicker
    rgb *= 1.0 + 0.012 * k * sin(t * 61.0) + 0.45 * p;

    return float4(rgb, a);
}
