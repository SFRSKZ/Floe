using Floe.App.Effects.Gpu;
using Color = System.Windows.Media.Color;

namespace SceneLab.Scenes;

/// <summary>
/// Echo Trace ("Yankı izi"), after the amber stage screen of a 2026 awards show: on each side of the dock a hard,
/// angular neon stroke, and behind it the stroke's own last half second laid down as a stack of parallel copies that
/// slide out and down from the dock, gold turning to orange and ember red as they age. The copies are the history,
/// so the stack is a ribbon swept by how the stroke moved: a still stroke leaves tight parallel rules, a kick that
/// throws the stroke into a new shape fans them open.
/// <para>
/// Not a still illustration (the stroke follows the bands, a kick re-draws it, the stack slides with the level);
/// not blind to the dock gap (each side is its own stroke, anchored under the dock edge and running out to the end
/// of the strip, the stack slides away from the dock); not unmeasured (band under each corner = how far that corner
/// swings, kick = a new stroke, snare = a hot white flash that stays in the copies it was laid into, level = how fast
/// the stack slides); not decorated (one stroke and its copies per side, nothing else). Silence: the clock is the
/// level, so the stroke, the stack and the slide all stop where they are; the frozen ribbon is the skeleton.
/// </para>
/// <para>
/// Light is authored in linear HDR (overlapping copies add up) and resolved through ACES and an sRGB encode; no blur,
/// no bloom: the glow of the stage screen comes from the density of the copies alone. A dark backing under every line
/// keeps the amber readable over a bright wallpaper. Port note: y runs down from the top row here as in the app; the
/// stack slides towards +y (down). Nothing else assumes a direction.
/// </para>
/// </summary>
[SceneDoc("Echo Trace: angular amber stroke per side, its last half second stacked as sliding parallel copies")]
public sealed class EchoTrace : FeedbackGpuScene
{
    private const int Corners = 8;               // corners per stroke, per side
    private const int Copies = 22;                // history snapshots behind the live stroke
    private const int Snapshot = 36;              // floats per snapshot: 2 sides x 8 corner slots x (x, y), heat, pad
    private const int HistAt = 28;                // where the snapshots start in Data
    private const int ConstantFloats = HistAt + ((Copies + 1) * Snapshot); // 712, a multiple of 4

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xB8, 0x2E);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x5C, 0x14);
    private static readonly Color Deep = Color.FromRgb(0xB4, 0x16, 0x1C);

    // [0] is the live stroke, [1..Copies] the history, newest first
    private readonly float[][] _snaps = new float[Copies + 1][];
    private readonly float[] _target = new float[2 * 8 * 2];
    private readonly float[] _jitter = new float[2 * 8 * 2];
    private readonly Random _random = new(7);
    private float _phase;     // 0..1 between two snapshots: the stack slides by this fraction of a step
    private float _heat;      // the snare's white flash, decaying
    private float _gate;      // 0 in silence, 1 with music: everything that moves is scaled by it
    private int _parity;      // which corners swing up; a kick may flip it
    private readonly int[] _spike = new int[2];       // the corner thrown out to a spike, per side
    private readonly float[] _spikeUp = new float[2]; // and which way

    public EchoTrace() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
    {
        for (int k = 0; k <= Copies; k++) _snaps[k] = new float[Snapshot];
        Reseed();
        Targets(null);
        Array.Copy(_target, _snaps[0], _target.Length);
        for (int k = 1; k <= Copies; k++) Array.Copy(_snaps[0], _snaps[k], Snapshot);
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, 0.1f);
        var audio = frame.Audio;
        float level = Math.Clamp(audio.Level, 0f, 1f);
        // the one clock: silence stops everything where it is
        float gateTarget = Math.Clamp((level - 0.01f) * 12f, 0f, 1f);
        _gate += (gateTarget - _gate) * (1 - MathF.Exp(-dt * 25f));
        if (_gate < 0.02f && gateTarget == 0f) _gate = 0f;

        if (Beat.Hit)
        {
            if (Beat.Snare) _heat = 1f;
            else Reseed();
        }
        _heat *= MathF.Exp(-dt * 5f);

        Targets(audio.Bands);
        // the live stroke chases its corners: fast enough that a kick reads as one sharp throw
        float follow = 1 - MathF.Exp(-dt * 22f * _gate);
        var live = _snaps[0];
        for (int i = 0; i < _target.Length; i++) live[i] += (_target[i] - live[i]) * follow;
        live[32] = _heat;

        // the stack: ~20 copies a second, a little faster with more level
        _phase += dt * _gate * (16f + (14f * level));
        while (_phase >= 1f)
        {
            _phase -= 1f;
            var oldest = _snaps[Copies];
            for (int k = Copies; k > 1; k--) _snaps[k] = _snaps[k - 1];
            Array.Copy(live, oldest, Snapshot);
            _snaps[1] = oldest;
        }
    }

    /// <summary>
    /// A new stroke, scribbled like a signature: every corner gets its own height, one corner per side is thrown
    /// out to a spike, and the corners slide along the side so no two strokes share a rhythm.
    /// </summary>
    private void Reseed()
    {
        for (int i = 0; i < _jitter.Length; i += 2)
        {
            _jitter[i] = ((float)_random.NextDouble() - 0.5f) * 0.11f;      // along the side
            _jitter[i + 1] = ((float)_random.NextDouble() - 0.5f) * 0.62f;  // across the strip
        }
        for (int side = 0; side < 2; side++)
        {
            _spike[side] = 1 + _random.Next(Corners - 2);
            _spikeUp[side] = _random.NextDouble() < 0.5 ? -1f : 1f;
        }
        if (_random.NextDouble() < 0.5) _parity ^= 1;
    }

    /// <summary>Where each corner wants to be: the stroke's own shape, pushed further by the band under it.</summary>
    private void Targets(float[]? bands)
    {
        for (int side = 0; side < 2; side++)
        {
            for (int i = 0; i < Corners; i++)
            {
                int at = (side * 8 + i) * 2;   // 8 slots per side, as the shader reads them
                float s = -0.05f + (i * 1.12f / (Corners - 1));
                float band = 0f;
                if (bands is { Length: > 0 })
                {
                    // near the dock the low end, out at the ends the top
                    float u = Math.Clamp(0.04f + (s * 0.8f), 0f, 1f) * (bands.Length - 1);
                    int b = (int)u;
                    band = bands[b] + ((bands[Math.Min(b + 1, bands.Length - 1)] - bands[b]) * (u - b));
                }
                band = Math.Clamp(band, 0f, 1f);
                float sign = ((i + _parity + side) & 1) == 0 ? -1f : 1f;
                float y = 0.5f + (_jitter[at + 1] * (0.55f + (0.45f * band))) + (sign * 0.13f * band);
                if (i == _spike[side]) y = 0.5f + (_spikeUp[side] * (0.2f + (0.24f * band)));
                _target[at] = s + _jitter[at];
                _target[at + 1] = Math.Clamp(y, 0.07f, 0.93f);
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
        d[6] = _phase;
        d[7] = _heat;
        d[8] = 3.0f;   // a copy's step out from the dock, dip
        d[9] = 1.5f;   // and down, dip
        d[10] = Copies;
        d[11] = 0f;
        var gold = Lead(Gold);
        Put(12, Mix(gold, Color.FromRgb(0xFF, 0xF2, 0x90), 0.6f));
        Put(16, gold);
        Put(20, Ember);
        Put(24, Deep);
        for (int k = 0; k <= Copies; k++) Array.Copy(_snaps[k], 0, d, HistAt + (k * Snapshot), Snapshot);
    }

    private const string Shared = """
        cbuffer Echo : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float DockL;
            float DockR;
            float Phase;
            float Heat;
            float2 Step;
            float Count;
            float Pad0;
            float4 Core;
            float4 Gold;
            float4 Ember;
            float4 Deep;
            float4 Hist[207];
        };
        static const float4 Bands[6] = { float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0) };

        """ + ShaderHelpers;

    private const string FieldPs = """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            return float4(0, 0, 0, 0);
        }
        """;

    private const string ShowPs = """

        // corner i of side s in snapshot k, as (along the side 0..1, across the strip 0..1)
        float2 Corner(int k, int s, int i)
        {
            float4 q = Hist[(k * 9) + (s * 4) + (i >> 1)];
            return (i & 1) == 0 ? q.xy : q.zw;
        }

        float2 ToPixel(int s, float2 v)
        {
            float x = s == 0 ? DockL * Size.x * (1 - v.x) : (DockR + ((1 - DockR) * v.x)) * Size.x;
            return float2(x, v.y * Size.y);
        }

        float Segment(float2 p, float2 a, float2 b)
        {
            float2 pa = p - a;
            float2 ba = b - a;
            float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-4));
            return length(pa - (ba * h));
        }

        float3 Aces(float3 x)
        {
            return saturate((x * ((2.51 * x) + 0.03)) / ((x * ((2.43 * x) + 0.59)) + 0.14));
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            int s = p.x < (0.5 * (DockL + DockR) * Size.x) ? 0 : 1;
            float2 slide = float2((s == 0 ? -1 : 1) * Step.x, Step.y) * Dip;

            float3 light = 0;
            float back = 0;
            [loop]
            for (int k = 0; k <= 22; k++)
            {
                float age = k == 0 ? 0 : (k - 1) + Phase;
                if (age >= Count) break;
                float2 q = p - (slide * age);

                float d = 1e9;
                float2 a = ToPixel(s, Corner(k, s, 0));
                [unroll]
                for (int i = 1; i < 8; i++)
                {
                    float2 b = ToPixel(s, Corner(k, s, i));
                    d = min(d, Segment(q, a, b));
                    a = b;
                }

                float t = age / Count;
                float hw = (k == 0 ? 1.15 : 0.55) * Dip;
                float cover = saturate(hw + 0.5 - d);          // analytic 1 px edge, no blur
                float fall = k == 0 ? 1 : pow(saturate(1 - t), 1.3);
                float heat = Hist[(k * 9) + 8].x;

                float3 colour;
                if (k == 0)
                {
                    colour = lerp(Core.rgb, float3(1, 1, 1), 0.55 * heat) * (1.7 + (2.2 * heat));
                }
                else
                {
                    colour = lerp(Gold.rgb, Ember.rgb, saturate(t * 1.8));
                    colour = lerp(colour, Deep.rgb, saturate((t * 1.8) - 0.8));
                    colour = lerp(colour, float3(1, 0.93, 0.8), 0.6 * heat) * (0.95 + (1.6 * heat));
                }
                light += colour * cover * fall;
                // the dark backing: a 1 px rim on the live stroke, a softer band under the copies
                float rim = k == 0 ? 1.0 * Dip : 1.6 * Dip;
                back = max(back, saturate(hw + rim + 0.5 - d) * (k == 0 ? 1 : 0.75 * fall));
            }

            float3 colour = pow(Aces(light * 0.85), 1 / 2.2);
            float alpha = max(back * 0.62, max(colour.r, max(colour.g, colour.b)));
            return float4(colour * Fade, alpha * Fade);
        }
        """;
}
