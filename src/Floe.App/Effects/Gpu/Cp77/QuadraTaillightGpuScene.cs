using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// Quadra: the Turbo-R's tail light read as a brake light for the music. Five thick red lamps, with piano black slats
/// between them, run the strip
/// end to end, behind the dock, and bend down at both screen edges the way the car's light bar wraps its corners.
/// <list type="bullet">
/// <item>each line is a band (the bottom one the bass, the top one the treble) and is lit from the middle outward as
/// far as its band reaches;</item>
/// <item>a snare is the brake: the whole bar flares hot white for a moment;</item>
/// <item>the two small slots under the bar light on the kick only;</item>
/// <item>a new song runs an amber sequential signal in once from the bent ends;</item>
/// <item>in silence nothing moves: the lines stay as a dim parking light, so the skeleton is always there.</item>
/// </list>
/// Crisp: hard cores, a one pixel dark rim, a one pixel sheen on the lacquer, no bloom or blur. y is down, as in the app, so nothing flips.
/// </summary>
public sealed class QuadraTaillightGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 52;
    private const int Lines = 5;

    // the lamp's own colours: a Quadra lamp in another theme's cyan would not be the Quadra, so the theme is not used
    private static readonly Color Red = Color.FromRgb(0xF2, 0x10, 0x08);
    private static readonly Color Hot = Color.FromRgb(0xFF, 0xD6, 0x9C);
    private static readonly Color Amber = Color.FromRgb(0xFF, 0x7A, 0x0A);

    private readonly float[] _reach = new float[Lines];
    private readonly float[] _power = new float[Lines];
    private float _flash, _snareAge = 9, _kickAge = 9, _kick, _amberAge = 9, _park;
    private float _dockLeft = -1, _dockRight = -1, _time;
    private int _cover = int.MinValue;

    public QuadraTaillightGpuScene() : base(ConstantFloats, Shared + FieldPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var audio = frame.Audio;
        var bands = audio.Bands;

        // line 0 is the top (treble), line 4 the bottom (bass): each takes a fifth of the bands
        for (int i = 0; i < Lines; i++)
        {
            int from = (Lines - 1 - i) * bands.Length / Lines, to = (Lines - i) * bands.Length / Lines;
            float sum = 0, peak = 0;
            for (int b = from; b < to; b++)
            {
                float v = Math.Clamp(bands[b], 0, 1);
                sum += v;
                peak = Math.Max(peak, v);
            }

            float energy = Math.Clamp(((sum / Math.Max(1, to - from)) * .6f + (peak * .4f)) * 1.45f, 0, 1);
            // from the middle, behind the dock's glass too; even a quiet band reaches a third of the way out
            float target = energy < .02f ? 0 : .3f + (.7f * MathF.Pow(energy, .8f));
            // out quickly with the hit, back slowly, like a lamp's filament; when the sound stops it goes out at once,
            // so in silence only the parking light is left
            float fall = audio.Level < .01f ? 14f : 3.2f;
            _reach[i] += (target - _reach[i]) * (1 - MathF.Exp(-dt * (target > _reach[i] ? 24f : fall)));
            _power[i] += (energy - _power[i]) * (1 - MathF.Exp(-dt * (energy > _power[i] ? 20f : 4f)));
        }

        _snareAge += dt;
        _kickAge += dt;
        if (Beat.Hit)
        {
            if (Beat.Snare) _snareAge = 0;
            else
            {
                _kickAge = 0;
                _kick = Math.Clamp(.45f + audio.Bass, 0, 1);
            }
        }

        // the brake: a hard flare on the snare that lets go within a quarter second; only as hot as the song is loud
        _flash = MathF.Exp(-_snareAge * 11f) * Math.Clamp(.35f + (audio.Level * .9f), 0, 1);

        // a new song: the amber signal runs in once (the first frame only learns which song is on)
        if (_cover == int.MinValue) _cover = frame.CoverVersion;
        else if (frame.CoverVersion != _cover)
        {
            _cover = frame.CoverVersion;
            _amberAge = 0;
        }

        _amberAge += dt;

        // the lacquer's reflection drifts only while there is sound, so in silence nothing moves
        _time += dt * Math.Clamp(audio.Level * 4f, 0f, 1f);

        // the dock's ends, so the light starts where the dock stops instead of lighting only what is behind it
        if (_dockLeft < 0)
        {
            _dockLeft = frame.DockLeft;
            _dockRight = frame.DockRight;
        }

        float glide = 1 - MathF.Exp(-dt * 6f);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        // the parking light: on while there is a song, it stays when the sound stops (the skeleton)
        _park += ((audio.Level > .01f ? 1f : .8f) - _park) * (1 - MathF.Exp(-dt * 2f));
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _flash;
        d[5] = MathF.Exp(-_kickAge * 5.5f) * _kick;
        d[6] = _amberAge;
        d[7] = _park;
        for (int i = 0; i < 4; i++) d[8 + i] = _reach[i];
        d[12] = _reach[4];
        d[13] = _dockLeft;
        d[14] = _dockRight;
        d[15] = _time;
        for (int i = 0; i < 4; i++) d[16 + i] = _power[i];
        d[20] = _power[4];
        d[21] = d[22] = d[23] = 0;
        Put(24, Red);
        PutBands(28, frame);
        // Hot and Amber are fixed in the shader's constants below
    }

    private const string Shared = """
        cbuffer Quadra : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Flash;
            float Kick;
            float AmberAge;
            float Park;
            float4 ReachA;
            float ReachE;
            float DockLeft;
            float DockRight;
            float Time;
            float4 PowerA;
            float4 PowerB;
            float4 RedColour;
            float4 Bands[6];
        };

        static const float3 HotColour = float3(1.0, 0.84, 0.61);
        static const float3 AmberColour = float3(1.0, 0.48, 0.04);
        static const float3 OrangeEnd = float3(1.0, 0.30, 0.03);

        """ + ShaderHelpers;

    private const string FieldPs = """

        float Reach(int i) { return i < 4 ? ReachA[min(i, 3)] : ReachE; }
        float Power(int i) { return i < 4 ? PowerA[min(i, 3)] : PowerB.x; }

        // One line of the bar, in pixels, signed: negative above the line (outside the bend), positive below.
        // The straight run ends at xc from the screen edge; from there it follows a circle round C (one centre for all,
        // so the bends nest) down by up to Bend radians, and stops with a round end.
        // s is the distance along the line from the strip's middle, total its whole length.
        float LineDist(float2 p, float y, float radius, float xc, float yc, float bend, out float s, out float total)
        {
            float half = Size.x * .5;
            float px = min(p.x, Size.x - p.x);
            float straight = half - xc;
            total = straight + radius * bend;
            if (px >= xc)
            {
                s = half - px;
                return p.y - y;
            }

            float2 q = float2(px - xc, p.y - yc);
            float phi = atan2(-q.x, -q.y);
            if (phi <= bend)
            {
                s = straight + radius * max(phi, 0);
                return radius - length(q);
            }

            float2 tip = float2(-radius * sin(bend), -radius * cos(bend));
            s = total;
            return length(q - tip);
        }

        // a crisp shape: 1 inside, 0 outside, one pixel of edge
        float Inside(float d, float w) { return 1 - smoothstep(w - .5, w + .5, d); }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            // five thick lamps with a piano black slat between each two and one above and below, as on the car:
            // a lamp takes .6 of the pitch, a slat .4, so together they make one solid bar
            float pitch = max(5, min(10 * Dip, Size.y * .12));
            float top = Size.y * .45 - pitch * 2;
            float bottom = top + pitch * 4;
            float xc = Size.x * .035;
            float yc = bottom + 30 * Dip;
            float bend = .95;
            float lampHalf = pitch * .3;
            float slatHalf = pitch * .2 + .5;

            // the amber signal: fills from the bent ends in over half a second, holds a moment, goes out
            float front = saturate(AmberAge / .5);
            float amberOn = 1 - smoothstep(.75, 1.05, AmberAge);

            float3 colour = 0;
            float alpha = 0;
            float glow[6] = { 0, 0, 0, 0, 0, 0 };

            // the lamps
            [unroll] for (int i = 0; i < 5; i++)
            {
                float y = top + pitch * i;
                float s, total;
                float sd = LineDist(p, y, yc - y, xc, yc, bend, s, total);
                float u = s / total;

                // lit from the middle out as far as the band reaches; the lit end is cut clean
                float reachPx = Reach(i) * total;
                // a band at rest lights nothing
                float lit = (1 - smoothstep(reachPx - .5, reachPx + .5, s)) * saturate(Reach(i) * 50);
                float head = lit * (1 - smoothstep(0, 6 * Dip, reachPx - s)) * step(.02, Reach(i));
                float power = .6 + .4 * saturate(Power(i) * 1.3);

                float amber = amberOn * step(1 - .48 * front, u);
                float level = max(lit * power, max(Flash * .95, amber * .95));
                glow[i] = level;
                level = max(level, .2 * Park);

                float ad = abs(sd);
                float body = Inside(ad, lampHalf);
                if (body <= 0) continue;

                float3 red = lerp(RedColour.rgb, OrangeEnd, smoothstep(.82, 1, u) * .55);
                red = lerp(red, AmberColour, amber);
                // the lens: smoked maroon when off, its own colour when lit, a hot stripe a little above the middle,
                // a darker one pixel rim all round
                float hot = saturate(lit * power * 1.15 - .35) + head * .5 + Flash;
                float3 tone = lerp(red, lerp(HotColour, float3(1, .97, .9), saturate(Flash * 1.5)), saturate(hot) * (amber > .5 ? .35 : 1));
                float core = Inside(abs(sd + lampHalf * .18), lampHalf * .3) * saturate(level * 1.4);
                float3 lens = red * (.09 + .91 * saturate(level * 1.1));
                lens = lerp(lens, tone * min(1, level * 1.2 + .1), core);
                // the lens' prism cells: two staggered rows of short cells, a one pixel dark seam round each, every cell
                // a touch brighter or darker than the next, as moulded optics are; the seams follow the bend
                float v = sd + lampHalf;
                float rowH = lampHalf;
                float cellL = max(3, 2.6 * Dip);
                float row = floor(v / rowH);
                float along = s + row * cellL * .5;
                float cellId = floor(along / cellL);
                float lx = along - cellId * cellL;
                float ly = v - row * rowH;
                float seamDist = min(min(lx, cellL - lx), min(ly, rowH - ly));
                float seam = 1 - smoothstep(.3, .95, seamDist);
                lens *= (.93 + .14 * Hash(float2(cellId, row + i * 7))) * (1 - seam * (.22 + .25 * (1 - saturate(level))));
                float rim = body - Inside(ad, lampHalf - 1);
                lens *= 1 - .6 * rim;

                colour = colour * (1 - body) + lens * body;
                alpha = alpha * (1 - body) + body;
            }

            // the piano black slats: a deep black, a one pixel sheen along the top edge, and the light of the lamps
            // next to them caught in the lacquer
            [unroll] for (int j = 0; j < 6; j++)
            {
                float y = top + pitch * (j - .5);
                float s, total;
                float sd = LineDist(p, y, yc - y, xc, yc, bend, s, total);
                float body = Inside(abs(sd), slatHalf);
                if (body <= 0) continue;
                float near = max(j > 0 ? glow[max(j - 1, 0)] : 0, glow[j]);
                // a fine grain under the lacquer, fixed per pixel so it never shimmers
                float3 lacquer = float3(.026, .028, .034) * (.85 + .3 * Hash(floor(p) + j * 13.1)) + RedColour.rgb * .11 * near;
                float sheen = Inside(abs(sd + slatHalf - 1.2), .5);
                // the room reflected in the lacquer: a slanted lighter band with a hard edge, drifting with the music
                float period = 760 * Dip;
                float slant = p.x + (p.y - top) * 2.4 - Time * 38 * Dip;
                float band = slant - floor(slant / period) * period;
                float inBand = Inside(abs(band - 60 * Dip), 60 * Dip);
                float edgeLine = Inside(abs(band - 1), .6);
                lacquer += float3(.045, .047, .052) * inBand + float3(.10, .10, .11) * edgeLine * inBand;
                lacquer += float3(.26, .27, .30) * sheen * (1 + .4 * inBand);
                // the slats sit under the lamps' edges: drawn only where no lamp is
                float under = body * (1 - alpha);
                colour += lacquer * .92 * under;
                alpha += .92 * under;
            }

            // the two kick slots under the bar, a row of short cells each, just outside the dock's ends
            float slotY = top + pitch * 5.25;
            float cellW = 8 * Dip, cellH = max(1.5, 1.2 * Dip), gap = 2 * Dip;
            float slotHalf = 3.5 * (cellW + gap);
            float leftEnd = DockRight > DockLeft ? DockLeft * Size.x : Size.x * .3;
            float rightEnd = DockRight > DockLeft ? DockRight * Size.x : Size.x * .7;
            [unroll] for (int k = 0; k < 2; k++)
            {
                float cx = k == 0 ? leftEnd - 36 * Dip - slotHalf : rightEnd + 36 * Dip + slotHalf;
                float2 q = float2(p.x - cx, p.y - slotY);
                float stride = cellW + gap;
                float cell = clamp(round(q.x / stride), -3, 3);
                float2 local = float2(q.x - cell * stride, q.y);
                float d = SdfBox(local, float2(cellW * .5, cellH), 0);
                float level = max(.1 * Park, Kick);
                float body = 1 - smoothstep(-.5, .5, d);
                float core = 1 - smoothstep(-.5, .5, d + cellH * .5);
                float3 tone = lerp(RedColour.rgb, HotColour, saturate(Kick * 1.4 - .4));
                float3 c = lerp(RedColour.rgb, tone, core) * min(1, level * 1.1);
                float edge = 1 - smoothstep(-.5, .5, d - max(1, .7 * Dip));
                float a = max(body * (.4 + .6 * saturate(level * 1.6)), edge * .7);
                colour = colour * (1 - a) + c * body;
                alpha = alpha * (1 - a) + a;
            }

            return float4(colour, alpha);
        }
        """;

    private const string ShowPs = """

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float4 c = Last.Load(int3((int2)position.xy, 0));
            return c * Fade;
        }
        """;
}
