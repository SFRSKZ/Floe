using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// Aldecaldos: the nomad clan's Badlands convoy, seen as a dust strip for the music. An ember horizon over dark
/// dunes, stitched leather bands along the top and bottom edges, and a line of head and tail lights crossing the
/// wash below the horizon.
/// <list type="bullet">
/// <item>each convoy light rides one of the 24 bands, so the line lights unevenly with the song;</item>
/// <item>a kick sends a slow ripple down the convoy, a snare whitens the whole strip for a moment;</item>
/// <item>drifting bone-coloured dust motes keep the wasteland alive between hits;</item>
/// <item>in silence nothing is dark: the lights stay as a dim ember line, so the skeleton is always there.</item>
/// </list>
/// The clan's own palette (ember, clan red, gold, dust, sand, bone) is fixed, so the theme is not used.
/// y is down as in the app; the output is premultiplied.
/// </summary>
public sealed class AldecaldosGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 64;

    // the clan's own colours: another theme's cyan would not be the Aldecaldos, so the theme is not used
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x6A, 0x1A);
    private static readonly Color ClanRed = Color.FromRgb(0xE0, 0x22, 0x14);
    private static readonly Color Gold = Color.FromRgb(0xFF, 0xC2, 0x4A);
    private static readonly Color Dust = Color.FromRgb(0x0A, 0x07, 0x05);
    private static readonly Color Sand = Color.FromRgb(0x3A, 0x2A, 0x18);
    private static readonly Color Bone = Color.FromRgb(0xF2, 0xE6, 0xD0);

    private float _time;
    private float _level, _bass, _treble, _park;
    private float _kickAge = 9, _snareAge = 9, _rippleAge = 9;
    private float _kick, _flash, _kickVal;

    public AldecaldosGpuScene() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var audio = frame.Audio;

        _time += dt;

        // slow, smooth followers: the strip should never chatter with the analyser's frame steps
        _level += (Math.Clamp(audio.Level, 0, 1) - _level) * (1f - MathF.Exp(-dt * 8f));
        _bass += (Math.Clamp(audio.Bass, 0, 1) - _bass) * (1f - MathF.Exp(-dt * 6f));
        _treble += (Math.Clamp(audio.Treble, 0, 1) - _treble) * (1f - MathF.Exp(-dt * 10f));

        // the parked convoy: lit while there is a song, dimmed but never out when it stops
        _park += ((audio.Level > .01f ? 1f : .8f) - _park) * (1f - MathF.Exp(-dt * 2f));

        _kickAge += dt;
        _snareAge += dt;
        _rippleAge += dt;
        if (Beat.Hit)
        {
            if (Beat.Snare)
            {
                _snareAge = 0;
                _flash = 1f;
            }
            else
            {
                _kickAge = 0;
                _kick = Math.Clamp(.45f + audio.Bass, 0f, 1f);
                _rippleAge = 0;
            }
        }

        _kick *= MathF.Exp(-dt * 5.5f);
        _flash *= MathF.Exp(-dt * 9f);
        _kickVal = MathF.Exp(-_kickAge * 5.5f) * _kick;
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _time;
        d[5] = _level;
        d[6] = _bass;
        d[7] = _treble;
        d[8] = _kickVal;
        d[9] = MathF.Exp(-_snareAge * 11f);
        d[10] = _flash;
        d[11] = _rippleAge;
        d[12] = .35f + _level;
        d[13] = _park;
        d[14] = 0f;
        d[15] = 0f;
        PutBands(16, frame);
        Put(40, Ember);
        Put(44, ClanRed);
        Put(48, Gold);
        Put(52, Dust);
        Put(56, Sand);
        Put(60, Bone);
    }

    private const string Shared = """
        cbuffer Aldecaldos : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Time;
            float Level;
            float Bass;
            float Treble;
            float Kick;
            float Snare;
            float Flash;
            float RippleAge;
            float DustAmt;
            float Park;
            float Pad0;
            float Pad1;
            float4 Bands[6];
            float4 EmberCol;
            float4 ClanRedCol;
            float4 GoldCol;
            float4 DustCol;
            float4 SandCol;
            float4 BoneCol;
        };

        """ + ShaderHelpers;

    private const string FieldPs = """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            float2 uv = p / Size;
            float W = Size.x;
            float H = Size.y;
            float t = Time;

            // --- dusty wasteland background ---
            float3 col = lerp(float3(0.030, 0.022, 0.018), DustCol.rgb + float3(0.045, 0.030, 0.020), uv.y);
            float bgA = 0.34;

            // horizon glow
            float horizonY = H * 0.66;
            float dyH = (p.y - horizonY) / max(H * 0.20, 1.0);
            col += EmberCol.rgb * 0.10 * exp(-dyH * dyH);

            // sand horizon and its dunes
            float dune = horizonY + sin(p.x * 0.011 + 1.3) * H * 0.025 + sin(p.x * 0.027 + 0.4) * H * 0.015;
            float sandMask = smoothstep(dune - 1.0, dune + 1.0, p.y);
            col = lerp(col, lerp(DustCol.rgb, SandCol.rgb, 0.55), sandMask * 0.80);
            col *= lerp(1.0, 0.86, sandMask);
            // a dark haze low and high keeps the eye on the middle
            col *= lerp(0.80, 1.0, smoothstep(0.0, H * 0.5, p.y));

            // --- drifting dust motes ---
            float dustAcc = 0.0;
            [unroll] for (int k = 0; k < 2; k++)
            {
                float sc = 9.0 + k * 6.0;
                float dir = (k == 0) ? 1.0 : -1.0;
                float2 q = (p / max(H * 0.5, 8.0) * sc) + float2(t * (0.25 + 0.15 * k) * dir, 0.0);
                float2 cell = floor(q);
                float2 f = frac(q) - 0.5;
                float rnd = Hash(cell + float2(7.0, 13.0) * (k + 1));
                float pick = smoothstep(0.86, 1.0, rnd);
                dustAcc += (1.0 - smoothstep(0.0, 0.45, length(f))) * pick;
            }
            col += BoneCol.rgb * dustAcc * 0.22 * DustAmt;

            // --- stitched leather band along the top and bottom edges ---
            float bandH = max(3.0, H * 0.085);
            float topBand = saturate(1.0 - (p.y / bandH));
            float botBand = saturate(1.0 - ((H - p.y) / bandH));
            float stitch = saturate(topBand + botBand);
            col = lerp(col, SandCol.rgb * 0.5, stitch * 0.5);
            float dash = step(0.5, frac(p.x / max(bandH, 4.0)));
            float stitchLine = stitch * dash * 0.8;
            col += EmberCol.rgb * stitchLine * (0.5 + Level);

            // --- the clan convoy: pairs of head and tail lights crossing the wash ---
            float laneY = horizonY + H * 0.05;
            float headAcc = 0.0;
            float tailAcc = 0.0;
            float convoySpeed = 0.09 + 0.05 * Level;
            float margin = H * 0.6;
            [unroll] for (int i = 0; i < 8; i++)
            {
                float phase = frac(t * convoySpeed + float(i) * 0.125);
                float x = phase * (W + 2.0 * margin) - margin;
                float bandVal = Band(float(i) * 0.125 + 0.5);
                float lit = saturate(0.22 + bandVal * 0.9);
                // kick ripple
                float rip = exp(-RippleAge * 3.0) * saturate(1.0 - RippleAge)
                          * (0.5 + 0.5 * sin(x * 0.02 - RippleAge * 14.0));
                lit = saturate(lit + rip * 0.8 + Snare * 0.7 + Flash * 0.5 + Kick * 0.4);
                float size = max(1.5, H * 0.035) * (0.8 + 0.5 * lit);
                float inv = 1.0 / max(size, 1.0);
                float dyv = (p.y - laneY) * inv;
                float dxH = (p.x - (x - size * 1.4)) * inv;
                float dxT = (p.x - (x + size * 1.4)) * inv;
                float head = exp(-(dxH * dxH + dyv * dyv));
                float tail = exp(-(dxT * dxT + dyv * dyv));
                headAcc += head * lit;
                tailAcc += tail * lit;
            }
            col += EmberCol.rgb * headAcc * 1.1;
            col += ClanRedCol.rgb * tailAcc * 1.1;
            col += BoneCol.rgb * Flash * 0.15;

            // --- alpha: the strip fades at its ends and at the top and bottom ---
            float edgeX = smoothstep(0.0, W * 0.03, p.x) * (1.0 - smoothstep(W * 0.97, W, p.x));
            float edgeY = smoothstep(0.0, H * 0.14, p.y) * (1.0 - smoothstep(H * 0.72, H, p.y));
            float edge = edgeX * edgeY;

            float a = saturate((bgA + stitch * 0.4 + headAcc + tailAcc + dustAcc * 0.3 + stitchLine) * edge);
            return float4(saturate(col) * a, a);
        }
        """;

    private const string ShowPs = """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            return Last.Load(int3((int2)position.xy, 0)) * Fade;
        }
        """;
}
