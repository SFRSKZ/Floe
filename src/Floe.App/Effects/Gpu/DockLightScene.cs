using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Floe.App.Services;
using Floe.Core.Interop;

namespace Floe.App.Effects.Gpu;

/// <summary>The lights that can stand behind the glass dock.</summary>
public enum DockLight
{
    /// <summary>No light: the glass as it is.</summary>
    Off,
    /// <summary>The dock half full of a heavy blue liquid the pointer drags along (<see cref="DockLiquidScene"/>).</summary>
    Liquid,
    /// <summary>Three glass tubes inside one another, light running in them.</summary>
    Neon,
    /// <summary>One glass tube along the edge of the dock, in a colour of choice (<see cref="NeonTint"/>).</summary>
    Tube,
    /// <summary>Rooms of light one inside the other.</summary>
    Room,
    /// <summary>Glowing wires, red to white with the heat of the sound.</summary>
    Wires,
    /// <summary>Three coloured lamps and the shadows of one row of posts.</summary>
    Shadows,
    /// <summary>Level layers of light, sharp below and soft above.</summary>
    Layers,
    /// <summary>Dunes in the last light, sand blowing off their crests.</summary>
    Dunes,
    /// <summary>Soft warm masses of light behind wet glass, each with one hard bright edge (after the BR warm columns).</summary>
    Masses,
    /// <summary>A bed of coals along the bottom edge; each stretch glows up as high as its band is loud.</summary>
    Embers,
    /// <summary>Slanted slats with a low sun behind them; the gaps open with the music.</summary>
    Blinds,
    /// <summary>Light fed into the edge of the glass, reaching inward with the music and leaving the middle clear.</summary>
    Rim,
    /// <summary>White-hot beams that enter at the edge of the glass and fan out into their colours across it.</summary>
    Prism,
    /// <summary>Two white beams thrown from edge to edge of the glass, opening into their colours at every bounce.</summary>
    Bounce,
    /// <summary>Glass cut into triangles, every face bending the lights behind it its own way.</summary>
    Crystal,
    /// <summary>The wandering folds of light on the floor of a pool, coloured along their sides.</summary>
    Caustic,
    /// <summary>A soap film: the colours come from its thickness, and drift with it.</summary>
    Film,
    /// <summary>Upright glass bars, light entering each at its edge and opening inside; the start button has one to itself.</summary>
    Columns,
    /// <summary>Drops of glass with the light split along their rims.</summary>
    Drops,
    /// <summary>Lights of several warm and cold tones seen through upright flutes of glass, each flute bending them anew.</summary>
    Fluted,
    /// <summary>Upright ice-blue lights that tremble and stretch with their bands, each hard and bright on one side and running out on the other (after the blue mass of <see cref="Masses"/>).</summary>
    PillarsEdge,
    /// <summary>One ribbon of light standing across the dock on a black, wet floor; every beat runs along it.</summary>
    Ribbon,
}

/// <summary>The gas in the edge tube.</summary>
public enum NeonTint
{
    /// <summary>Blue, violet and pink, passing slowly into one another.</summary>
    Flow,
    Pink,
    Red,
    Amber,
    Green,
    Cyan,
    Blue,
    Violet,
    White,
}

/// <summary>
/// Light inside the outline of the glass dock. The target is the dock's own rectangle and the last thing done to every
/// pixel is the dock's rounded outline, after all glow, so no light can stand outside the glass.
/// </summary>
public sealed class DockLightScene : FeedbackGpuScene, IDockLight
{
    private const int ConstantFloats = 52;
    // where along the ribbon a beat starts (just off the dock) and where it is over
    private const float Near = 20, Far = 100;
    private readonly DockLight _kind;
    private readonly float[] _bands = new float[24];
    private readonly float[] _runs = [Far, Far, Far];
    private float _level, _bass, _treble, _clock, _kick, _hits, _rest = 1, _breath;

    public DockLightScene(DockLight kind) : base(ConstantFloats, Header + Body(kind) + FeedbackMain, Header + ShowMain) => _kind = kind;

    /// <summary>The dock's corner radius in DIPs.</summary>
    public float CornerRadius { get; set; } = 22;

    /// <summary>The edge tube's colour; read every frame, so a new one shows at once.</summary>
    public NeonTint Tint { get; set; } = GlassSettings.NeonTint;

    /// <summary>Thin lines: the glass has to look at them pixel by pixel and leave them where they are.</summary>
    public static bool Fine(DockLight kind) => kind is DockLight.Neon or DockLight.Tube;

    /// <summary>The lights that split white light into its colours; the settings show them as one family.</summary>
    public static bool Prismatic(DockLight kind) => kind is DockLight.Prism or DockLight.Bounce or DockLight.Crystal or DockLight.Caustic or DockLight.Film or DockLight.Columns or DockLight.Drops;

    /// <summary>Detail too thin for the glass's usual look at every second pixel.</summary>
    public static bool Sharp(DockLight kind) => Fine(kind) || kind == DockLight.Ribbon || (Prismatic(kind) && kind != DockLight.Prism);

    /// <summary>How far the start button's part reaches from the dock's left end, in DIPs; 0 without one.</summary>
    public float Start { get => _start; set => _start = value; }

    private volatile float _start;

    private volatile DockOutline? _dock;

    public DockOutline? Dock { get => _dock; set => _dock = value; }

    private volatile bool _quiet;

    public bool Quiet => _quiet;

    private ID3D11Texture2D? _traced;
    private ID3D11ShaderResourceView? _tracedView;

    protected override ID3D11ShaderResourceView? Extra => _tracedView;

    public override void Initialize(ID3D11Device device)
    {
        base.Initialize(device);
        if (_kind != DockLight.Ribbon) return;
        using var stream = typeof(DockLightScene).Assembly.GetManifestResourceStream("Floe.LightRibbon.png")!;
        var picture = new FormatConvertedBitmap(BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0);
        int width = picture.PixelWidth, height = picture.PixelHeight;
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var desc = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable);
            _traced = device.CreateTexture2D(desc, new[] { new SubresourceData(handle.AddrOfPinnedObject(), (uint)width * 4) });
            _tracedView = device.CreateShaderResourceView(_traced);
        }
        finally
        {
            handle.Free();
        }
    }

    public override void ReleaseDevice()
    {
        base.ReleaseDevice();
        _tracedView?.Dispose(); _tracedView = null;
        _traced?.Dispose(); _traced = null;
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var a = frame.Audio;
        float Ease(float from, float to, float up, float down) => from + ((to - from) * (1 - MathF.Exp(-dt * (to > from ? up : down))));
        _level = Ease(_level, a.Level, 14, 3);
        _quiet = _level < .015f && a.Level < .01f;
        _rest = Ease(_rest, _quiet ? 1 : 0, .9f, 6);
        _breath = (_breath + dt) % 10000f;
        _bass = Ease(_bass, a.Bass, 30, 6);
        _treble = Ease(_treble, a.Treble, 30, 8);
        // a dense song fills every band: what counts is how far each stands above the others, so there is always dark
        // glass left between the lights
        float mean = 0;
        for (int i = 0; i < 24; i++) mean += a.Bands[i * a.Bands.Length / 24] / 24;
        for (int i = 0; i < 24; i++)
        {
            float over = Math.Clamp((a.Bands[i * a.Bands.Length / 24] - (.72f * mean)) / Math.Max(.25f, 1 - (.72f * mean)), 0, 1);
            // with no music the lights breathe on, each in its own slow time, so the glass is never just switched off
            float idle = .30f + (.34f * MathF.Sin((_breath * (.42f + (i * .023f))) + (i * 1.9f)));
            _bands[i] = Ease(_bands[i], Math.Max(over, idle * _rest), _rest > .5f ? 2.5f : 26, _rest > .5f ? 2.5f : 5);
        }
        _clock = (_clock + (dt * (.12f + (.9f * _level) + (.14f * _rest)))) % 1000f;
        for (int i = 0; i < _runs.Length; i++) _runs[i] = Math.Min(_runs[i] + (dt * 52), Far);
        _kick *= MathF.Exp(-dt * 5.5f);
        if (Beat.Hit)
        {
            _kick = Math.Max(_kick, Beat.Pulse * 1.3f);
            _hits = (_hits + 1) % 997;
            // a run still on its way is never cut off for a new one
            int free = Array.IndexOf(_runs, Far);
            if (free >= 0 && !_quiet) _runs[free] = Near;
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
        d[6] = _treble;
        d[7] = _kick;
        d[8] = _clock;
        d[9] = _hits;
        var dock = _dock ?? DockOutline.Whole(frame, CornerRadius);
        d[10] = dock.Radius;
        dock.Put(d, 12, 40);
        d[44] = _kind switch { DockLight.Masses => .82f, DockLight.Neon or DockLight.Tube => .84f, DockLight.Dunes => .95f, DockLight.Ribbon => .94f, DockLight.Room => .90f, DockLight.Wires => .74f, DockLight.Shadows => .86f, DockLight.Layers => .80f, DockLight.Bounce or DockLight.Crystal or DockLight.Caustic or DockLight.Film or DockLight.Columns or DockLight.Drops => .86f, _ => .82f };
        (d[45], d[46], d[47]) = Tint switch
        {
            NeonTint.Pink => (1f, .07f, .36f),
            NeonTint.Red => (1f, .035f, .05f),
            NeonTint.Amber => (1f, .52f, .04f),
            NeonTint.Green => (.05f, 1f, .22f),
            NeonTint.Cyan => (.03f, .85f, .80f),
            NeonTint.Blue => (.06f, .34f, 1f),
            NeonTint.Violet => (.52f, .11f, 1f),
            NeonTint.White => (.95f, .88f, .80f),
            _ => (-1f, 0f, 0f),
        };
        d[48] = _start;
        Array.Copy(_runs, 0, d, 49, _runs.Length);
        // the light keeps a short afterglow, the same length at every frame rate
        // (a thin tube keeps none: on the moving swell it would leave copies of itself behind)
        d[11] = Fine(_kind) ? 0 : MathF.Exp(-Math.Clamp(frame.Dt, 0f, .1f) * (_kind switch { DockLight.Embers => 9, DockLight.Ribbon => 40, _ => 14 }));
        Array.Copy(_bands, 0, d, 16, 24);
    }

    private const string Header = """
        cbuffer DockLight : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Level;
            float Bass;
            float Treble;
            float Kick;
            float Clock;
            float Hits;
            float Radius;
            float Stay;
            float4 Box;      // the capsule: left, top, width, height, in DIPs
            float4 Bands[6];
            float4 Swell;    // the bulge of its top: height, middle, spread, flat top
            float Shade;     // how dark the glass is behind the light
            float3 Tone;     // the edge tube's colour; red below 0: it passes through several
            float Start;     // where the start button's part of the dock ends
            float3 Runs;     // the beats on their way along the ribbon
        };

        """ + ShaderHelpers + DockOutline.Hlsl + """

        // the glass is thick and its edge is ground round: near the outline it looks inward past itself. xy: how far
        // the sight is bent there, for a glass of this strength; z: 1 on the outline, 0 where the glass is flat
        float3 Bevel(float2 p, float strength)
        {
            float d = -Outline(p);
            float k = saturate(1 - d / 11.0);
            float2 n = float2(Outline(p + float2(.5, 0)) - Outline(p - float2(.5, 0)), Outline(p + float2(0, .5)) - Outline(p - float2(0, .5)));
            return float3(-n * k * k * strength, k);
        }

        // One glass tube seen from the front, d from its middle line: the gas (white in the middle, coloured at its skin),
        // the clear wall round it, and the light it throws on the glass behind.
        float3 Tube(float3 tint, float d, float r, float power, float reach)
        {
            float q = saturate(1 - d * d / (r * r)), o = max(d - r, 0);
            tint = pow(tint, 1.55);                                              // the screen's curve lifts the weaker channels again
            float3 c = (tint * sqrt(q) * 2.6 + float3(1, .93, .90) * pow(q, 4) * 1.15) * power;
            c += (tint * .4 + .05) * exp(-pow((d - r - .9) / .36, 2)) * (.06 + .16 * power);
            return c + tint * power * reach * (.50 * exp(-o / 2.4) + .13 * exp(-o / 8.0) + .03 * exp(-o / 24.0));
        }

        // How deep under the outline a point lies. The band along the top edge rides up on the swell as it is, so a tube
        // in it stays as thick there as everywhere else; the glass below takes up the difference.
        float Deep(float2 p)
        {
            float away = max(abs(p.x - Swell.y) - Swell.w, 0) / Swell.z;
            float half_ = .5 * Box.w, rise = Swell.x * exp(-.5 * away * away), t = p.y + rise;
            if (p.y < half_) p.y = t < 20 ? t : 20 + (t - 20) * (half_ - 20) / (half_ + rise - 20);
            return -SdfBox(p - .5 * Box.zw, .5 * Box.zw, Radius);
        }

        // the gas is never quite still
        float Gas(float s, float row) { return .90 + .10 * Noise(float2(s / 38.0 - Clock * 1.4, row)) + .05 * Noise(float2(s / 7.0 + Clock * 3.6, row + 9)); }

        // White light opened into its tones, t from rose (0) over amber, sea and blue to violet (1): a prism's order without
        // its school-book green. Evenly summed they are near white again.
        float3 Split(float t)
        {
            t = saturate(t) * 4;
            const float3 a = float3(1, .10, .24), b = float3(1, .50, .08), c = float3(.10, .74, .86), d = float3(.10, .32, 1), e = float3(.56, .13, 1);
            return (t < 1 ? lerp(a, b, t) : t < 2 ? lerp(b, c, smoothstep(0, 1, t - 1)) : t < 3 ? lerp(c, d, t - 2) : lerp(d, e, t - 3)) * float3(1.05, 1.42, .88);
        }

        float Fbm(float2 p)
        {
            float a = .5, s = 0;
            [unroll] for (int i = 0; i < 4; i++) { s += a * Noise(p); p = p * 2.03 + float2(17.1, 9.2); a *= .5; }
            return s / .94;
        }

        // the screen's curve lifts the dark parts; a light that lives from its contrast is handed over with that undone
        float3 Deepen(float3 c)
        {
            c = max(c, 0);
            float top = max(c.r, max(c.g, c.b));
            c = pow(c * (1 - exp(-top * 1.25)) / max(top, 1e-4), 1.247);
            c = lerp(dot(c, float3(.2126, .7152, .0722)), c, .74);               // the glass adds half as much colour again
            top = max(c.r, max(c.g, c.b));
            return c * (-log(max(1 - top / .95, .02)) / 1.05) / max(top, 1e-4);
        }

        // the colour of one of seven wavelengths, t from red (0) to violet (1); the seven add up to white
        float3 Hue(float t)
        {
            float3 c = saturate(float3(1.45 - abs(t * 4.0 - .55), 1.35 - abs(t * 4.0 - 1.75), 1.5 - abs(t * 4.0 - 3.05)));
            c.r += .30 * saturate((t - .82) * 6.0);
            return c / float3(2.7, 2.6, 2.6);
        }

        // how loud a sixth of the sound is
        float Loud(int i) { i = i % 6; return .5 * dot(Bands[i], .25) + .5 * max(max(Bands[i].x, Bands[i].y), max(Bands[i].z, Bands[i].w)); }

        // the lamps' own tones, warm and cold in turn, and the way round through them
        static const float3 Lamp[7] = { float3(1, .48, .10), float3(1, .17, .34), float3(.48, .22, 1), float3(.06, .60, .85), float3(1, .30, .14), float3(.14, .30, 1), float3(1, .68, .26) };

        float3 Ramp(float t)
        {
            t = frac(t) * 7.0;
            int i = min((int)t, 6);
            return lerp(Lamp[i], Lamp[(i + 1) % 7], smoothstep(0, 1, frac(t)));
        }

        """;

    private const string FeedbackMain = """

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float2 p = pos.xy / Dip - Box.xy;
            [branch] if (Outline(p) > .5) return 0;
            return float4(max(max(Light(p, Box.zw), 0), Last.Load(int3(int2(pos.xy), 0)).rgb * Stay), 1);
        }
        """;

    private const string ShowMain = """

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float3 c = Last.Load(int3(int2(pos.xy), 0)).rgb;
            // toned by its brightest channel, so a strong light stays amber instead of paling to beige
            float top = max(c.r, max(c.g, c.b));
            c *= (1 - exp(-top * 1.05)) / max(top, 1e-4) * .95;
            // a softer curve than the screen's own keeps the second and third channel down: deep amber, not tan
            c = pow(c, 1 / 1.45);
            c = saturate(c + (Hash(pos.xy + frac(Clock * 7.1) * 311.0) - .5) * .022 * saturate(max(c.r, c.g) * 4)) * Fade;
            // the dock's outline comes last, half a pixel in: whatever the light does, it ends where the glass ends
            float inside = saturate(-Outline(pos.xy / Dip - Box.xy) * Dip);
            c *= inside;
            // a lit pane is seen against a dark room: the glass is shaded behind the light, so a bright wallpaper does
            // not wash its colours out
            return float4(c, max(saturate(max(c.r, max(c.g, c.b))), Shade * inside * Fade));
        }
        """;

    private static string Body(DockLight kind) => kind switch
    {
        DockLight.Masses => """
            float3 Masses(float2 p, float2 S)
            {
                const float P = 158.0;
                float3 o = 0;
                float ci = floor(p.x / P);
                [unroll] for (int n = -1; n <= 1; n++)
                {
                    float id = ci + n;
                    float b = saturate(Band(.04 + .9 * Hash(float2(id, 3.1))) * 1.15);
                    float dir = Hash(float2(id, 5.7)) < .5 ? 1 : -1;                 // which way the light runs out
                    float x0 = (id + .5) * P - dir * P * .38 + 9.0 * sin(Clock * .5 + id * 2.4);
                    float e = (p.x - x0) * dir;                                      // 0 on the hard edge, growing inward
                    float reach = P * (.46 + .95 * b + .20 * Kick);
                    float t = saturate(e / reach);
                    float mid = S.y * (.30 + .40 * Hash(float2(id, 8.2)));
                    float tall = S.y * (.46 + .42 * b) * (1 - .30 * t);
                    float body = exp(-pow((p.y - mid) / tall, 2)) * smoothstep(-1.0, 1.4, e) * pow(1 - t, 1.6);
                    float h = Hash(float2(id, 11.3));                                // the tone it takes: amber, rose, violet, sea
                    float3 warm = lerp(float3(1.0, .60, .20), float3(1.0, .25, .03), smoothstep(0, .26, t));
                    warm = lerp(warm, float3(.55, .02, .015), smoothstep(.35, .95, t));
                    float3 cool = lerp(float3(.30, .42, 1.0), float3(.26, .05, .62), smoothstep(0, .7, t));
                    float wet = .78 + .44 * Noise(float2(p.x / 21.0 + id, p.y / 15.0 + Clock * .3));
                    float3 rose = lerp(float3(1.0, .44, .40), float3(.80, .05, .30), smoothstep(0, .45, t));
                    float3 sea = lerp(float3(.35, .86, .90), float3(.02, .26, .50), smoothstep(0, .5, t));
                    float3 tone = h < .48 ? warm : h < .68 ? rose : h < .86 ? cool : sea;
                    o += tone * body * wet * (.22 + 3.3 * b * b + .9 * b + .7 * Kick * b);
                    float edge = exp(-pow((e - .8) / 1.1, 2)) * exp(-pow((p.y - mid) / (tall * 1.15), 2));
                    float fringe = exp(-abs(e + 2.5) / 3.0) * exp(-pow((p.y - mid) / tall, 2));
                    o += float3(1.0, .80, .50) * edge * (.18 + 2.4 * b * b + 1.2 * Kick * b) + float3(.9, .06, .03) * fringe * .5 * b * b;
                }
                return o;
            }

            // seen through the thick glass: each colour a little aside, so every hard edge carries a seam of spectrum
            float3 Light(float2 p, float2 S)
            {
                float3 edge = Bevel(p, 15.0);
                float3 a = Masses(p + edge.xy * .8 - float2(2.6, 0), S), b = Masses(p + edge.xy, S), c = Masses(p + edge.xy * 1.25 + float2(3.2, 0), S);
                return float3(a.r, b.g, c.b) * (1 + 1.3 * edge.z * edge.z);
            }
            """,
        DockLight.Room => """

            // rooms of light one inside the other, each with a lit edge; the tones pass into one another very slowly
            float3 Light(float2 p, float2 S)
            {
                float deep = -Outline(p), x = p.x / S.x * .55;
                float3 c = Ramp(x + Clock * .024) * (.16 + .6 * Loud(0));
                [unroll] for (int i = 1; i < 4; i++)
                {
                    float d = deep - 8.0 * i;
                    float glow = exp(-max(d, 0) / 9.0);
                    c = lerp(c, Ramp(x + Clock * .024 * (1 + .35 * i) + .19 * i) * (.10 + .5 * Loud(i) + .75 * glow * (.45 + Loud(i + 1))), smoothstep(-1.0, 1.2, d));
                }
                return c * (.92 + .16 * Noise(float2(p.x / 160.0 + Clock * .1, 1)));
            }
            """,
        DockLight.Wires => """

            // upright wires that glow from red to white as their part of the sound heats them, and warm the glass around
            float3 Light(float2 p, float2 S)
            {
                float3 o = float3(.08, .02, .11) * (1.6 - p.y / S.y);
                float gap = 13.0, here = floor(p.x / gap), away = (p.y - .5 * S.y) / (.5 * S.y);
                [unroll] for (int k = -3; k <= 3; k++)
                {
                    float id = here + k, u = fmod(id + 1200.0, 12.0) * .5;
                    float b = lerp(Loud((int)u), Loud((int)u + 1), frac(u));
                    float h = (.18 + 1.15 * b * (.55 + .75 * Noise(float2(id * .37, Clock * .7)))) * (1 - .38 * away * away);
                    float d = abs(p.x - (id + .5) * gap);
                    float3 metal = float3(smoothstep(0, .38, h), smoothstep(.22, .95, h) * .82, smoothstep(.55, 1.15, h) * .75);
                    float3 halo = lerp(float3(.75, .05, .12), float3(1.0, .42, .10), smoothstep(.2, .8, h));
                    o += halo * h * h * exp(-d / 8.5) * .75 + metal * saturate((1.4 - d) * 1.3) * 1.5;
                }
                return o;
            }
            """,
        DockLight.Shadows => """

            // three lamps of different tones behind one row of posts: every post throws three shadows, and in each of them
            // the other two lamps mix
            float3 Light(float2 p, float2 S)
            {
                const float3 tint[3] = { float3(.85, .36, .06), float3(.16, .55, 1.35), float3(.80, .07, .42) };
                const float gap = 58.0;
                float y = S.y - p.y;
                float3 o = 0;
                [unroll] for (int j = 0; j < 3; j++)
                {
                    float lean = (j - 1) * (.55 + .35 * Loud(j * 2)) + .22 * sin(Clock * .42 + j * 2.0);
                    float u = abs(frac((p.x - lean * (y + 10.0)) / gap) - .5) * gap;
                    float soft = .8 + y * .11;
                    float lit = 1 - smoothstep(.5 * gap - 13.0 - soft, .5 * gap - 13.0 + soft, u);
                    o += tint[j] * lit * (.08 + .62 * Loud(j * 2 + 1)) * (.72 + .4 * Noise(float2(p.x / 150.0 + j * 7.0, Clock * .2))) * (1.1 - .35 * y / S.y);
                }
                return o;
            }
            """,
        DockLight.Layers => """

            // level layers of light, sharp below and soft above, each as bright as its part of the sound
            float3 Light(float2 p, float2 S)
            {
                float y = S.y - p.y, x = p.x / S.x;
                float3 c = float3(.04, .03, .09);
                [unroll] for (int i = 5; i >= 0; i--)
                {
                    float d = y - (1.0 + 10.5 * i);
                    float b = Loud(i) * (.45 + 1.1 * Noise(float2(x * 5.0 + i * 9.0 + 40.0 + Clock * .15 * (i % 2 ? 1 : -1), i)));
                    float3 tint = Ramp(x * .35 + i * .145 + Clock * .016);
                    float up = saturate(d * Dip + .5);
                    c *= 1 - .45 * up * exp(-max(d, 0) / 16.0);
                    c += tint * up * (.05 + 1.9 * b * b) * exp(-max(d, 0) / (3.0 + 13.0 * b));
                    c += lerp(tint, float3(1, .95, .9), .5) * (.10 + b) * exp(-d * d / .7);
                }
                return c;
            }
            """,
        DockLight.Neon => """

            // three glass tubes one inside the other, following the dock's own outline side by side in the band round the
            // icons and the clock; each is lit all the way, and a brighter stretch runs in it, each its own way
            float3 Light(float2 p, float2 S)
            {
                const float3 tint[3] = { float3(1.0, .07, .36), float3(.07, .42, 1.0), float3(1.0, .36, .05) };
                float deep = Deep(p), round_ = (p.y < .5 * S.y ? p.x : 2 * S.x - p.x) / S.x * .5;
                float3 o = 0;
                [unroll] for (int i = 0; i < 3; i++)
                {
                    float run = .5 + .5 * cos(6.2832 * (round_ * 2.0 - Clock * (.22 + .07 * i) * (i == 1 ? 1 : -1) + i * .33));
                    float power = Gas(p.x, i * 3.0) * (.40 + .30 * Loud(i * 2) + run * run * (.42 + .50 * Loud(i * 2 + 1)) + .22 * Kick);
                    o += Tube(tint[i], abs(deep - 3.6 - 4.7 * i), 1.2, power, .50);
                }
                return o;
            }
            """,
        DockLight.Tube => """

            // one tube along the edge of the glass, in one colour or passing slowly from blue through violet to pink
            float3 Light(float2 p, float2 S)
            {
                float m = .5 - .5 * cos(6.2832 * (p.x / S.x * .5 - Clock * .035));
                float3 flow = m < .5 ? lerp(float3(.07, .40, 1.0), float3(.58, .12, 1.0), m * 2) : lerp(float3(.58, .12, 1.0), float3(1.0, .08, .36), m * 2 - 1);
                float3 tint = Tone.r < 0 ? flow : Tone;
                float power = Gas(p.x, 1) * (.60 + .42 * Loud(0) + .16 * Loud(3) + .30 * Kick);
                return Tube(tint, abs(Deep(p) - 3.6), 1.4, power, 1);
            }
            """,
        DockLight.Dunes => """

            float Ridge(float x, float i) { return 50.0 - 10.0 * i + 15.0 * (Noise(float2(x, i * 3.7)) - .5) + 5.0 * abs(frac(x * .8) - .5); }

            // dunes behind dunes in the last light, sand blowing off their crests with the music
            float3 Light(float2 p, float2 S)
            {
                float y = S.y - p.y;
                float3 c = lerp(float3(1.0, .50, .24), float3(.26, .16, .46), smoothstep(20.0, 68.0, y));
                float r = length(float2(p.x - S.x * .80, y - 50.0));
                c += float3(1.0, .72, .40) * (saturate(9.0 - r) * .7 + (.42 + .4 * Bass) * exp(-r / 42.0));
                [unroll] for (int i = 0; i < 5; i++)
                {
                    float x = p.x / (150.0 - 18.0 * i) + i * 7.3 + Clock * .012 * i;
                    float h = Ridge(x, i), lee = x + (h - y) * (.011 + .003 * i) + .05 * (Noise(float2(p.x / 60.0, y / 14.0 + i)) - .5);
                    // the crest runs down the dune at a slant, sunlit on one side and in shade on the other
                    float slope = smoothstep(.12, .88, .5 + (Ridge(lee + .05, i) - Ridge(lee - .05, i)) * .62);
                    float3 sand = lerp(float3(.34, .10, .24), float3(1.0, .50, .18), slope) * (1.0 - .13 * i);
                    sand *= .9 + .12 * sin((y - h) * 1.4 + 6.0 * Noise(float2(p.x / 24.0, i)));
                    c = lerp(c, sand, saturate((h - y) * Dip + .5));
                    c += float3(1.0, .66, .34) * exp(-abs(y - h - 1.5) / 1.8) * Noise(float2(p.x / 9.0 - Clock * 7.0, i)) * (.10 + .75 * Bands[i].y);
                }
                return c * .74;
            }
            """,
        DockLight.Embers => """
            float3 Light(float2 p, float2 S)
            {
                float up = S.y - p.y;
                // neighbouring stretches of the bed listen to bands of their own, melting into each other
                float at = p.x / 74.0;
                float i = floor(at), f = smoothstep(.15, .85, at - i);
                float b = lerp(Band(.03 + .92 * Hash(float2(i, 2.2))), Band(.03 + .92 * Hash(float2(i + 1, 2.2))), f);
                b = saturate(b * 1.1 + .25 * Kick * Bass);
                float tall = 4.0 + S.y * .44 * b;
                float churn = Noise(float2(p.x / 17.0, up / 15.0 - Clock * 2.6)) * .65 + Noise(float2(p.x / 6.5, up / 7.0 - Clock * 4.4)) * .35;
                float heat = exp(-up / tall) * (.08 + 1.25 * b) * (.25 + 1.3 * churn);
                float3 o = float3(1.0, .17, .025) * heat * 1.5;
                o += float3(1.0, .55, .14) * pow(saturate(heat), 2) * 1.5;
                // coals: white-hot grains in the bed itself
                float coal = smoothstep(.55, .9, Noise(float2(p.x / 5.0, floor(Clock * 1.5) * 3.0 + up / 5.0)));
                o += float3(1.0, .74, .38) * coal * exp(-up / 4.5) * (.08 + 1.7 * b * b);
                // sparks thrown up by a hit
                float2 c = float2(p.x / 13.0, (up - (1 - saturate(Kick)) * 52.0) / 13.0);
                float2 q = floor(c), g = frac(c) - .5;
                float spark = step(.90, Hash(q + Hits * 3.1)) * exp(-dot(g, g) * 150.0);
                o += float3(1.0, .60, .22) * spark * saturate(Kick) * 2.0 * smoothstep(S.y, 8.0, up);
                return o;
            }
            """,
        DockLight.Blinds => """
            float3 Light(float2 p, float2 S)
            {
                const float pitch = 23.0;
                float x = p.x + (p.y - S.y * .5) * .34;                          // the slats lean
                float at = x / pitch, i = floor(at), g = abs(at - i - .5) * 2;   // 0 in the middle of a gap, 1 on a slat
                float b = Band(.03 + .92 * Noise(float2(i * .37, 6.6)));
                float open = saturate(.04 + .62 * b + .16 * Kick);
                float slit = smoothstep(open + .16, open - .10, g);
                // the sun behind: three low lights, on the bass, the middle and the top
                float3 sun = 0;
                float s1 = exp(-pow((p.x / S.x - .20) / .17, 2)), s2 = exp(-pow((p.x / S.x - .54) / .15, 2)), s3 = exp(-pow((p.x / S.x - .85) / .14, 2));
                sun += float3(1.0, .36, .07) * (.22 + 1.7 * s1 * Bass);
                sun += float3(1.0, .52, .17) * 1.7 * s2 * Band(.45);
                sun += float3(.95, .16, .11) * 1.7 * s3 * Band(.8);
                float fall = .45 + .75 * exp(-pow((p.y / S.y - .62) / .42, 2));
                float3 o = sun * slit * fall * (.10 + 1.25 * b);
                // the lit lip of each slat, and a breath of teal on its face
                float lip = exp(-pow((g - open - .06) / .06, 2)) * step(.02, open);
                o += float3(1.0, .76, .46) * lip * (.03 + .95 * b * b) * (.4 + .6 * fall);
                o += float3(.01, .055, .075) * smoothstep(open, 1.0, g) * (.25 + .9 * Level);
                return o;
            }
            """,
        DockLight.Prism => """
            float Beams(float2 p, float2 S, float t)
            {
                const float P = 124.0;
                float o = 0;
                float ci = floor(p.x / P);
                [unroll] for (int n = -1; n <= 1; n++)
                {
                    float id = ci + n;
                    float b = Band(.04 + .9 * Hash(float2(id, 4.9)));
                    float power = .07 + 2.7 * b * b + .7 * Kick * b;
                    float from = Hash(float2(id, 6.1)) < .5 ? p.y : S.y - p.y;       // enters at the top or at the bottom
                    float lean = (Hash(float2(id, 9.4)) - .5) * 2.2;
                    float enter = (id + .3 + .4 * Hash(float2(id, 1.9))) * P + 10.0 * sin(Clock * .6 + id * 1.7);
                    // the glass bends every colour by its own angle: together where they enter, a fan where they leave
                    float bend = lean + (t - .42) * (.9 + 1.25 * b) * (lean < 0 ? -1 : 1);
                    float away = p.x - (enter + bend * from);
                    float wide = 1.3 + .058 * from + 1.5 * b;
                    o += exp(-pow(away / wide, 2)) * power * (1.25 - .55 * from / S.y);
                    o += exp(-abs(away) / (wide * 5.0)) * power * .13;
                }
                return o;
            }

            float3 Light(float2 p, float2 S)
            {
                float3 o = 0;
                [loop] for (int i = 0; i < 7; i++)
                {
                    float t = i / 6.0;
                    float3 edge = Bevel(p, 12.0 + 12.0 * t);
                    o += Hue(t) * Beams(p + edge.xy, S, t) * (1 + 1.2 * edge.z * edge.z);
                }
                // the green of a school rainbow is held back: amber, rose and blue carry it
                return o * float3(1.75, 1.12, 1.62);
            }
            """,
        DockLight.Bounce => """

            float3 Light(float2 p, float2 S)
            {
                float T = Clock * 2, far = p.x / S.x, y = S.y - p.y;
                float3 o = 0;
                [loop] for (int j = 0; j < 2; j++)
                {
                    float P = 250.0 + 90.0 * j, slope = 2 * S.y / P, b = lerp(Loud(j * 3), Loud(j * 3 + 2), far);
                    [loop] for (int i = 0; i < 14; i++)
                    {
                        // every tone has a stride of its own, so what enters as one white beam comes apart on the way
                        float t = i / 13.0;
                        float at = (p.x + j * 96.0 + 26.0 * sin(T * .14 + j * 2.0)) / P * (1 + (t - .5) * (.012 + .075 * far + .02 * b));
                        float d = abs(y - abs(frac(at) * 2 - 1) * S.y) / sqrt(1 + slope * slope), w = 1 + 3.4 * far;
                        o += Split(t) * (exp(-d * d / (w * w)) * 2.6 + exp(-d / 8.0) * .20) * (.22 + 1.25 * b) * (1 + .5 * exp(-min(y, S.y - y) / 5.0));
                    }
                }
                return Deepen(o * .13 * (1 - .42 * smoothstep(.55, 1.0, far)));
            }
            """,
        DockLight.Crystal => """

            float3 Light(float2 p, float2 S)
            {
                const float lean = .62, w = 84.3;
                float T = Clock * 2, y = S.y - p.y, a = (p.x + y * lean) / w, b = (p.x - y * lean) / w;
                float2 id = floor(float2(a, b));
                float2 face = float2(Hash(id + 3.0), Hash(id + 60.3)) - .5;
                float lit = .5 + .5 * sin(T * .4 + Hash(id) * 6.28);                    // the faces catch the light in turn
                float3 o = 0;
                [loop] for (int i = 0; i < 12; i++)
                {
                    float t = i / 11.0, s = 0;
                    float2 q = float2(p.x, y) + face * float2(130, 60) * (1 + .62 * t) + float2(T * 5, 0);
                    [unroll] for (int m = 0; m < 2; m++)
                    {
                        float gap = m == 0 ? 92.0 : 137.0, x = (q.x + q.y * (m == 0 ? .8 : -.6) + m * 31.0) / gap;
                        float u = abs(frac(x) - .5) * gap, loud = Loud((int)fmod(floor(x) + 600.0, 6.0));
                        s += (exp(-u * u / (10 + 60 * loud)) + .22 * exp(-u / 16.0)) * (.16 + 1.25 * loud);
                    }
                    o += Split(t) * s;
                }
                o *= .158 * (.30 + .95 * lit);
                float edge = min(min(frac(a), 1 - frac(a)), min(frac(b), 1 - frac(b))) * w * .85;
                o += float3(.80, .88, 1) * (exp(-edge / .6) * .30 + exp(-edge / 6.0) * .07) * (.35 + lit);
                return Deepen(o + Ramp(Hash(id + 9.0) + T * .01) * .05 * (1 + lit));
            }
            """,
        DockLight.Caustic => """

            float3 Light(float2 p, float2 S)
            {
                float T = Clock * 2;
                // the bends of a water surface made of five waves: where it focuses the light, the fold is bright
                float3 bend = 0;
                [unroll] for (int i = 0; i < 5; i++)
                {
                    float turn = i * 1.27 + .3, k = .030 + .011 * i;
                    float2 u = float2(cos(turn), sin(turn));
                    float at = dot(float2(p.x, S.y - p.y), u) * k + T * (.22 + .05 * i) * (i % 2 == 0 ? 1 : -1) + i * 2.3 + 1.3 * sin(p.x * .007 + i);
                    bend += float3(u.x * u.x, u.y * u.y, u.x * u.y) * cos(at) * k * k;
                }
                float3 o = 0;
                [loop] for (int n = 0; n < 26; n++)
                {
                    float t = (n + Hash(p * Dip + n)) / 26.0, deep = (330 + 90 * Loud(1) + 40 * Kick) * (1 + .75 * t);
                    float s = .16 / (abs((1 - deep * bend.x) * (1 - deep * bend.y) - deep * deep * bend.z * bend.z) + .10);
                    o += Split(t) * s * s;
                }
                return Deepen(o * .121 * (.30 + 1.1 * lerp(Loud(0), Loud(3), p.x / S.x)));
            }
            """,
        DockLight.Film => """

            float3 Light(float2 p, float2 S)
            {
                float T = Clock * 2, y = S.y - p.y, x = p.x / S.x;
                float2 q = float2(p.x, y) / float2(210, 58);
                float a = Fbm(q + float2(T * .035, -T * .02)), b = Fbm(q * 1.1 + float2(a * 2.2 - T * .03, a * 1.3 + T * .025));
                float thick = b * 2.7 + .55 * (1 - y / S.y) + a * .8 + .10 * Kick + T * .012;
                float glint = pow(saturate(.5 + .5 * cos(6.2832 * (b * 3.1 + a * 1.4 - T * .02))), 3);
                float loud = lerp(lerp(Loud(2), Loud(0), smoothstep(0, .5, x)), Loud(4), smoothstep(.5, 1, x));
                float3 o = Split(.5 - .5 * cos(3.1416 * thick)) * (.10 + .24 * (.5 + .5 * cos(12.566 * thick)) + .85 * glint) * (.35 + 1.05 * loud);
                return Deepen(o + float3(1, .96, .92) * pow(glint, 9) * .22);
            }
            """,
        DockLight.Columns => """

            // one bar: the light enters white at its left edge and opens to the right; d from that edge
            float3 Bar(float d, float wide, float loud, float fall)
            {
                float t = d / wide;
                float3 tone = Split(t);
                tone = max(lerp(dot(tone, .33), tone, 1.55), 0) * (1 - .35 * exp(-pow((t - .40) / .10, 2)));
                return (tone * step(0, t) * exp(-t * 1.5) * smoothstep(1.25, .8, t) * (.05 + 1.45 * loud) * .8
                    + float3(1, .97, .93) * (exp(-d * d / .55) * (.12 + 1.3 * loud) + exp(-abs(d) / 4.0) * .16 * loud)) * fall;
            }

            float3 Light(float2 p, float2 S)
            {
                const float w = 31.0;
                float T = Clock * 2, up = (p.y - .5 * S.y) / (.5 * S.y);
                // the start button stands in one bar of its own, from the dock's end to the line beside it
                if (p.x < Start - .5) return Deepen(Bar(p.x - 1.5, Start * .95, .30 + .45 * Loud(0), 1 - .35 * up * up));
                float x = p.x - Start, here = floor(x / w);
                float3 o = 0;
                [unroll] for (int j = -2; j <= 1; j++)
                {
                    float n = here + j;
                    if (n < 0) continue;
                    float h = Hash(float2(n, 3)), loud = Loud((int)fmod(n * 5, 6.0)) * (.45 + .85 * Noise(float2(n * .7, T * .35)));
                    float off = up - .41 * (h - .5);
                    o += Bar(x - (n + (n < 1 ? 0 : .75 * h)) * w, 18 + 44 * loud, loud * .85, 1 - .55 * off * off * (1.2 - loud));
                }
                return Deepen(o);
            }
            """,
        DockLight.Drops => """

            float3 Light(float2 p, float2 S)
            {
                float T = Clock * 2;
                float2 at = float2(p.x, S.y - p.y);
                float3 o = 0;
                [loop] for (int j = 0; j < 13; j++)
                {
                    float loud = Loud(j);
                    float2 q = at - float2(S.x * frac(j * .618 + .02) + 16 * sin(T * .15 + j * 2.4), S.y * .5 + 22 * sin(T * .19 + j * 1.9));
                    float R = 20 + 24 * Hash(float2(j, 3)) + 18 * loud + 5 * Kick * loud, r = length(q);
                    if (r > R * 1.6) continue;
                    float side = .25 + .75 * pow(saturate(.5 + .5 * dot(q / max(r, .1), float2(-.507, .862))), 1.5);
                    [loop] for (int i = 0; i < 12; i++)
                    {
                        float t = i / 11.0, d = r - R * (1 - .34 * t);
                        o += Split(t) * .167 * (exp(-d * d / 7.0) * 1.8 + step(d, 0) * exp(d / 10.0) * .30) * side * (.16 + 1.3 * loud);
                    }
                    float2 g = q - float2(-.302, .36) * R;
                    o += float3(1, .98, .95) * exp(-dot(g, g) / 3.0) * (.15 + .8 * loud);
                }
                return Deepen(o);
            }
            """,
        DockLight.Fluted => """
            // the room behind the glass: soft lights of many tones, each on a band
            float3 Room(float2 p, float2 S)
            {
                const float P = 104.0;
                float3 o = 0;
                float ci = floor(p.x / P);
                [unroll] for (int n = -1; n <= 1; n++)
                {
                    float id = ci + n;
                    float b = Band(.04 + .9 * Hash(float2(id, 2.6)));
                    float2 c = float2((id + .5) * P + 26.0 * sin(Clock * .55 + id * 2.1), S.y * (.5 + .30 * sin(Clock * .4 + id * 3.7)));
                    float2 q = (p - c) / float2(30.0 + 40.0 * b, 20.0 + 26.0 * b);
                    float h = Hash(float2(id, 12.7));
                    float3 tone = h < .34 ? float3(1.0, .40, .06) : h < .56 ? float3(1.0, .13, .10) : h < .72 ? float3(.92, .10, .42) : h < .87 ? float3(.24, .16, .95) : float3(.03, .55, .72);
                    float3 heart = lerp(tone, float3(1.0, .82, .58), .55);
                    float f = dot(q, q);
                    o += (tone * exp(-f) + heart * exp(-f * 5.0) * b) * (.06 + 1.55 * b * b + .35 * Kick * b);
                }
                return o;
            }

            float3 Light(float2 p, float2 S)
            {
                const float flute = 13.0;
                float3 edge = Bevel(p, 16.0);
                float u = frac(p.x / flute) * 2 - 1;                             // across one flute
                float slope = u * (1 + .45 * u * u);                              // its round face
                // every colour is bent by its own amount, so each flute edges its lights with the next tone
                float3 o;
                o.r = Room(p + edge.xy * .85 + float2(slope * 33.0, 0), S).r;
                o.g = Room(p + edge.xy + float2(slope * 40.0, 0), S).g;
                o.b = Room(p + edge.xy * 1.2 + float2(slope * 48.0, 0), S).b;
                float lit = max(o.r, max(o.g, o.b));
                o *= .62 + .50 * (1 - u * u);                                     // darker in the grooves
                o += float3(1.0, .90, .78) * exp(-pow((u + .52) / .11, 2)) * lit * .30;
                return o * (1 + 1.1 * edge.z * edge.z);
            }
            """,
        DockLight.PillarsEdge => """

            // upright lights in the blue of the warm masses' cool edge. Each stands on its own band: the band draws it out,
            // and it trembles on the way, its ends more than its middle
            float3 Pillars(float2 p, float2 S)
            {
                const float P = 74.0;
                float3 o = 0;
                float ci = floor(p.x / P);
                [unroll] for (int n = -1; n <= 1; n++)
                {
                    float id = ci + n;
                    float b = saturate(Band(.04 + .9 * Hash(float2(id, 3.1))) * 1.15);
                    float slow = Noise(float2(Clock * 7.0, id * 7.3)) - .5, fast = Noise(float2(Clock * 21.0, id * 3.7 + 40.0)) - .5;
                    float shake = slow + .55 * fast;
                    float power = (.16 + 2.5 * b * b + .8 * b + .7 * Kick * b) * (1 + .5 * fast * b);
                    float x0 = (id + .28 + .44 * Hash(float2(id, 5.7))) * P;
                    // the line itself shivers along its height
                    x0 += (Noise(float2(p.y / 13.0 + id * 5.0, Clock * 11.0)) - .5) * (.6 + 3.4 * b);
                    float h = Hash(float2(id, 11.3));
                    float3 deep = h < .74 ? float3(.02, .30, .62) : float3(.07, .19, .80);        // the sea and the cool of the masses
                    float3 lit = h < .74 ? float3(.42, .90, 1.0) : float3(.40, .62, 1.0);
                    float half_ = S.y * min(.10 + .27 * b + .30 * shake * (.25 + b) + .10 * Kick * b, .47);
                    float mid = S.y * (.44 + .12 * Hash(float2(id, 8.2)));
                    float v = abs(p.y - mid) / max(half_, 3.0);
                    float along = exp(-pow(v, 5) * .9);
                    float e = (p.x - x0) * (Hash(float2(id, 9.9)) < .5 ? 1 : -1);
                    float t = saturate(e / (13.0 + 34.0 * b));
                    float wet = .78 + .44 * Noise(float2(p.x / 17.0 + id, p.y / 13.0 + Clock * .5));
                    float body = smoothstep(-.8, .8, e) * pow(1 - t, 1.5) * exp(-pow(v * (1 + .12 * t), 5) * .9);
                    o += lerp(lit, deep, smoothstep(0, .45, t)) * body * wet * power * .62;
                    o += lit * exp(-e * e / 1.5) * along * power * 1.15 + deep * exp(-abs(e) / 5.0) * along * power * .20;
                }
                return o;
            }

            // through the thick glass each colour stands a little aside, so the hard edges carry a seam of violet and sea
            float3 Light(float2 p, float2 S)
            {
                float3 edge = Bevel(p, 13.0);
                float3 a = Pillars(p + edge.xy * .8 - float2(1.3, 0), S), b = Pillars(p + edge.xy, S), c = Pillars(p + edge.xy * 1.25 + float2(1.1, 0), S);
                return float3(a.r, b.g, c.b) * (1 + 1.1 * edge.z * edge.z);
            }
            """,
        DockLight.Ribbon => """
            // The ribbon is lit by a path tracer (LightRibbon.png, square roots of the light): red what its edges give, green
            // what its glass gives when all of it burns, blue the glare round the edges. Light only adds up, so the music
            // can turn each part of it up and down here and the reflections in the wet floor stay true.
            Texture2D Traced : register(t1);

            // every 50 DIPs from 50 left of the picture: how far along the ribbon that is, its foot and its top there
            static const float3 Way[31] = { float3(80.48, 51.07, 25.51), float3(77.37, 57.68, 30.77), float3(75.13, 61.49, 33.81), float3(73.40, 62.98, 34.99), float3(71.82, 63.68, 35.55), float3(70.34, 63.66, 35.53), float3(68.92, 62.87, 34.91), float3(67.54, 61.27, 33.63), float3(66.15, 58.77, 31.64), float3(64.69, 55.16, 28.76), float3(63.01, 49.68, 24.41), float3(60.97, 42.76, 18.90), float3(58.57, 35.28, 12.95), float3(56.01, 28.73, 7.75), float3(53.67, 24.74, 4.58), float3(51.39, 22.13, 2.51), float3(49.15, 20.64, 1.32), float3(46.96, 20.53, 1.24), float3(44.79, 22.35, 2.68), float3(42.48, 26.57, 6.03), float3(40.21, 31.91, 10.28), float3(38.14, 37.40, 14.64), float3(36.33, 42.40, 18.62), float3(34.72, 46.56, 21.92), float3(33.22, 50.57, 25.11), float3(31.82, 54.46, 28.21), float3(30.51, 58.09, 31.10), float3(29.26, 61.33, 33.68), float3(28.04, 64.04, 35.84), float3(26.81, 66.07, 37.45), float3(25.52, 67.20, 38.35) };

            float3 Along(float x)
            {
                float f = clamp(x / 50.0 + 1, 1, 28.99);
                int i = (int)f;
                float t = f - i;
                float3 a = Way[i - 1], b = Way[i], c = Way[i + 1], d = Way[min(i + 2, 30)];
                return .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
            }

            // the light drawn out along the glass, as if the thing that left it were still pulling
            float Drag(float s, float z)
            {
                float2 q = float2(s * .22 - Clock * 3.0, z * 8.0);
                float a = .5, v = 0;
                [unroll] for (int i = 0; i < 5; i++) { v += a * Noise(q); q = q * 2.03 + float2(17.1, 9.2); a *= .6; }
                return v / 1.153;
            }

            float3 Light(float2 p, float2 S)
            {
                // the picture fills the height; a dock longer than it draws it out, a shorter one shows its middle
                float2 at = float2((p.x - .5 * S.x) / max(S.y / 68.0, S.x / 1400.0) + 700.0, p.y / S.y * 68.0);
                float3 way = Along(at.x);
                float2 uv = at / float2(1400.0, 68.0), half_ = float2(0, .22 / Dip / S.y);
                float3 lit = .5 * (Traced.SampleLevel(Linear, uv - half_, 0).rgb + Traced.SampleLevel(Linear, uv + half_, 0).rgb);
                lit *= lit;

                float z = (way.y - at.y) / (way.y - way.z);
                float wet = smoothstep(.02, -.25, z);                              // below its foot stands the reflection
                float drag = lerp(.34 + 2.5 * smoothstep(.34, .80, Drag(way.x, abs(z))), 1.0, .35 * wet);

                // every beat sends one stretch of white-hot light down the ribbon, a comet with its tail behind it
                float run = 0;
                [unroll] for (int i = 0; i < 3; i++)
                {
                    float e = way.x - Runs[i];
                    run += exp(-e * e / (e > 0 ? 2.2 : 22.0));
                }
                run = min(run, 1.2);

                float loud = Band(saturate(uv.x));
                float glass = .16 + .34 * Level + .42 * Bass + .55 * loud * loud * Level + .22 * Kick;
                float edge = .50 + .75 * Level + .55 * Bass + .45 * Kick;

                const float3 ice = float3(.27, .80, 1.0);
                float3 o = ice * lit.g * drag * (glass + 1.9 * run);
                o += lerp(ice, float3(.92, .98, 1.0), smoothstep(.02, .30, lit.r)) * max(lit.r - .004, 0) * edge * (3.4 + 3.0 * run);
                o += ice * max(lit.b - .012, 0) * (edge * .9 + 3.0 * run);
                o += float3(.85, .96, 1.0) * lit.g * lit.g * run * 3.2;                     // its heart is white
                return Deepen(o);
            }
            """,
        _ => """
            float3 Light(float2 p, float2 S)
            {
                float d = max(-Outline(p), 0);                                   // how deep inside the glass
                float below = smoothstep(.2, .8, p.y / S.y);
                float at = p.x / 96.0 + step(.5, p.y / S.y) * 13.0;
                float i = floor(at), f = smoothstep(.1, .9, at - i);
                float b = lerp(Band(.03 + .92 * Hash(float2(i, 7.4))), Band(.03 + .92 * Hash(float2(i + 1, 7.4))), f);
                b = saturate(b * 1.1);
                float deep = 1.8 + 9.5 * b + 3.5 * Kick;
                float glow = exp(-d / deep) * (.06 + 1.25 * b * b + .22 * Kick);
                float core = exp(-d / 1.1) * (.16 + 1.6 * b + .8 * Kick);
                float3 low = float3(1.0, .36, .06), high = float3(.95, .10, .20);
                float3 tint = lerp(high, low, below);
                tint = lerp(tint, float3(.10, .46, .85), .85 * smoothstep(.62, .80, Noise(float2(at * .8, 3.3))));
                float3 o = tint * glow * 1.35 + lerp(tint, float3(1.0, .84, .62), .6) * core;
                return o * (.88 + .24 * Noise(float2(p.x / 9.0, p.y / 9.0 + Clock)));
            }
            """,
    };
}
