using System.Runtime.InteropServices;
using Floe.App.Effects.Derezz;
using Floe.App.Services;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// The unseen world's smoke round the whole dock: it wears off the capsule's outer line and drifts away from it, in
/// strands of white and of the colour of the icon it passes. The same field as Smoke.hlsl and the icon's F11: every
/// pixel follows the wind back and gathers what the outline let go on the way, so there is nothing to keep between frames.
/// </summary>
public sealed class DockSmokeScene : FeedbackGpuScene
{
    /// <summary>How many places along the dock have a colour of their own.</summary>
    public const int Tones = 24;

    // the field's own clock runs in whole texture turns, so it comes round without a jump
    private const float Turn = 256;
    private const int ConstantFloats = 40 + (Tones * 4);

    private readonly float _start = Random.Shared.NextSingle() * Turn;
    private float _clock;
    private ID3D11Texture2D? _noise;
    private ID3D11ShaderResourceView? _noiseView;
    private volatile DockOutline? _dock;
    private volatile float[]? _tones;

    public DockSmokeScene(SmokeStyle style) : base(ConstantFloats, $"#define SMOKE_STYLE {(int)style}\n" + Header + Main, Header + Show) => _clock = _start;

    /// <summary>The capsule in the layer; set from the UI thread, read on the render thread. Null draws nothing.</summary>
    public DockOutline? Dock { get => _dock; set => _dock = value; }

    /// <summary>rgb and a spare, <see cref="Tones"/> times from the capsule's left end to its right; a new array every time.</summary>
    public float[]? Colours { get => _tones; set => _tones = value; }

    protected override ID3D11ShaderResourceView? Extra => _noiseView;

    public override void Initialize(ID3D11Device device)
    {
        base.Initialize(device);
        var picture = SmokeNoise.Texture;
        int width = picture.PixelWidth, height = picture.PixelHeight;
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var desc = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable);
            _noise = device.CreateTexture2D(desc, new[] { new SubresourceData(handle.AddrOfPinnedObject(), (uint)width * 4) });
            _noiseView = device.CreateShaderResourceView(_noise);
        }
        finally
        {
            handle.Free();
        }
    }

    public override void ReleaseDevice()
    {
        base.ReleaseDevice();
        _noiseView?.Dispose(); _noiseView = null;
        _noise?.Dispose(); _noise = null;
    }

    protected override void Advance(GpuFrame frame) => _clock = (_clock + Math.Clamp(frame.Dt, 0f, .1f)) % Turn;

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        var dock = _dock;
        d[3] = dock is null ? 0 : Math.Clamp(frame.Fade, 0, 1);
        d[4] = _clock;
        dock ??= DockOutline.Whole(frame, 22);
        d[5] = dock.Radius;
        dock.Put(d, 8, 12);
        PutBands(16, frame);
        if (_tones is { Length: Tones * 4 } tones) Array.Copy(tones, 0, d, 40, tones.Length);
        else Array.Fill(d, 1f, 40, Tones * 4);
    }

    private const string Header = """
        cbuffer DockSmoke : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Clock;
            float Radius;
            float2 Spare;
            float4 Box;      // the capsule: left, top, width, height, in DIPs
            float4 Swell;    // the bulge of its top: height, middle, spread, flat top
            float4 Bands[6];
            float4 Tone[24]; // the icons' colours along the dock
        };

        """ + ShaderHelpers + DockOutline.Hlsl;

    private const string Main = """

        Texture2D Wind : register(t1);

        #define LIFE 1.7
        #define STEPS 40

        // SmokeNoise: rg a divergence-free wind, b a cloud
        float3 NZ(float2 q) { return Wind.SampleLevel(Linear, (frac(q / 256.0) * 256.0 + 1.0) / 258.0, 0).rgb; }

        float3 Fire(float l)
        {
            float3 r = lerp(float3(.03, .027, .02), float3(.486, .227, .059), saturate(l / .2));
            r = lerp(r, float3(.70, .41, .11), saturate((l - .2) / .2));
            r = lerp(r, float3(.86, .65, .14), saturate((l - .4) / .25));
            return lerp(r, float3(1, .93, .65), saturate((l - .65) / .35));
        }

        // p is measured from the capsule's corner; the speeds the noise runs at are whole numbers (see Turn)
        float2 Vel(float2 p, float t)
        {
            float2 c = (NZ(p * 1.1 + float2(-t * 14, t * 19)).xy - .5) * 2 + (NZ(p * 2.7 + float2(t * 25, t * 16)).xy - .5) * .9;
            // away from the dock on every side of it
            float2 off = float2(clamp(p.x / 24, -1, 0) + saturate((p.x - Box.z) / 24), clamp(p.y / 16, -1, 0) + saturate((p.y - Box.w) / 16));
        #if SMOKE_STYLE == 1
            return float2(27, -15) + off * float2(8, 7) + c * 36;
        #elif SMOKE_STYLE == 2
            return float2(1, -24) + off * float2(15, 6) + c * 32;
        #else
            return float2((p.x / Box.z - .5) * 36, -19) + off * float2(12, 8) + c * 36;
        #endif
        }

        // where the line is wearing away at time t: patches that wander along it
        // (three sizes that never line up, or the picture's own 256 would repeat along the dock); the finest splits it into threads
        float Shed(float2 p, float t)
        {
            float wide = NZ(p * .37 + float2(-t * 5, 90)).b * .5 + NZ(p * 1.13 + float2(-t * 11, t * 8)).b * .5;
            float thread = NZ(p * 5.3 + float2(-t * 21, t * 13)).b;
            return smoothstep(.40, .66, wide) * (.12 + .88 * smoothstep(.40, .72, thread));
        }

        float3 Icon(float x)
        {
            float f = saturate(x / Box.z) * 24 - .5;
            int i = clamp((int)floor(f), 0, 23), j = min(i + 1, 23);
            return lerp(Tone[i].rgb, Tone[j].rgb, saturate(f - i));
        }

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float2 p = pos.xy / Dip - Box.xy;
            float d = Outline(p);
            [branch] if (Fade <= 0 || d < -1.5 || d > 78) return 0;

            float h = LIFE / STEPS, age = h * Hash(floor(pos.xy)) * .4;
            float2 x = p - Vel(p, Clock) * age;
            float4 s = 0;
            [loop] for (int i = 0; i < STEPS; i++)
            {
                float o = (Outline(x) + 1.2) / 2.8;
                [branch] if (abs(o) < 2.6)
                {
                    float w = Shed(x, Clock - age) * exp(-o * o) * pow(saturate(1 - age / LIFE), 1.5) * h * 4.6;
                    float3 c = lerp(Icon(x.x), float3(.94, .97, 1), smoothstep(.52, .63, NZ(x * 1.7 + 40).b * .6 + NZ(x * .53 + 130).b * .4));
        #if SMOKE_STYLE == 3
                    c = lerp(Fire(.72), c, smoothstep(.12, .95, age));
        #endif
                    s += float4(c * w, w);
                }
                x -= Vel(x, Clock - age) * h;
                age += h;
            }
            s /= max(1, s.a);

            // the line itself glints where it is letting go
            float g = exp(-(d - .3) * (d - .3) / 1.1) * Shed(p, Clock) * .4 * saturate(1.1 - p.y / Box.w);
        #if SMOKE_STYLE == 3
            s = s * (1 - g) + float4(1, .52, .12, 1) * g * 1.5;
        #else
            s = s * (1 - g) + float4(lerp(Icon(p.x), 1, .5), 1) * g;
        #endif

            // only outside the glass, and thinned out before the layer's own edges (the bottom one is the screen's)
            float2 at = pos.xy / Dip, end = Size / Dip - at;
            s *= saturate(d * Dip + .5) * smoothstep(0, 16, min(min(at.x, end.x), at.y)) * .88;
            return saturate(s) * Fade;
        }
        """;

    private const string Show = """

        float4 main(float4 pos : SV_Position) : SV_Target { return Last.Load(int3(int2(pos.xy), 0)); }
        """;
}
