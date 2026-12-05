using System;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.App.Services;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Color = System.Windows.Media.Color;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Single-piece panoramic Middle-earth landscape GPU visualizer: renders the faction's uninterrupted
/// 30:1 silhouette panorama (no mirroring) and applies the F11 Wraith-World outward-flowing feathery
/// edge wisps along every ridge, tower, and silhouette edge using the SDF baked into the alpha channel.
/// </summary>
public sealed class MiddleEarthLandscapeGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 44;

    private readonly string _resourceName;
    private readonly Color _midColor;
    private readonly Color _edgeColor;

    private ID3D11Texture2D? _landscapeTex;
    private ID3D11ShaderResourceView? _landscapeSrv;
    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    protected override ID3D11ShaderResourceView? Extra => _landscapeSrv;

    private MiddleEarthLandscapeGpuScene(string resourceName, Color midColor, Color edgeColor)
        : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
        _resourceName = resourceName;
        _midColor = midColor;
        _edgeColor = edgeColor;
    }

    public static MiddleEarthLandscapeGpuScene Rohan() => new(
        "Floe.MiddleEarth.rohan-landscape.png",
        Color.FromRgb(0x2E, 0x6B, 0x42),
        Color.FromRgb(0xF4, 0xCA, 0x64));

    public static MiddleEarthLandscapeGpuScene Gondor() => new(
        "Floe.MiddleEarth.gondor-landscape.png",
        Color.FromRgb(0x46, 0x64, 0x8C),
        Color.FromRgb(0xEB, 0xF2, 0xFC));

    public static MiddleEarthLandscapeGpuScene Mordor() => new(
        "Floe.MiddleEarth.mordor-landscape.png",
        Color.FromRgb(0x8C, 0x1A, 0x0E),
        Color.FromRgb(0xFF, 0x78, 0x24));

    public static MiddleEarthLandscapeGpuScene Dwarves() => new(
        "Floe.MiddleEarth.dwarves-landscape.png",
        Color.FromRgb(0x2A, 0x6E, 0x94),
        Color.FromRgb(0x9E, 0xEB, 0xFF));

    public static MiddleEarthLandscapeGpuScene WraithForActiveTheme()
    {
        string res = GlassSettings.Theme switch
        {
            DockTheme.Rohan => "Floe.MiddleEarth.rohan-landscape.png",
            DockTheme.Gondor => "Floe.MiddleEarth.gondor-landscape.png",
            DockTheme.Dwarves => "Floe.MiddleEarth.dwarves-landscape.png",
            _ => "Floe.MiddleEarth.mordor-landscape.png",
        };
        return new(res, Color.FromRgb(0x5B, 0x70, 0x6B), Color.FromRgb(0xDC, 0xE8, 0xDF));
    }

    public override void Initialize(ID3D11Device device)
    {
        base.Initialize(device);
        LoadLandscapeTexture(device);
    }

    public override void ReleaseDevice()
    {
        _landscapeSrv?.Dispose();
        _landscapeSrv = null;
        _landscapeTex?.Dispose();
        _landscapeTex = null;
        base.ReleaseDevice();
    }

    private void LoadLandscapeTexture(ID3D11Device device)
    {
        using var stream = typeof(MiddleEarthLandscapeGpuScene).Assembly.GetManifestResourceStream(_resourceName);
        if (stream is null) return;

        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var converted = frame.Format == PixelFormats.Pbgra32
            ? (BitmapSource)frame
            : new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);

        int w = converted.PixelWidth;
        int h = converted.PixelHeight;
        int stride = w * 4;
        var pixels = new byte[h * stride];
        converted.CopyPixels(pixels, stride, 0);

        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var desc = new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.ShaderResource,
                ResourceUsage.Immutable);
            var init = new SubresourceData(handle.AddrOfPinnedObject(), (uint)stride);
            _landscapeTex = device.CreateTexture2D(desc, new[] { init });
            _landscapeSrv = device.CreateShaderResourceView(_landscapeTex);
        }
        finally
        {
            handle.Free();
        }
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 3.5f));
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _clock;
        d[5] = _surge;
        d[6] = frame.Audio.Level;
        d[7] = frame.Audio.Bass;
        d[8] = _dockLeft;
        d[9] = _dockRight;
        d[10] = frame.Dt;
        d[11] = 0;
        PutBands(12, frame);
        Put(36, _midColor);
        Put(40, _edgeColor);
    }

    private const string Shared = """
        cbuffer MiddleEarthLandscape : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Time;
            float Surge;
            float Level;
            float Bass;
            float DockLeft;
            float DockRight;
            float Dt;
            float Pad;
            float4 Bands[6];
            float4 MidColor;
            float4 EdgeColor;
        };

        """ + ShaderHelpers;

    private const string FeedbackPs = """
        Texture2D Landscape : register(t1);

        float2 ToLandUv(float2 uv)
        {
            float visAspect = Size.x / max(Size.y, 1.0);
            float repX = uv.x * max(1.0, visAspect / 8.0);
            float landU = abs(frac(repX * 0.5) * 2.0 - 1.0);
            float landV = (uv.y - 0.35) / 0.65;
            return float2(landU, landV);
        }

        float LandLum(float2 uv)
        {
            float2 luv = ToLandUv(uv);
            if (luv.y < 0.0 || luv.y > 1.0) return 0.0;
            float3 c = Landscape.Sample(Linear, saturate(luv)).rgb;
            return dot(c, float3(0.299, 0.587, 0.114));
        }

        float FastEdge(float2 uv, float2 tx)
        {
            float gx = LandLum(uv + float2(tx.x, 0)) - LandLum(uv - float2(tx.x, 0));
            float gy = LandLum(uv + float2(0, tx.y)) - LandLum(uv - float2(0, tx.y));
            return saturate(length(float2(gx, gy)) * 3.4);
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float2 tx = float2(1.0 / max(Size.x, 1.0), 1.0 / max(Size.y, 1.0));

            // 3x3 Sobel edge detection on the aspect-preserved panoramic landscape
            float tl = LandLum(uv + float2(-tx.x, -tx.y));
            float tc = LandLum(uv + float2(0,     -tx.y));
            float tr = LandLum(uv + float2( tx.x, -tx.y));
            float ml = LandLum(uv + float2(-tx.x,  0));
            float mc = LandLum(uv);
            float mr = LandLum(uv + float2( tx.x,  0));
            float bl = LandLum(uv + float2(-tx.x,  tx.y));
            float bc = LandLum(uv + float2(0,      tx.y));
            float br = LandLum(uv + float2( tx.x,  tx.y));

            float gx = (tr + 2.0 * mr + br) - (tl + 2.0 * ml + bl);
            float gy = (bl + 2.0 * bc + br) - (tl + 2.0 * tc + tr);
            float edge = saturate(sqrt(gx * gx + gy * gy) * 2.5);
            float2 edgeDir = float2(gx, gy) / max(length(float2(gx, gy)), 1e-4);

            // 10-tap curved feathery strand march radiating upward into the sky headroom
            float wispAccum = 0.0;
            float sway = sin(uv.x * 75.0 - Time * 0.42);
            [unroll]
            for (int i = 1; i <= 10; i++)
            {
                float fi = (float)i;
                float2 tapUv = uv + float2(
                    sin(uv.x * 75.0 + fi * 0.85 - Time * 0.42) * 0.0024 * fi,
                    fi * 0.038);
                float tapEdge = FastEdge(tapUv, tx);

                float curl1 = sin(uv.x * 195.0 + sway * 1.5 + fi * 0.50 - Time * 0.38);
                float curl2 = sin(uv.x * 305.0 - sway * 1.2 - fi * 0.40 + Time * 0.28);
                float ridge = max(
                    smoothstep(0.38, 0.94, abs(curl1)),
                    smoothstep(0.44, 0.94, abs(curl2)) * 0.88);

                float taper = pow(max(0.0, 1.0 - (fi / 11.0)), 0.6);
                wispAccum = max(wispAccum, tapEdge * taper * ridge);
            }

            // Crisp temporal feedback along edge direction + slow upward drift
            float2 advect = float2(-0.00035, 0.00075) - edgeDir * (0.0005 * edge);
            float4 prev = Last.Sample(Linear, saturate(uv + advect * (0.7 + Level * 0.7)));
            float decay = pow(0.42, max(Dt, 0.001));
            float prevWisp = prev.b * decay;

            float b = Band(uv.x);
            float pulse = 0.55 + 0.95 * b + 0.45 * Surge;
            float edgeCorona = smoothstep(0.07, 0.48, edge) * pulse;
            float newWisp = saturate(wispAccum * (0.95 + 0.95 * b + 0.50 * Surge));
            float advectedWisp = max(prevWisp, newWisp);

            return float4(mc, edgeCorona, advectedWisp, b);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float4 field = Last.Sample(Linear, saturate(uv));

            float land = field.r;
            float edge = field.g;
            float wisp = field.b;
            float b = field.a;

            // Recognizable panoramic landmark silhouette + bold feathery edge tendrils in sky headroom
            float3 col = MidColor.rgb * (land * (0.36 + 0.30 * b));
            col += lerp(MidColor.rgb, EdgeColor.rgb, 0.72) * (wisp * 1.65);
            col += EdgeColor.rgb * (edge * (1.20 + 0.40 * Surge));

            // Reinhard tonemap so silhouettes and feathery strands stay crisp
            col = col / (1.0 + col * 0.72);

            float topFade = smoothstep(0.0, 0.14, uv.y);
            float edgeFade = smoothstep(0.0, 0.025, uv.x) * smoothstep(1.0, 0.975, uv.x);
            float3 rgb = col * topFade * edgeFade * Fade;

            if (DockRight > DockLeft)
            {
                float clearance = max(DockLeft - uv.x, uv.x - DockRight) * Size.x;
                float dockFade = clearance < 0 ? 0.18 : 1.0 - (0.82 * exp(-clearance / max(1.0, 26.0 * Dip)));
                rgb *= dockFade;
            }

            float alpha = saturate(max(rgb.r, max(rgb.g, rgb.b)) * 1.35);
            return float4(rgb, alpha);
        }
        """;
}
