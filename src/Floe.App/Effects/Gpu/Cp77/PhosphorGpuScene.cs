using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// Phosphor ("Fosfor"): a CRT losing its signal. Six cyan phosphor columns stand on the strip, each a band of the
/// spectrum; rows tear sideways out of sync, the three guns split into a magenta and a violet fringe, scanlines and
/// phosphor grain run through the light, and a hard snare throws whole sync bars across. A bright bloom spills off
/// the white-hot cores.
/// <para>
/// Ported from the "Signal Loss" WebGL visualizer (12.12.2026) with the same numbers. Two port changes: the columns
/// live on the two wings beside the dock (the gap is cut out and the rest stretched to the original composition), so
/// none hides under the dock or under the taskbar's icons; and the dock capsule's catchlight is gone, as the dock
/// draws its own rim. y runs down here, so the soft top edge reads the other way round from the WebGL source.
/// </para>
/// <para>
/// Bass = the rows lean with the waveform; mid = the columns widen; treble and snare = the colour split; snare and
/// hat = how many rows tear; kick = the tear's throw and the light's level; each column = its band. Silence: the clock
/// stops with the sound, so the picture holds still.
/// </para>
/// </summary>
public sealed class PhosphorGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 92;
    private const int WaveSamples = 32;
    private const float Bloom = .62f;

    private static readonly Color Cyan = Color.FromRgb(0x1A, 0xDB, 0xFF);
    private static readonly Color Ice = Color.FromRgb(0xE0, 0xF5, 0xFF);
    private static readonly Color Magenta = Color.FromRgb(0xF2, 0x2E, 0xC7);
    private static readonly Color Violet = Color.FromRgb(0x85, 0x38, 0xFF);

    private readonly float[] _bands = new float[24];
    private readonly float[] _wave = new float[WaveSamples];
    private float _bass, _mid, _treble, _level, _kick, _snare, _hat, _clock;

    public PhosphorGpuScene() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
    {
    }

    // a scanned signal tear for the phosphor's own structure, when the user has one in the local textures folder
    private readonly LocalTexture _static = new();

    protected override Vortice.Direct3D11.ID3D11ShaderResourceView? Extra => _static.View;

    public override void Initialize(Vortice.Direct3D11.ID3D11Device device)
    {
        base.Initialize(device);
        _static.Load(device, "signal-static");
    }

    public override void ReleaseDevice()
    {
        _static.Dispose();
        base.ReleaseDevice();
    }

    protected override void Advance(GpuFrame frame)
    {
        // the source's own smoothing: the bands snap up and fall in a moment, the groups ease, the onsets ring out
        float dt = Math.Clamp(frame.Dt, .0005f, .05f);
        var a = frame.Audio;
        for (int i = 0; i < _bands.Length; i++)
        {
            float target = MathF.Pow(Math.Clamp(a.Bands[i * a.Bands.Length / _bands.Length], 0, 1), 1.08f);
            float tau = target > _bands[i] ? .014f : .082f;
            _bands[i] += (target - _bands[i]) * (1 - MathF.Exp(-dt / tau));
        }

        _bass = Follow(_bass, a.Bass, dt, .028f, .28f);
        _mid = Follow(_mid, a.Mid, dt, .026f, .25f);
        _treble = Follow(_treble, a.Treble, dt, .018f, .16f);
        _level = Follow(_level, a.Level, dt, .038f, .32f);
        _kick = Math.Max(_kick * MathF.Exp(-dt / .20f), Math.Clamp(a.Kick, 0, 1));
        _snare = Math.Max(_snare * MathF.Exp(-dt / .14f), Math.Clamp(a.Snare, 0, 1));
        _hat = Math.Max(_hat * MathF.Exp(-dt / .08f), Math.Clamp(a.Hat, 0, 1));

        // the rows lean on a coarse copy of the waveform, eased so it does not flicker
        int step = a.Wave.Length / WaveSamples;
        for (int i = 0; i < WaveSamples; i++) _wave[i] = Follow(_wave[i], a.Wave[i * step], dt, .03f, .03f);

        // no sound, no motion: the tears and the drift freeze where they are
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
        bool crown = frame.DockLeft >= frame.DockRight;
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
        d[12] = _snare;
        d[13] = _hat;
        d[14] = crown ? 1 : 0;
        d[15] = Bloom;
        for (int i = 0; i < 24; i++) d[16 + i] = _bands[i];
        for (int i = 0; i < WaveSamples; i++) d[40 + i] = _wave[i];
        Put(72, Lead(Cyan));
        Put(76, Ice);
        Put(80, Second(Magenta));
        Put(84, Violet);
        d[88] = _static.View is null ? 0 : 1;
    }

    private const string Shared = """
        cbuffer Phosphor : register(b0)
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
            float Snare;
            float Hat;
            float Crown;
            float BloomAmount;
            float4 Bands[6];
            float4 Wave[8];
            float4 CyanCol;
            float4 IceCol;
            float4 MagentaCol;
            float4 VioletCol;
            float4 Scan;     // x: 1 when the signal-static texture is bound at t1
        };

        Texture2D Static : register(t1);

        """ + ShaderHelpers + """

        // the source's integer hash, so the tears and the grain fall as they did there
        float Hash12(float2 p)
        {
            uint2 q = (uint2)(int2)floor(p) * uint2(1597334673u, 3812015801u);
            uint n = (q.x ^ q.y) * 1597334673u;
            return (float)n * (1.0 / 4294967295.0);
        }

        float Bell(float d, float w)
        {
            float k = d / max(1e-5, w);
            return exp(-k * k);
        }

        float WaveAt(float u)
        {
            float f = saturate(u) * 30.999;
            int i = (int)f;
            int j = i + 1;
            return lerp(Wave[i / 4][i % 4], Wave[j / 4][j % 4], f - i);
        }

        """;

    private const string FieldPs = """

        // six CRT columns across the composition, x in the gap-free coordinate
        float Columns(float x, float y, float time, float tear)
        {
            float xTorn = x + tear;
            float c = 0.0;
            [unroll] for (int i = 0; i < 6; i++)
            {
                float fi = (float)i;
                float center = 0.10 + fi * 0.16 + 0.025 * sin(time * (0.4 + fi * 0.13) + fi * 1.7);
                float band = Band((fi * 5.2 + 2.0) / 31.0);
                float width = 0.032 + 0.042 * band + 0.015 * Mid;
                float edgeWarp = (Hash12(float2(floor(y * 90.0), fi * 13.0 + floor(time * 18.0))) - 0.5) * 0.028 * (0.35 + Snare);
                float d = abs(xTorn - center + edgeWarp);
                float col = exp(-pow(d / max(0.01, width), 2.1));
                c = max(c, col * (0.38 + 0.85 * band));
            }
            return c;
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / Size;
            float x = uv.x;
            float v = uv.y;

            // the dock (or the taskbar's icons) is cut out and the two wings stretched to the source's 0..1, so
            // all six columns stand where they can be seen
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

            // rows slip out of sync: snare and hat open the gate, the kick throws them further, the bass leans them
            float rowId = floor(v * max(40.0, Size.y * 0.55));
            float tickStep = floor(Clock * 26.0);
            float rowRand = Hash12(float2(rowId, tickStep));
            float tearGate = step(0.76 - 0.32 * Snare - 0.18 * Hat, rowRand);
            float wavePull = WaveAt(v) * 0.018 * Bass;
            float tear = (rowRand - 0.5) * 0.075 * tearGate * (0.35 + 1.1 * Snare + 0.6 * Kick) + wavePull;

            // the three guns drift apart with the treble and the snare
            float ca = 0.008 + 0.020 * Treble + 0.016 * Snare;
            float colR = Columns(vx - ca, v, Clock, tear * 1.15);
            float colG = Columns(vx, v, Clock, tear);
            float colB = Columns(vx + ca, v, Clock, tear * 0.85);

            float scanline = 0.38 + 0.62 * Bell(frac(position.y * 0.34) - 0.5, 0.28);
            float grain = Hash12(float2(floor(position.x * 0.5), rowId + tickStep * 7.0));
            float phosphor = lerp(0.55, 1.25, grain);
            [branch] if (Scan.x > 0)
            {
                // the scanned streaks roll down the tube and tear with the rows
                float2 q = float2((vx + tear) * Size.x / (900.0 * Dip / 1.5), position.y / (520.0 * Dip / 1.5) - Clock * 0.35);
                q = 1 - abs(frac(q * 0.5) * 2 - 1);
                float st = Static.SampleLevel(Linear, q, 0).r;
                phosphor = lerp(phosphor, 0.3 + 1.75 * st, 0.8);
            }
            float amp = 0.48 + 0.72 * Band(vx) + 0.45 * Level + 0.35 * Kick;

            float3 cyan = CyanCol.rgb;
            float3 magenta = MagentaCol.rgb;
            float3 lit = cyan * colG * 0.85;
            lit += IceCol.rgb * pow(max(0.0, colG), 2.2) * 0.95;
            lit += magenta * max(0.0, colR - colG * 0.55) * 1.35;
            lit += VioletCol.rgb * max(0.0, colB - colG * 0.45) * 1.25;

            // whole sync bars on a hard snare
            float glitchBar = step(0.93 - 0.12 * Snare, Hash12(float2(floor(v * 28.0), tickStep * 3.0)));
            lit += lerp(cyan, magenta, rowRand) * glitchBar * (0.25 + 0.75 * Snare) * 0.65;

            lit *= scanline * phosphor * amp;

            // soft at the strip's ends, at the top and against the gap; the source's intensity 0.8
            float edgeX = smoothstep(0.0, 0.035, x) * smoothstep(1.0, 0.965, x);
            float edgeY = smoothstep(0.0, 0.16, v) * smoothstep(1.0, 0.975, v);
            float env = edgeX * edgeY * gapEdge * 1.10;

            lit *= env;
            float luma = max(lit.r, max(lit.g, lit.b));
            float mask = saturate(colG * scanline * amp * env);
            float a = saturate(max(mask, luma));
            return float4(min(lit, a), a);
        }
        """;

    private const string ShowPs = """

        static const float Offsets[3] = { 0.0, 1.3846154, 3.2307692 };
        static const float Weights[3] = { 0.2270270, 0.3162162, 0.0702703 };

        float4 Bright(float2 uv)
        {
            float4 c = Last.Sample(Linear, uv);
            return c * smoothstep(0.48, 0.83, max(c.r, max(c.g, c.b)));
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / Size;
            float4 s = Last.Sample(Linear, uv);

            // the source's bloom: the light above the knee, blurred wider than it is tall
            float2 unit = float2(2.7, 1.8) * (Dip / 1.5) / Size;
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
            float a = max(s.a, min(0.88, luma * BloomAmount * 0.55));
            a = saturate(a * Fade);
            col = min(saturate(col * Fade), a);
            return float4(col, a);
        }
        """;
}
