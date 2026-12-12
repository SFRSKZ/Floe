using Floe.App.Effects.Gpu;
using Color = System.Windows.Media.Color;

namespace SceneLab.Scenes;

/// <summary>
/// Strand Ribbon ("Tel kurdele"), after the amber stage screen of a 2026 awards show: on each side of the dock two
/// ribbons woven from parallel hair-fine strands, seen side-on as they twist. Where a ribbon turns edge-on its strands
/// crowd into one bright crease; its front face is gold, its back ember red. Every kick sends a flip down the ribbon,
/// out from the dock: behind the front the ribbon has turned over, so each beat runs away from the dock as a moving
/// crease and leaves the other face showing.
/// <para>
/// Not a still illustration (the ribbons drift with the level, swell with the bass, flip on the kick); not blind to
/// the dock gap (each side is its own pair of ribbons, born under the dock edge, and every flip travels outward); not
/// unmeasured (level = drift, bass = how far and how wide the ribbons swing, mid = how tightly they twist, kick = a
/// flip, snare = a white flash along the strands, treble = single strands glinting); not decorated (two ribbons a
/// side). Silence: the clock is the level, so the ribbons, a flip in flight and the glints all stop where they are.
/// </para>
/// <para>
/// Linear HDR, ACES, sRGB encode; no blur, no bloom: the crease is bright because its strands are packed, not because
/// it is smeared. Port note: y runs down from the top row here as in the app; nothing assumes a direction.
/// </para>
/// </summary>
[SceneDoc("Strand Ribbon: twisting ribbons of parallel strands, every kick flips them outward from the dock")]
public sealed class StrandRibbon : FeedbackGpuScene
{
    private const int ConstantFloats = 64;
    private const int MaxFlips = 8;
    private const float FlipSpeed = 1.15f;   // side lengths per second at full level

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xA0, 0x1E);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x5C, 0x14);
    private static readonly Color Deep = Color.FromRgb(0xB4, 0x16, 0x1C);

    private readonly float[] _flips = new float[MaxFlips]; // flip fronts, in side lengths; < 0 = none
    private float _clock, _gate, _bass, _mid, _heat, _turned;

    public StrandRibbon() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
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
        _heat *= MathF.Exp(-dt * 4.5f);

        if (Beat.Hit)
        {
            if (Beat.Snare) _heat = 1f;
            else
            {
                int free = Array.FindIndex(_flips, f => f < 0f);
                if (free >= 0) _flips[free] = -0.05f + 1e-4f; // starts under the dock edge
            }
        }

        for (int i = 0; i < MaxFlips; i++)
        {
            if (_flips[i] < -0.06f) continue;
            _flips[i] += run * FlipSpeed;
            if (_flips[i] > 1.25f)
            {
                // the flip has run off the end: the whole ribbon is now turned over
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
        d[11] = Math.Clamp(frame.Audio.Treble, 0f, 1f) * _gate;
        for (int i = 0; i < MaxFlips; i++) d[12 + i] = _flips[i];
        var gold = Lead(Gold);
        Put(20, Mix(gold, Color.FromRgb(0xFF, 0xF2, 0x90), 0.6f));
        Put(24, gold);
        Put(28, Ember);
        Put(32, Deep);
        d[36] = d[37] = d[38] = d[39] = 0f;
        PutBands(40, frame);
    }

    private const string Shared = """
        cbuffer Ribbon : register(b0)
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
            float4 Flips[2];
            float4 Core;
            float4 Gold;
            float4 Ember;
            float4 Deep;
            float4 Pad1;
            float4 Bands[6];
        };

        """ + ShaderHelpers;

    private const string FieldPs = """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            return float4(0, 0, 0, 0);
        }
        """;

    private const string ShowPs = """

        static const float Strands = 13;

        float3 Aces(float3 x)
        {
            return saturate((x * ((2.51 * x) + 0.03)) / ((x * ((2.43 * x) + 0.59)) + 0.14));
        }

        // along the side: 0 under the dock edge, 1 at the end of the strip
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
            int side = p.x < (0.5 * (DockL + DockR) * Size.x) ? 0 : 1;
            float sideLength = side == 0 ? DockL * Size.x : (1 - DockR) * Size.x;
            float s = Along(side, p.x);
            float ds = 1 / sideLength;                     // one pixel, in side lengths
            if (s < -0.02) return 0;

            float3 light = 0;
            float back = 0;
            [unroll]
            for (int r = 0; r < 2; r++)
            {
                float hh = (r == 0 ? 0.2 : 0.12) * Size.y * (0.75 + (0.5 * Bass));
                float y0 = Spine(s, r) * Size.y;
                float y1 = Spine(s + ds, r) * Size.y;
                float c0 = cos(Twist(s, r));
                float c1 = cos(Twist(s + ds, r));

                // the strands are y0 + v * half * c0 for v in -1..1; find the nearest two
                float span = hh * c0;
                float v = (p.y - y0) / (abs(span) > 1e-3 ? span : 1e-3);
                float j0 = clamp(floor(((v + 1) * 0.5) * (Strands - 1)), 0, Strands - 1);
                [unroll]
                for (int k = 0; k < 2; k++)
                {
                    float j = min(j0 + k, Strands - 1);
                    float vj = ((2 * j) / (Strands - 1)) - 1;
                    float yj = y0 + (vj * hh * c0);
                    float slope = (y1 + (vj * hh * c1)) - yj;   // per pixel
                    float d = abs(p.y - yj) / sqrt(1 + (slope * slope));
                    bool rail = j < 0.5 || j > Strands - 1.5;
                    float hw = (rail ? 0.75 : 0.42) * Dip;
                    float cover = saturate(hw + 0.5 - d);

                    // front gold, back ember; a crease (edge-on) packs the strands and burns brighter
                    float face = c0;
                    float3 colour = face > 0 ? lerp(Gold.rgb, Core.rgb, 0.5 * smoothstep(0.45, 0.0, face))
                                             : lerp(Ember.rgb, Deep.rgb, 0.75 * smoothstep(-0.35, -1.0, face));
                    float glint = 1 + (Glint * 1.8 * step(0.93, Hash(float2(j + (r * 31), floor(Clock * 9)))));
                    float energy = (rail ? 1.0 : 0.5) * (r == 0 ? 1 : 0.7) * glint;
                    energy *= 1 + (0.35 * Band(saturate(s)));
                    colour = lerp(colour, float3(1, 0.95, 0.82), 0.18 * Heat) * (1 + (0.45 * Heat));
                    // the ribbon fades out as it runs off the end of the strip
                    float tail = 1 - smoothstep(0.85, 1.05, s);
                    light += colour * cover * energy * tail;
                }
                float inside = step(abs(p.y - y0), abs(span) + (1.5 * Dip));
                back = max(back, inside * (1 - smoothstep(0.85, 1.05, s)));
            }

            float3 colour = pow(Aces(light * 0.8), 1 / 2.2);
            float alpha = max(back * 0.55, max(colour.r, max(colour.g, colour.b)));
            return float4(colour * Fade, alpha * Fade);
        }
        """;
}
