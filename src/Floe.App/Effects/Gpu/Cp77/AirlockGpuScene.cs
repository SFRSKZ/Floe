namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// Airlock ("Hava kilidi"): the chemical, iridescent light of the Blade Runner 2099 main titles. Seven slits of
/// white-hot light stand in the dark; each throws its spectrum to one side, blue and violet on the left, orange and
/// red on the right, the way light disperses through a film of oil. Every slit is a frequency band: it widens and
/// flares with its band, the spectrum fans out wider with the treble, and the kick breathes the whole strip. Fine
/// vertical streaks and film grain run through the light.
/// <para>
/// Bass = the slits lean slowly sideways; mid = they widen; treble = the spectrum fans out; kick = the white core
/// flares and the light's level rises. Silence: the clock stops with the sound, so the picture holds still.
/// </para>
/// </summary>
public sealed class AirlockGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 40;
    private const float Bloom = .70f;

    private readonly float[] _bands = new float[24];
    private float _bass, _mid, _treble, _level, _kick, _clock;

    public AirlockGpuScene() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, .0005f, .05f);
        var a = frame.Audio;
        for (int i = 0; i < _bands.Length; i++)
        {
            float target = MathF.Pow(Math.Clamp(a.Bands[i * a.Bands.Length / _bands.Length], 0, 1), 1.1f);
            float tau = target > _bands[i] ? .02f : .12f;
            _bands[i] += (target - _bands[i]) * (1 - MathF.Exp(-dt / tau));
        }

        _bass = Follow(_bass, a.Bass, dt, .04f, .35f);
        _mid = Follow(_mid, a.Mid, dt, .035f, .3f);
        _treble = Follow(_treble, a.Treble, dt, .025f, .22f);
        _level = Follow(_level, a.Level, dt, .05f, .4f);
        _kick = Math.Max(_kick * MathF.Exp(-dt / .24f), Math.Clamp(a.Kick, 0, 1));

        if (a.Level > .012f) _clock = (_clock + dt) % 1000f;
    }

    private static float Follow(float current, float target, float dt, float attack, float release)
    {
        float tau = target > current ? attack : release;
        return current + ((target - current) * (1 - MathF.Exp(-dt / tau)));
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = Math.Clamp(frame.DockLeft, 0, 1);
        d[5] = Math.Clamp(frame.DockRight, 0, 1);
        d[6] = _clock;
        d[7] = _level;
        d[8] = _bass;
        d[9] = _mid;
        d[10] = _treble;
        d[11] = _kick;
        d[12] = frame.DockLeft >= frame.DockRight ? 1 : 0;
        d[13] = Bloom;
        for (int i = 0; i < 24; i++) d[16 + i] = _bands[i];
    }

    private const string Shared = """
        cbuffer Airlock : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float DockLeft;
            float DockRight;
            float Clock;
            float Level;
            float Bass;
            float Mid;
            float Treble;
            float Kick;
            float Crown;
            float BloomAmount;
            float2 Pad;
            float4 Bands[6];
        };

        """ + ShaderHelpers + """

        float Hash12(float2 p)
        {
            uint2 q = (uint2)(int2)floor(p) * uint2(1597334673u, 3812015801u);
            uint n = (q.x ^ q.y) * 1597334673u;
            return (float)n * (1.0 / 4294967295.0);
        }

        """;

    private const string FieldPs = """

        static const float3 Blue = float3(0.10, 0.24, 1.00);
        static const float3 Violet = float3(0.46, 0.18, 0.95);
        static const float3 Orange = float3(1.00, 0.40, 0.08);
        static const float3 Red = float3(0.95, 0.10, 0.16);
        static const float3 Hot = float3(1.00, 0.94, 0.82);

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / Size;
            float x = uv.x;
            float v = uv.y;

            // the dock (or the taskbar's icons) is cut out and the two wings stretched to 0..1
            float vx = x;
            float gapEdge = 1.0;
            if (Crown < 0.5)
            {
                float l = DockLeft, r = DockRight;
                if (x > l && x < r) return float4(0, 0, 0, 0);
                float total = max(l + (1.0 - r), 0.05);
                vx = (x <= l ? x : l + (x - r)) / total;
                float edgePx = (x <= l ? (l - x) : (x - r)) * Size.x;
                gapEdge = smoothstep(0.0, 10.0 * Dip, edgePx);
            }

            // film streaks: thin vertical threads that shimmer slowly
            float thread = Hash12(float2(floor(position.x * 0.5), floor(Clock * 7.0)));
            float streak = 0.80 + 0.35 * thread;

            float3 lit = 0;
            [unroll] for (int i = 0; i < 5; i++)
            {
                float fi = (float)i;
                float side = (i % 2 == 0) ? 1.0 : -1.0;
                float center = 0.10 + fi * 0.20 + 0.018 * sin(Clock * (0.22 + fi * 0.07) + fi * 2.1) + 0.012 * Bass * side;
                float band = Band((fi * 5.2 + 2.0) / 31.0);
                float w = 0.0042 + 0.007 * band + 0.003 * Mid;
                float dx = (vx - center) / w * side;     // negative: the blue flank, positive: the warm flank

                float core = exp(-pow(abs(dx) * 2.0, 2.0));
                float fan = 1.0 + 0.9 * Treble;
                float blue = exp(-pow(max(-dx, 0.0) / (4.2 * fan), 1.3)) * (dx < 0 ? 1.0 : exp(-dx * dx * 3.0));
                float warm = exp(-pow(max(dx, 0.0) / (6.5 * fan), 1.3)) * (dx > 0 ? 1.0 : exp(-dx * dx * 3.0));

                float live = 0.30 + 0.95 * band + 0.30 * Level + 0.30 * Kick;
                float3 c = lerp(Violet, Blue, saturate(-dx * 0.25 + 0.4)) * blue * 1.15;
                c += lerp(Orange, Red, saturate(dx * 0.35)) * warm * 1.3;
                c += Hot * pow(core, 1.6) * (0.9 + 0.7 * Kick);
                lit += c * live;
            }

            lit *= streak;

            // film grain: bright specks and a little dust
            float grain = Hash12(float2(floor(position.x * 0.7), floor(position.y * 0.7) + floor(Clock * 9.0) * 13.0));
            lit *= 0.82 + 0.36 * grain;

            // soft at the strip's ends, at the top and against the gap
            float edgeX = smoothstep(0.0, 0.03, x) * smoothstep(1.0, 0.97, x);
            float edgeY = smoothstep(0.0, 0.20, v) * smoothstep(1.0, 0.975, v);
            float env = edgeX * edgeY * gapEdge;
            lit *= env;

            float luma = max(lit.r, max(lit.g, lit.b));
            float a = saturate(luma * 1.05);
            return float4(min(lit, a), a);
        }
        """;

    private const string ShowPs = """

        static const float Offsets[3] = { 0.0, 1.3846154, 3.2307692 };
        static const float Weights[3] = { 0.2270270, 0.3162162, 0.0702703 };

        float4 Bright(float2 uv)
        {
            float4 c = Last.Sample(Linear, uv);
            return c * smoothstep(0.40, 0.80, max(c.r, max(c.g, c.b)));
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / Size;
            float4 s = Last.Sample(Linear, uv);

            // bloom, wider than tall: the light bleeds sideways like a lens flare
            float2 unit = float2(4.2, 1.6) * (Dip / 1.5) / Size;
            float4 b = 0;
            [unroll] for (int i = -2; i <= 2; i++)
            {
                [unroll] for (int j = -2; j <= 2; j++)
                {
                    float2 o = float2(sign(i) * Offsets[abs(i)], sign(j) * Offsets[abs(j)]) * unit;
                    b += Bright(uv + o) * (Weights[abs(i)] * Weights[abs(j)]);
                }
            }

            float luma = max(b.r, max(b.g, b.b));
            float3 col = s.rgb + b.rgb * BloomAmount;
            float a = max(s.a, min(0.9, luma * BloomAmount * 0.6));
            a = saturate(a * Fade);
            col = min(saturate(col * Fade), a);
            return float4(col, a);
        }
        """;
}
