using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// Ribbon Glass ("Kurdele cam"): the same amber screen and reeded glass as <see cref="NeonGlassGpuScene"/>, but behind the glass
/// on each side of the dock two ribbons woven from parallel hair-fine strands twist, front gold and back ember; where
/// a ribbon turns edge-on its strands crowd into a bright crease, and every kick sends a flip down the ribbon, out
/// from the dock. Bass = how far the ribbons swing and how hard the glass bends, mid = how tight they twist, kick = a
/// flip, snare = white heat along the strands, treble = single strands and rib edges glinting. Silence holds it all.
/// </summary>
public sealed class RibbonGlassGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 64;
    private const int MaxFlips = 8;
    private const float FlipSpeed = 1.15f;

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xA0, 0x1E);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x58, 0x12);
    private static readonly Color Deep = Color.FromRgb(0xA8, 0x18, 0x12);

    private readonly float[] _flips = new float[MaxFlips];
    private float _clock, _gate, _bass, _mid, _heat, _turned, _glint;

    public RibbonGlassGpuScene() : base(ConstantFloats, Shared + AmberGlass.Streaks + FieldPs, Shared + AmberGlass.Show)
    {
        Array.Fill(_flips, -1f);
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, 0.1f);
        var audio = frame.Audio;
        float level = Math.Clamp(audio.Level, 0f, 1f);
        float gateTarget = Math.Clamp((level - 0.01f) * 12f, 0f, 1f);
        _gate += (gateTarget - _gate) * (1 - MathF.Exp(-dt * 25f));
        if (_gate < 0.02f && gateTarget == 0f) _gate = 0f;
        float run = dt * _gate;

        _clock += run * (0.35f + (0.9f * level));
        _bass += (Math.Clamp(audio.Bass, 0f, 1f) - _bass) * (1 - MathF.Exp(-run * 9f));
        _mid += (Math.Clamp(audio.Mid, 0f, 1f) - _mid) * (1 - MathF.Exp(-run * 4f));
        _glint += ((Math.Clamp(audio.Treble, 0f, 1f) * _gate) - _glint) * (1 - MathF.Exp(-dt * 12f));
        _heat *= MathF.Exp(-dt * 4.5f);

        if (Beat.Hit)
        {
            if (Beat.Snare) _heat = 1f;
            else
            {
                int free = Array.FindIndex(_flips, f => f < 0f);
                if (free >= 0) _flips[free] = -0.05f + 1e-4f;
            }
        }

        for (int i = 0; i < MaxFlips; i++)
        {
            if (_flips[i] < -0.06f) continue;
            _flips[i] += run * FlipSpeed;
            if (_flips[i] > 1.25f)
            {
                _flips[i] = -1f;
                _turned += MathF.PI;
            }
        }
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        bool crown = frame.DockLeft >= frame.DockRight;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0f, 1f);
        d[4] = crown ? 0.5f : Math.Clamp(frame.DockLeft, 0.05f, 0.9f);
        d[5] = crown ? 0.5f : Math.Clamp(frame.DockRight, d[4] + 0.02f, 0.95f);
        d[6] = _clock;
        d[7] = _heat;
        d[8] = _bass;
        d[9] = _mid;
        d[10] = _turned % (2 * MathF.PI);
        d[11] = _glint;
        d[12] = _bass;   // the glass bends with the bass
        d[13] = d[14] = d[15] = 0f;
        for (int i = 0; i < MaxFlips; i++) d[16 + i] = _flips[i];
        var gold = Lead(Gold);
        Put(24, Mix(gold, Color.FromRgb(0xFF, 0xF0, 0x8C), 0.55f));
        Put(28, gold);
        Put(32, Ember);
        Put(36, Deep);
        PutBands(40, frame);
    }

    private const string Shared = """
        cbuffer RibbonGlass : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float DockL;
            float DockR;
            float Clock;
            float Heat;
            float Bass;
            float Mid;
            float Turned;
            float Glint;
            float Bend;
            float3 Pad0;
            float4 Flips[2];
            float4 Core;
            float4 Gold;
            float4 Ember;
            float4 Deep;
            float4 Bands[6];
        };

        """ + ShaderHelpers + AmberGlass.Aces;

    private const string FieldPs = """

        static const float Strands = 13;

        float Along(int side, float x)
        {
            return side == 0 ? 1 - (x / (DockL * Size.x)) : (x / Size.x - DockR) / (1 - DockR);
        }

        float Spine(float s, float r)
        {
            float swing = 0.12 + (0.2 * Bass);
            return 0.5 + (swing * ((0.75 * sin((s * 5.3) + (Clock * 1.3) + (r * 2.4))) + (0.4 * sin((s * 11.7) - (Clock * 0.9) + (r * 4.1)))));
        }

        float Twist(float s, float r)
        {
            float t = Turned + (r * 1.9) + (s * (3.4 + (4.0 * Mid))) + (Clock * 0.7);
            [unroll]
            for (int i = 0; i < 8; i++)
            {
                float f = Flips[i >> 2][i & 3];
                if (f > -0.06) t += 3.14159265 * (1 - smoothstep(f - 0.07, f + 0.07, s));
            }
            return t;
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            float3 light = Streaks(p);
            int side = p.x < (0.5 * (DockL + DockR) * Size.x) ? 0 : 1;
            float sideLength = side == 0 ? DockL * Size.x : (1 - DockR) * Size.x;
            float s = Along(side, p.x);
            float ds = 1 / sideLength;
            if (s < -0.02) return float4(light, 1);

            [unroll]
            for (int r = 0; r < 2; r++)
            {
                float hh = (r == 0 ? 0.2 : 0.12) * Size.y * (0.75 + (0.5 * Bass));
                float y0 = Spine(s, r) * Size.y;
                float y1 = Spine(s + ds, r) * Size.y;
                float c0 = cos(Twist(s, r));
                float c1 = cos(Twist(s + ds, r));
                float span = hh * c0;
                float v = (p.y - y0) / (abs(span) > 1e-3 ? span : 1e-3);
                float j0 = clamp(floor(((v + 1) * 0.5) * (Strands - 1)), 0, Strands - 1);
                [unroll]
                for (int k = 0; k < 2; k++)
                {
                    float j = min(j0 + k, Strands - 1);
                    float vj = ((2 * j) / (Strands - 1)) - 1;
                    float yj = y0 + (vj * hh * c0);
                    float slope = (y1 + (vj * hh * c1)) - yj;
                    float d = abs(p.y - yj) / sqrt(1 + (slope * slope));
                    bool rail = j < 0.5 || j > Strands - 1.5;
                    float hw = (rail ? 0.75 : 0.42) * Dip;
                    float cover = saturate(hw + 0.5 - d);
                    float face = c0;
                    float3 colour = face > 0 ? lerp(Gold.rgb, Core.rgb, 0.5 * smoothstep(0.45, 0.0, face))
                                             : lerp(Ember.rgb, Deep.rgb, 0.75 * smoothstep(-0.35, -1.0, face));
                    float glint = 1 + (Glint * 1.8 * step(0.93, Hash(float2(j + (r * 31), floor(Clock * 9)))));
                    float energy = (rail ? 0.85 : 0.42) * (r == 0 ? 1 : 0.7) * glint;
                    energy *= 1 + (0.35 * Band(saturate(s)));
                    colour = lerp(colour, float3(1, 0.95, 0.82), 0.18 * Heat) * (1 + (0.45 * Heat));
                    float tail = 1 - smoothstep(0.85, 1.05, s);
                    light += colour * cover * energy * tail;
                }
            }
            return float4(light, 1);
        }
        """;
}
