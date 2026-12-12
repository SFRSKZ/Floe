using Floe.App.Effects.Gpu;
using Color = System.Windows.Media.Color;

namespace SceneLab.Scenes;

/// <summary>
/// Neon Glass ("Amber cam"), after the amber stage screen of a 2026 awards show: an amber neon screen seen through
/// slanted reeded glass. Behind the glass, on each side of the dock, a scribbled neon tube (bright rims, dim hollow
/// core) with its last half second stacked behind it as sliding parallel copies, a second fainter tube crossing it,
/// motion smears where the stroke was thrown, and slow molten streaks deep in the screen. In front, the glass: fine
/// slanted ribs, each a small cylinder lens that shifts what is behind it, so every edge breaks into a saw-tooth, the
/// colours split a little at the ribs, a dark groove between ribs and a thin highlight on each.
/// <para>
/// Not a still illustration (the stroke follows the bands, a kick throws a new stroke and smears it, the copies slide
/// with the level, the bass bends the glass so the saw-tooth swells and the picture swims, the treble runs glints
/// along the ribs); not blind to the dock gap (each side is its own stroke, born under the dock edge, the copies and
/// smears slide away from it); not unmeasured (band per corner, kick = new stroke, snare = white heat, bass = glass
/// bend, treble = rib glints, level = clock); not decorated (one screen, one glass). Silence: the clock is the level,
/// so the stroke, the copies, the smears, the streaks and the glass all hold still.
/// </para>
/// <para>
/// Two passes: the field pass draws the screen in linear HDR and keeps its smears in the feedback texture; the show
/// pass looks at that screen through the glass, then ACES and an sRGB encode. The glass samples a few taps inside one
/// rib, as real reeded glass scatters, so the screen glows without a blur or bloom pass. Port note: y runs down from
/// the top row; the ribs lean right going up. Nothing else assumes a direction.
/// </para>
/// </summary>
[SceneDoc("Neon Glass: amber neon tubes and their echoes on a screen seen through slanted reeded glass")]
public sealed class NeonGlass : FeedbackGpuScene
{
    private const int Corners = 8;
    private const int Copies = 22;
    private const int Snapshot = 36;               // 2 sides x 8 corner slots x (x, y), heat, pad
    private const int HistAt = 32;
    private const int ConstantFloats = HistAt + ((Copies + 1) * Snapshot); // 860, a multiple of 4

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xAE, 0x24);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x58, 0x12);
    private static readonly Color Deep = Color.FromRgb(0xA8, 0x18, 0x12);

    private readonly float[][] _snaps = new float[Copies + 1][];
    private readonly float[] _target = new float[2 * 8 * 2];
    private readonly float[] _jitter = new float[2 * 8 * 2];
    private readonly int[] _spike = new int[2];
    private readonly float[] _spikeUp = new float[2];
    private readonly Random _random = new(11);
    private float _phase, _heat, _gate, _clock, _bend, _glint, _shiftAcc, _shift, _decay = 1f;
    private int _parity;

    public NeonGlass() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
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
        float gateTarget = Math.Clamp((level - 0.01f) * 12f, 0f, 1f);
        _gate += (gateTarget - _gate) * (1 - MathF.Exp(-dt * 25f));
        if (_gate < 0.02f && gateTarget == 0f) _gate = 0f;
        float run = dt * _gate;

        _clock += run * (0.4f + level);
        _bend += (Math.Clamp(audio.Bass, 0f, 1f) - _bend) * (1 - MathF.Exp(-run * 8f));
        _glint += ((Math.Clamp(audio.Treble, 0f, 1f) * _gate) - _glint) * (1 - MathF.Exp(-dt * 12f));

        if (Beat.Hit)
        {
            if (Beat.Snare) _heat = 1f;
            else Reseed();
        }
        _heat *= MathF.Exp(-dt * 5f);

        Targets(audio.Bands);
        float follow = 1 - MathF.Exp(-run * 22f);
        var live = _snaps[0];
        for (int i = 0; i < _target.Length; i++) live[i] += (_target[i] - live[i]) * follow;
        live[32] = _heat;

        _phase += run * (13f + (11f * level));
        while (_phase >= 1f)
        {
            _phase -= 1f;
            var oldest = _snaps[Copies];
            for (int k = Copies; k > 1; k--) _snaps[k] = _snaps[k - 1];
            Array.Copy(live, oldest, Snapshot);
            _snaps[1] = oldest;
        }

        // the smears: whole pixels outward per frame, and how much of the last frame survives; both stop in silence
        _shiftAcc += run * 90f * frame.PixelsPerDip;
        _shift = MathF.Floor(_shiftAcc);
        _shiftAcc -= _shift;
        _decay = MathF.Exp(-run * 7f);
    }

    private void Reseed()
    {
        for (int i = 0; i < _jitter.Length; i += 2)
        {
            _jitter[i] = ((float)_random.NextDouble() - 0.5f) * 0.11f;
            _jitter[i + 1] = ((float)_random.NextDouble() - 0.5f) * 0.62f;
        }
        for (int side = 0; side < 2; side++)
        {
            _spike[side] = 1 + _random.Next(Corners - 2);
            _spikeUp[side] = _random.NextDouble() < 0.5 ? -1f : 1f;
        }
        if (_random.NextDouble() < 0.5) _parity ^= 1;
    }

    private void Targets(float[]? bands)
    {
        for (int side = 0; side < 2; side++)
        {
            for (int i = 0; i < Corners; i++)
            {
                int at = (side * 8 + i) * 2;
                float s = -0.05f + (i * 1.12f / (Corners - 1));
                float band = 0f;
                if (bands is { Length: > 0 })
                {
                    float u = Math.Clamp(0.04f + (s * 0.8f), 0f, 1f) * (bands.Length - 1);
                    int b = (int)u;
                    band = bands[b] + ((bands[Math.Min(b + 1, bands.Length - 1)] - bands[b]) * (u - b));
                }
                band = Math.Clamp(band, 0f, 1f);
                float sign = ((i + _parity + side) & 1) == 0 ? -1f : 1f;
                float y = 0.5f + (_jitter[at + 1] * (0.55f + (0.45f * band))) + (sign * 0.13f * band);
                if (i == _spike[side]) y = 0.5f + (_spikeUp[side] * (0.2f + (0.24f * band)));
                _target[at] = s + _jitter[at];
                _target[at + 1] = Math.Clamp(y, 0.1f, 0.9f);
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
        d[8] = 3.4f;   // a copy's step out from the dock, dip
        d[9] = 2.3f;   // and down, dip
        d[10] = Copies;
        d[11] = _clock;
        d[12] = _bend;
        d[13] = _glint;
        d[14] = _shift;
        d[15] = _decay;
        var gold = Lead(Gold);
        Put(16, Mix(gold, Color.FromRgb(0xFF, 0xF0, 0x8C), 0.55f));
        Put(20, gold);
        Put(24, Ember);
        Put(28, Deep);
        for (int k = 0; k <= Copies; k++) Array.Copy(_snaps[k], 0, d, HistAt + (k * Snapshot), Snapshot);
    }

    private const string Shared = """
        cbuffer Glass : register(b0)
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
            float Clock;
            float Bend;
            float Glint;
            float Shift;
            float Decay;
            float4 Core;
            float4 Gold;
            float4 Ember;
            float4 Deep;
            float4 Hist[207];
        };
        static const float4 Bands[6] = { float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0), float4(0,0,0,0) };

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

        """ + ShaderHelpers + AmberGlass.Aces;

    // the screen behind the glass, in linear HDR; its smears live in the feedback texture
    private const string FieldPs = AmberGlass.Streaks + """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            int s = p.x < (0.5 * (DockL + DockR) * Size.x) ? 0 : 1;
            float2 slide = float2((s == 0 ? -1 : 1) * Step.x, Step.y) * Dip;

            float3 light = Streaks(p);
            float tubeNow = 0;
            [loop]
            for (int k = 0; k <= 22; k++)
            {
                float age = k == 0 ? 0 : (k - 1) + Phase;
                if (age >= Count) break;
                float2 q = p - (slide * age);
                float d = 1e9;
                float d2 = 1e9;
                float2 a = ToPixel(s, Corner(k, s, 0));
                float2 a2 = ToPixel(s, float2(Corner(k, s, 0).x * 0.86 + 0.1, 1 - Corner(k, s, 0).y));
                [unroll]
                for (int i = 1; i < 8; i++)
                {
                    float2 v = Corner(k, s, i);
                    float2 b = ToPixel(s, v);
                    d = min(d, Segment(q, a, b));
                    a = b;
                    if (k == 0)
                    {
                        // the second, fainter tube: the same stroke turned over and pulled in
                        float2 b2 = ToPixel(s, float2((v.x * 0.86) + 0.1, 1 - v.y));
                        d2 = min(d2, Segment(q, a2, b2));
                        a2 = b2;
                    }
                }

                float heat = Hist[(k * 9) + 8].x;
                if (k == 0)
                {
                    // a neon tube: two bright rims, a dim hollow core, a hot line on the near rim
                    float r = 2.1 * Dip;
                    float rims = saturate((0.75 * Dip) + 0.5 - abs(d - r));
                    float core = saturate(r + 0.5 - d);
                    float3 tube = (Core.rgb * rims * (1.25 + (1.8 * heat))) + (Gold.rgb * core * (0.32 + (0.6 * heat)));
                    light += tube;
                    tubeNow = max(rims, core * 0.5);
                    float r2 = 1.4 * Dip;
                    float rims2 = saturate((0.55 * Dip) + 0.5 - abs(d2 - r2));
                    light += Ember.rgb * ((rims2 * 0.75) + (saturate(r2 + 0.5 - d2) * 0.18));
                }
                else
                {
                    float t = age / Count;
                    float cover = saturate((0.42 * Dip) + 0.5 - d);
                    float fall = pow(saturate(1 - t), 1.3);
                    float3 colour = lerp(Gold.rgb, Ember.rgb, saturate(t * 1.8));
                    colour = lerp(colour, Deep.rgb, saturate((t * 1.8) - 0.8));
                    colour = lerp(colour, float3(1, 0.93, 0.8), 0.5 * heat) * (0.62 + (1.0 * heat));
                    light += colour * cover * fall;
                }
            }

            // the smear: only the tube leaves one, kept in alpha, moved a few whole pixels away from the dock and
            // dimmed; the copies stay separate lines
            int2 from = int2(p) + int2((s == 0 ? 1 : -1) * (int)Shift, 0);
            from.x = clamp(from.x, 0, (int)Size.x - 1);
            float smear = Last.Load(int3(from, 0)).a * Decay;
            float trail = max(tubeNow, smear);
            light += lerp(Gold.rgb, Ember.rgb, 0.55) * saturate(trail - tubeNow) * 0.55;
            return float4(light, trail);
        }
        """;

    private const string ShowPs = AmberGlass.Show;
}

/// <summary>
/// The parts both amber-screen scenes share: the light streaks deep in the screen, and the reeded glass in front of
/// it. A scene's cbuffer must carry Size, Dip, Fade, Clock, Bend, Glint, Gold, Ember and Deep under those names, and
/// its field pass must draw the screen into the feedback texture the show pass reads as Last.
/// </summary>
internal static class AmberGlass
{
    public const string Aces = """

        float3 Aces(float3 x)
        {
            return saturate((x * ((2.51 * x) + 0.03)) / ((x * ((2.43 * x) + 0.59)) + 0.14));
        }

        """;

    public const string Streaks = """

        float3 Streaks(float2 p)
        {
            // light streaks deep in the screen: wavy, smeared sideways, each with a hot thread in its middle
            float y = p.y / Size.y;
            float3 c = Deep.rgb * 0.05;
            [unroll]
            for (int i = 0; i < 5; i++)
            {
                float fi = i;
                float centre = 0.5 + (0.34 * sin((p.x * 0.0017 * (1 + (fi * 0.41))) + (Clock * (0.22 + (0.07 * fi))) + (fi * 1.7)));
                centre += 0.05 * sin((p.x * 0.011) + (fi * 3.1) - (Clock * 0.6));
                float w = 0.03 + (0.022 * fi);
                float k = (y - centre) / w;
                // the streaks swell and thin along their length like long exposures
                float along = 0.55 + (0.45 * sin((p.x * 0.0031) + (fi * 2.3) - (Clock * 0.35)));
                float3 tint = lerp(lerp(Gold.rgb, Ember.rgb, 0.6), Deep.rgb, saturate(fi * 0.3));
                c += tint * along * ((exp(-k * k) * (0.2 - (0.028 * fi))) + (exp(-k * k * 16) * (0.22 - (0.04 * fi))));
            }
            return c;
        }
        """;

    // the glass: slanted reeded ribs, each a small cylinder lens over the screen
    public const string Show = """

        float3 Screen(float2 p)
        {
            return Last.SampleLevel(Linear, p / Size, 0).rgb;
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            float pitch = 4.0 * Dip;
            float2 n = float2(0.866, 0.5);                  // across the ribs
            float2 t = float2(0.5, -0.866);                 // along them: they lean right going up
            float u = dot(p, n) / pitch;
            float rib = floor(u);
            float f = frac(u) - 0.5;                        // -0.5..0.5 across one rib

            // each rib shifts what is behind it; the bass bends the glass harder, and the bend wanders along the strip
            float swim = 0.8 + (0.25 * sin((rib * 0.37) + (Clock * 0.8))) + (0.2 * sin((p.x * 0.004) - (Clock * 0.5)));
            float k = -(0.9 + (1.5 * Bend)) * swim;
            float2 off = n * (f * pitch * k);

            // a few taps along the rib: reeded glass scatters along its length, so the screen glows inside each rib
            float3 c = 0;
            [unroll]
            for (int i = -2; i <= 2; i++)
            {
                float2 q = p + off + (t * (i * 0.55 * Dip));
                c.r += Screen(q + (n * (f * pitch * 0.18))).r;
                c.g += Screen(q).g;
                c.b += Screen(q - (n * (f * pitch * 0.18))).b;
            }
            c /= 5;

            // the groove between ribs is dark, the near side of each rib carries a thin highlight of the light behind
            float groove = smoothstep(0.36, 0.5, abs(f));
            c *= 1 - (0.7 * groove);
            float lum = dot(c, float3(0.3, 0.55, 0.15));
            float hk = (f + 0.28) / 0.07;
            float glint = Glint * step(0.8, Hash(float2(rib, floor(Clock * 6)))) * saturate(lum * 3);
            c += float3(1, 0.78, 0.42) * exp(-hk * hk) * ((0.025 + (0.6 * lum)) + (1.1 * glint));

            // the screen is tiled from LED panels: each a hair brighter or darker, a dark seam between them
            float panelW = 210 * Dip;
            float panel = floor(p.x / panelW);
            c *= 0.9 + (0.2 * Hash(float2(panel, 7.3)));
            float seam = abs(frac(p.x / panelW) - 0.5) * panelW;
            c *= 1 - (0.75 * saturate((0.5 * Dip) + 0.5 - abs(seam - (0.5 * panelW))));

            float3 colour = pow(Aces(c * 0.95), 1 / 2.2);
            // a screen panel, the top rows fading out so the strip has no hard upper edge
            float alpha = 0.93 * smoothstep(0, 0.14 * Size.y, p.y);
            alpha = max(alpha, max(colour.r, max(colour.g, colour.b)));
            return float4(colour * alpha * Fade, alpha * Fade);
        }
        """;
}

/// <summary>
/// Ribbon Glass ("Kurdele cam"): the same amber screen and reeded glass as <see cref="NeonGlass"/>, but behind the glass
/// on each side of the dock two ribbons woven from parallel hair-fine strands twist, front gold and back ember; where
/// a ribbon turns edge-on its strands crowd into a bright crease, and every kick sends a flip down the ribbon, out
/// from the dock. Bass = how far the ribbons swing and how hard the glass bends, mid = how tight they twist, kick = a
/// flip, snare = white heat along the strands, treble = single strands and rib edges glinting. Silence holds it all.
/// </summary>
[SceneDoc("Ribbon Glass: twisting strand ribbons on an amber screen seen through slanted reeded glass")]
public sealed class RibbonGlass : FeedbackGpuScene
{
    private const int ConstantFloats = 64;
    private const int MaxFlips = 8;
    private const float FlipSpeed = 1.15f;

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xA0, 0x1E);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0x58, 0x12);
    private static readonly Color Deep = Color.FromRgb(0xA8, 0x18, 0x12);

    private readonly float[] _flips = new float[MaxFlips];
    private float _clock, _gate, _bass, _mid, _heat, _turned, _glint;

    public RibbonGlass() : base(ConstantFloats, Shared + AmberGlass.Streaks + FieldPs, Shared + AmberGlass.Show)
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
