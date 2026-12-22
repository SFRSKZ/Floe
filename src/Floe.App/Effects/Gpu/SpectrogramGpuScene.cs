using Floe.App.Services;
using Floe.Core.Interop;
using Floe.Core.Services;
using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// A living spectrogram, ruled: everything in it is dead level or upright. A thick hot bass bar lies along the bottom.
/// Every hit throws new lines out of it, each to a height of its own drawn by chance, level from one end of the strip to
/// the other and behind the dock too. A line listens to the pitch its height stands for: it burns while that sounds, then
/// darkens, sinks a little and is gone, and its place is free for another. Thin violet uprights stand between them, each
/// as tall as its band is loud, and a hit adds more at new places. So no two moments of a song are ruled the same.
/// Nothing waves, travels or spreads from the middle (Haluk, 22.12.2026).
/// It plays in every profile: in the recording's own heat colours, or in the theme's when those are asked for.
/// </summary>
public sealed class SpectrogramGpuScene : FeedbackGpuScene
{
    private const int Rows = SpectrumFrame.FineRows, Lines = 24;
    private const int RampAt = 12, BandsAt = RampAt + 32, LinesAt = BandsAt + 24, ConstantFloats = LinesAt + (Lines * 4);

    // the recording's colours, cold to hot
    private static readonly Color[] Heat =
    {
        Rgb(0x000003), Rgb(0x0C0446), Rgb(0x4A0870), Rgb(0x8A0A6A), Rgb(0xD8102E), Rgb(0xFF5E00), Rgb(0xFFC81E), Rgb(0xFFFBD0),
    };

    private readonly float[] _now = new float[Rows], _energy = new float[Lines], _height = new float[Lines], _place = new float[Lines], _life = new float[Lines], _span = new float[Lines], _gauge = new float[Lines], _bands = new float[24];
    private readonly Color[] _ramp = new Color[8];
    private float _bass, _level, _clock, _kickAge = 9, _kickWeight, _hits, _bar, _due;
    private readonly Random _chance = new();

    public SpectrogramGpuScene() : base(ConstantFloats, Header + FeedbackMain, Header + ShowMain)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var a = frame.Audio;
        _clock = (_clock + dt) % 1000f;

        float Ease(float from, float to, float up, float down) => from + ((to - from) * (1 - MathF.Exp(-dt * (to > from ? up : down))));

        float loudest = 0;
        for (int i = 0; i < Rows; i++) loudest = Math.Max(loudest, a.Fine[i]);
        // the idle dream and the previews carry only the 24 bands: their voice is made up from those
        if (loudest <= 0 && a.Level > .01f) Imagine(a);
        else Array.Copy(a.Fine, _now, Rows);

        _bass = Ease(_bass, a.Bass, 40, 7);
        _level = Ease(_level, a.Level, 14, 4);
        for (int i = 0; i < 24; i++) _bands[i] = Ease(_bands[i], Math.Clamp(a.Bands[i * a.Bands.Length / 24], 0, 1), 40, 9);

        // heights are in 126ths of the strip, so the lines fit the taskbar's low strip as they fit the dock's
        _bar = Ease(_bar, 4 + (17 * _bass), 45, 12);
        float mean = 0;
        for (int i = 8; i < 92; i++) mean += _now[i] / 84;

        // a hit brings several lines at once; between hits the louder the music the oftener one more comes
        int births = 0;
        if (Beat.Hit) births = 3 + _chance.Next(1 + (int)(5 * Math.Clamp(Beat.Pulse * 1.3f, 0, 1)));
        _due += dt * 7 * _level;
        if (_due > 1)
        {
            _due = 0;
            births++;
        }

        for (; births > 0; births--) Bear();

        for (int n = 0; n < Lines; n++)
        {
            if (_life[n] <= 0) continue;
            float loud = Heard(_place[n]);
            float sounds = Math.Clamp((loud - .30f + ((loud - mean) * .8f)) / .62f, 0, 1);
            // a line whose pitch goes on sounding stays about twice as long
            _life[n] = Math.Max(0, _life[n] - (dt / _span[n] * (1.25f - (.7f * sounds))));
            float fade = _life[n] * _life[n] * (3 - (2 * _life[n]));
            _energy[n] = Ease(_energy[n], fade * (.38f + (.62f * sounds)), 45, 9);
            // out of the bar to its place at once, then down a little as it dies
            _height[n] = Ease(_height[n], _place[n] - (7 * (1 - fade)), 20, 5);
        }

        _kickAge += dt;
        if (Beat.Hit)
        {
            _kickAge = 0;
            _hits = (_hits + 1) % 997;
            _kickWeight = Beat.Pulse;
        }
    }

    // how loud the pitch is that a height stands for
    private float Heard(float place)
    {
        int row = (int)(8 + (place * .66f));
        float loud = 0;
        for (int r = Math.Max(0, row - 2); r <= Math.Min(Rows - 1, row + 2); r++) loud = Math.Max(loud, _now[r]);
        return loud;
    }

    // One new line in a free slot, or in place of the most faded one: a few heights are drawn and the one that sounds
    // loudest is kept, so chance places it and the music still has its say. Never closer than a gap to a living line.
    private void Bear()
    {
        int slot = 0;
        for (int n = 1; n < Lines; n++) if (_life[n] < _life[slot]) slot = n;
        if (_life[slot] > .5f) return;

        float best = -1, place = 0;
        for (int tries = 0; tries < 9; tries++)
        {
            float at = 25 + (94 * MathF.Pow(_chance.NextSingle(), 1.25f));
            bool free = true;
            for (int n = 0; n < Lines && free; n++) free = n == slot || _life[n] <= 0 || MathF.Abs(_place[n] - at) > 3.4f;
            if (!free) continue;
            float worth = Heard(at) + (.5f * _chance.NextSingle());
            if (worth <= best) continue;
            best = worth;
            place = at;
        }

        if (best < 0) return;
        _place[slot] = place;
        _height[slot] = _bar;
        _energy[slot] = .5f;
        _life[slot] = 1;
        _span[slot] = .45f + (1.5f * _chance.NextSingle() * _chance.NextSingle()) + (.3f * _chance.NextSingle());
        _gauge[slot] = .65f + (.9f * MathF.Pow(_chance.NextSingle(), 2));
    }

    // a sung line over the bands: a slowly gliding root and its overtones, each as loud as the band it falls in
    private void Imagine(SpectrumFrame a)
    {
        float root = 190 + (70 * MathF.Sin(_clock * .9f)) + (30 * MathF.Sin(_clock * 2.7f));
        for (int i = 0; i < Rows; i++)
        {
            float hz = SpectrumFrame.FineHz(i);
            float u = Math.Clamp(MathF.Log(hz / 30f) / MathF.Log(16000f / 30f), 0, 1) * (a.Bands.Length - 1);
            int b = Math.Min((int)u, a.Bands.Length - 2);
            float band = a.Bands[b] + ((a.Bands[b + 1] - a.Bands[b]) * (u - b));
            float off = MathF.Abs((hz / root) - MathF.Round(hz / root)) * root;
            float line = hz > root * .6f ? MathF.Exp(-off * off / 2600f) * Math.Clamp((3400 - hz) / 1800f, 0, 1) : 0;
            _now[i] = Math.Clamp((band * .85f) + (line * (.5f + (band * .5f)) * Math.Min(1, a.Level * 3)), 0, 1);
        }
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _level;
        d[5] = _bass;
        d[6] = _kickAge;
        d[7] = _kickWeight;
        d[8] = _clock;
        d[9] = _hits;
        d[10] = _bar;
        FillRamp(frame);
        for (int i = 0; i < 8; i++) Put(RampAt + (i * 4), _ramp[i]);
        Array.Copy(_bands, 0, d, BandsAt, 24);
        for (int n = 0; n < Lines; n++)
        {
            int at = LinesAt + (n * 4);
            d[at] = _height[n];
            d[at + 1] = _energy[n];
            d[at + 2] = _gauge[n] + (.7f * _energy[n]);
            // the low lines burn to yellow, the high ones only to red and orange, as in the recording
            d[at + 3] = .97f - (.26f * Math.Clamp(_height[n] / 126, 0, 1));
        }
    }

    private void FillRamp(GpuFrame frame)
    {
        if (Theme is null)
        {
            Heat.CopyTo(_ramp, 0);
            return;
        }

        static Color FromVector(System.Numerics.Vector3 v) => Color.FromRgb((byte)(v.X * 255), (byte)(v.Y * 255), (byte)(v.Z * 255));
        // the cyber docks bring two colours of their own; the glass dock's are the effect colours picked in the settings
        var hot = Product.Cp77 ? Lead(Heat[5]) : FromVector(frame.Palette[0]);
        var cold = Product.Cp77 ? Second(Heat[2]) : FromVector(frame.Palette[GpuFrame.PaletteSize - 1]);
        // the cooler of the two is the haze, the warmer one the heat, whichever way round the theme has them
        if (cold.R - cold.B > hot.R - hot.B) (hot, cold) = (cold, hot);
        var black = Color.FromRgb(0, 0, 0);
        var white = Color.FromRgb(0xFF, 0xFC, 0xF2);
        _ramp[0] = black;
        _ramp[1] = Mix(black, cold, .16f);
        _ramp[2] = Mix(black, cold, .36f);
        _ramp[3] = Mix(black, cold, .62f);
        _ramp[4] = Mix(black, hot, .66f);
        _ramp[5] = hot;
        _ramp[6] = Mix(hot, white, .38f);
        _ramp[7] = white;
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private const string Header = """
        cbuffer Spectrogram : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Level;
            float Bass;
            float KickAge;
            float KickWeight;
            float Clock;
            float Hits;
            float Bar;
            float Pad;
            float4 Ramp[8];
            float4 Bands[6];
            float4 Rule[24];     // height, energy, half thickness, how hot it may burn
        };

        """ + ShaderHelpers;

    // nothing is carried from frame to frame: the picture is only ever the sound of now
    private const string FeedbackMain = """
        float4 main(float4 pos : SV_Position) : SV_Target { return 0; }
        """;

    private const string ShowMain = """
        float3 Heat(float h)
        {
            float f = saturate(h) * 6.999;
            int i = (int)f;
            return lerp(Ramp[i].rgb, Ramp[i + 1].rgb, f - i);
        }

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float D = Dip / 1.5;
            float up = (Size.y - pos.y) * 126.0 / Size.y;      // 0 at the bottom, 126 at the top
            float speck = Hash(pos.xy + floor(Clock * 24.0) * 7.31);

            // the bass bar: one height from end to end
            float bar = smoothstep(Bar + .8, Bar - .8, up);
            float h = bar * (.50 + .36 * Bass - .20 * saturate(up / max(Bar, 1))) * (.90 + .16 * speck) * smoothstep(.01, .10, Bass + Level);

            // the harmonics: level lines, unbroken, with the recording's fine grain in their light
            float ruled = 0, spill = 0;
            [unroll] for (int n = 0; n < 24; n++)
            {
                float d = up - Rule[n].x, s = Rule[n].y;
                float cell = floor(pos.x / (5.0 * D));
                float grain = .80 + .30 * Hash(float2(cell + n * 71.0, floor(Clock * 10.0)));
                float body = exp(-pow(d / Rule[n].z, 2)) * grain;
                ruled = max(ruled, body * Rule[n].w * smoothstep(0, .08, s) * (.22 + .78 * s));
                spill += exp(-abs(d) / 2.6) * s * s;
            }
            h = max(h, ruled);
            h += min(spill * .16, .24) * (1 - saturate(h));

            // the uprights: thin, plumb, each as tall as its band is loud; most stay faint
            float wide = max(floor(2.0 * D), 1.0);
            float col = floor(pos.x / wide);
            float pick = Hash(float2(col, 1.3));
            float band = Band(.10 + .88 * Hash(float2(col, 9.1)));
            float tall = 126.0 * band * (.45 + .75 * pick);
            float post = step(up, tall) * (.05 + .22 * pick * pick) * band * (1 - .45 * up / 126.0);
            // a hit: more of them, over the whole height, at new places every time
            float again = Hash(float2(col, Hits + 3.7));
            float hit = step(.80, again) * exp(-KickAge * 6.0) * KickWeight * (.25 + .60 * Hash(float2(col, Hits + 8.1))) * (1 - .35 * up / 126.0);
            h += (post + hit) * (1 - saturate(h));

            float3 c = Heat(h);
            c += Heat(.75) * exp(-max(up - Bar, 0) / 7.0) * (1 - bar) * Bass * Bass * .16;

            c = saturate(c * smoothstep(0, .06, pos.y / Size.y) * Fade);
            // black is glass: the strip shows only its light
            float alpha = saturate(max(c.r, max(c.g, c.b)) * 1.08);
            return float4(c, alpha);
        }
        """;
}
