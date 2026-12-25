using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// One ribbon of light across the glass dock, over a black, wet floor. Its edges and its glass were lit once by a path
/// tracer (LightRibbon.png); the light inside is carried by a real flow, a small incompressible one that rolls up by
/// itself and that the music leans on, and the ribbon as a whole moves like a scarf in a steady wind.
/// </summary>
public sealed class DockRibbonScene : FeedbackGpuScene, IDockLight
{
    // the flow lives in the ribbon's own measure: 66 of its heights long, one high
    private const int Nx = 1056, Ny = 40, PsiX = 264, PsiY = 20, Reach = 10, ConstantFloats = 48;
    private const float Length = 66;

    private readonly float[] _bands = new float[24];
    private readonly ID3D11ShaderResourceView[] _views = new ID3D11ShaderResourceView[2], _none = new ID3D11ShaderResourceView[2];
    private readonly ID3D11SamplerState[] _samplers = new ID3D11SamplerState[2];
    private readonly ID3D11Buffer[] _buffers = new ID3D11Buffer[1];
    private readonly Viewport[] _viewport = new Viewport[1];
    private readonly Field?[] _state = new Field?[2];
    private Field? _psi, _kernel, _traced, _threads;
    private ID3D11DeviceContext? _context;
    private ID3D11VertexShader? _vs;
    private ID3D11PixelShader? _psiPs, _flowPs;
    private ID3D11Buffer? _constants;
    private ID3D11SamplerState? _around, _wrapped;
    private int _now;
    private bool _fresh = true;
    private float _level, _bass, _kick, _calm = 1, _time, _wind, _run;

    public DockRibbonScene() : base(ConstantFloats, Header + LightMain, Header + ShowMain)
    {
    }

    /// <summary>The dock's corner radius in DIPs.</summary>
    public float CornerRadius { get; set; } = 22;

    private volatile DockOutline? _dock;

    public DockOutline? Dock { get => _dock; set => _dock = value; }

    private volatile bool _quiet;

    public bool Quiet => _quiet;

    public override void Initialize(ID3D11Device device)
    {
        base.Initialize(device);
        _context = device.ImmediateContext;
        _vs = device.CreateVertexShader(Compile("vs_5_0", FullscreenVs).Span, null);
        _psiPs = device.CreatePixelShader(Compile("ps_5_0", Header + PsiMain).Span, null);
        _flowPs = device.CreatePixelShader(Compile("ps_5_0", Header + FlowMain).Span, null);
        _constants = device.CreateBuffer(new BufferDescription(ConstantFloats * 4, BindFlags.ConstantBuffer, ResourceUsage.Default));
        _around = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Clamp, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
        _wrapped = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
        _samplers[0] = _around;
        _samplers[1] = _wrapped;
        for (int i = 0; i < 2; i++) _state[i] = Field.Target(device, Nx, Ny, Format.R32G32B32A32_Float);
        _psi = Field.Target(device, PsiX, PsiY + 2, Format.R32_Float);
        _kernel = Field.Of(device, Format.R32_Float, (2 * Reach) + 1, (PsiY + 2) * PsiY, 4, Kernel());
        _traced = Picture(device, "Floe.LightRibbon.png");
        _threads = Picture(device, "Floe.RibbonThreads.png");
        _fresh = true;
    }

    private static Field Picture(ID3D11Device device, string name)
    {
        using var stream = typeof(DockRibbonScene).Assembly.GetManifestResourceStream(name)!;
        var picture = new FormatConvertedBitmap(BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return Field.Of(device, Format.B8G8R8A8_UNorm, picture.PixelWidth, picture.PixelHeight, 4, pixels);
    }

    /// <summary>
    /// What one cell of vorticity adds to the stream function of the cells round it, between the ribbon's two edges. It dies
    /// away within two heights, so the flow is solved exactly in one pass instead of in dozens of small corrections. The
    /// first and last row lie just outside the edges, for the interpolation there.
    /// </summary>
    private static float[] Kernel()
    {
        const double dx = (double)Length / PsiX, dy = 1.0 / PsiY;
        var table = new float[((2 * Reach) + 1) * (PsiY + 2) * PsiY];
        for (int j = 0; j < PsiY + 2; j++)
        for (int k = 0; k < PsiY; k++)
        for (int i = -Reach; i <= Reach; i++)
        {
            double sum = 0;
            for (int m = 1; m < PsiY; m++)
            {
                double a = m * Math.PI, h = a * dx / 2;
                double along = i == 0 ? (1 - Math.Exp(-h)) / h : Math.Exp(-a * Math.Abs(i) * dx) * Math.Sinh(h) / h;
                sum += Math.Sin(a * (j - .5) * dy) * Math.Sin(a * (k + .5) * dy) * along / a;
            }

            table[((((j * PsiY) + k) * ((2 * Reach) + 1)) + i + Reach)] = (float)(sum * dx * dy);
        }

        return table;
    }

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var a = frame.Audio;
        float Ease(float from, float to, float up, float down) => from + ((to - from) * (1 - MathF.Exp(-dt * (to > from ? up : down))));
        _level = Ease(_level, a.Level, 10, 2.5f);
        _bass = Ease(_bass, a.Bass, 18, 3.5f);
        _quiet = _level < .015f && a.Level < .01f;
        _calm = Ease(_calm, _quiet ? 1 : 0, .8f, 3);
        _kick *= MathF.Exp(-dt * 7);
        if (Beat.Hit && !_quiet) _kick = Math.Max(_kick, Beat.Pulse);
        _time = (_time + dt) % 4096;
        // the wind outside is steady: it knows nothing of the music
        _wind = (_wind + dt) % 4096;
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        var dock = _dock ?? DockOutline.Whole(frame, CornerRadius);
        dock.Put(d, 4, 8);
        d[12] = dock.Radius;
        d[13] = _level;
        d[14] = _bass;
        d[15] = _kick;
        d[18] = _calm;
        d[19] = _wind;
        Array.Copy(_bands, 0, d, 24, 24);

        if (_fresh)
        {
            // the ribbon is never seen at rest: a few seconds of its flow are run before the first picture
            _fresh = false;
            _context!.ClearRenderTargetView(_state[0]!.Rtv!, new Color4(0, 0, 0, 0));
            _context.ClearRenderTargetView(_state[1]!.Rtv!, new Color4(0, 0, 0, 0));
            for (int i = 0; i < 180; i++) Flow(1 / 30f);
        }

        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        int steps = Math.Max(1, (int)MathF.Ceiling(dt * 40));
        for (int i = 0; i < steps; i++) Flow(dt / steps);
        d[16] = dt;
        d[17] = _time;
        d[20] = _run;
        _views[0] = _state[_now]!.Srv;
        _views[1] = _threads!.Srv;
        _context!.PSSetShaderResources(2, _views);
        _context.PSSetSamplers(1, _samplers);
    }

    /// <summary>One step of the flow: the stream function from the vorticity, then everything carried along by it.</summary>
    private void Flow(float dt)
    {
        var d = Data;
        var c = _context!;
        d[16] = dt;
        d[17] = _time;
        float mean = ((.9f + (.6f * _level) + (.35f * _bass)) * (1 - _calm)) + (.45f * _calm);
        d[21] = mean;
        _run = (_run + (mean * dt)) % Length;
        d[20] = _run;
        c.UpdateSubresource(d, _constants!);
        c.OMSetBlendState(null);
        c.OMSetDepthStencilState(null, 0);
        c.RSSetState(null);
        c.IASetInputLayout(null);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetShader(_vs);
        _buffers[0] = _constants!;
        c.PSSetConstantBuffers(0, _buffers);
        c.PSSetSamplers(1, _samplers);
        Pass(_psiPs!, _psi!, _state[_now]!, _kernel!);
        Pass(_flowPs!, _state[1 - _now]!, _state[_now]!, _psi!);
        _now = 1 - _now;
    }

    private void Pass(ID3D11PixelShader shader, Field into, Field first, Field second)
    {
        var c = _context!;
        c.PSSetShaderResources(2, _none);
        c.OMSetRenderTargets(into.Rtv!, null);
        _viewport[0] = new Viewport { Width = into.Width, Height = into.Height, MinDepth = 0, MaxDepth = 1 };
        c.RSSetViewports(_viewport);
        _views[0] = first.Srv;
        _views[1] = second.Srv;
        c.PSSetShaderResources(2, _views);
        c.PSSetShader(shader);
        c.Draw(3, 0);
        c.PSSetShaderResources(2, _none);
        // still bound for writing, the result could not be read: the runtime would hand out an empty picture
        c.OMSetRenderTargets((ID3D11RenderTargetView)null!, null);
    }

    protected override ID3D11ShaderResourceView? Extra => _traced?.Srv;

    public override void ReleaseDevice()
    {
        base.ReleaseDevice();
        for (int i = 0; i < 2; i++) { _state[i]?.Dispose(); _state[i] = null; }
        _psi?.Dispose(); _psi = null;
        _kernel?.Dispose(); _kernel = null;
        _traced?.Dispose(); _traced = null;
        _threads?.Dispose(); _threads = null;
        _vs?.Dispose(); _vs = null;
        _psiPs?.Dispose(); _psiPs = null;
        _flowPs?.Dispose(); _flowPs = null;
        _constants?.Dispose(); _constants = null;
        _around?.Dispose(); _around = null;
        _wrapped?.Dispose(); _wrapped = null;
        // the context belongs to whoever made the device
        _context = null;
    }

    private static ReadOnlyMemory<byte> Compile(string profile, string source) =>
        GpuShaderCache.Compile(source, "main", "Ribbon", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);

    private sealed record Field(ID3D11Texture2D Texture, ID3D11ShaderResourceView Srv, ID3D11RenderTargetView? Rtv, int Width, int Height) : IDisposable
    {
        public static Field Target(ID3D11Device device, int width, int height, Format format)
        {
            var texture = device.CreateTexture2D(new Texture2DDescription(format, (uint)width, (uint)height, 1, 1,
                BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
            return new(texture, device.CreateShaderResourceView(texture, null), device.CreateRenderTargetView(texture, null), width, height);
        }

        public static Field Of(ID3D11Device device, Format format, int width, int height, int bytes, Array data)
        {
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var desc = new Texture2DDescription(format, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable);
                var texture = device.CreateTexture2D(desc, new[] { new SubresourceData(handle.AddrOfPinnedObject(), (uint)(width * bytes)) });
                return new(texture, device.CreateShaderResourceView(texture, null), null, width, height);
            }
            finally
            {
                handle.Free();
            }
        }

        public void Dispose()
        {
            Rtv?.Dispose();
            Srv.Dispose();
            Texture.Dispose();
        }
    }

    private const string FullscreenVs = """
        float4 main(uint id : SV_VertexID) : SV_Position
        {
            float2 uv = float2((id << 1) & 2, id & 2);
            return float4((uv.x * 2) - 1, 1 - (uv.y * 2), 0, 1);
        }
        """;

    private const string Header = """
        cbuffer DockRibbon : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float4 Box;      // the capsule: left, top, width, height, in DIPs
            float4 Swell;    // the bulge of its top: height, middle, spread, flat top
            float Radius;
            float Level;
            float Bass;
            float Kick;
            float Dt;
            float Time;
            float Calm;      // 1 with no music
            float Wind;
            float Run;       // how far the light has been carried, in ribbon heights
            float Mean;      // how fast, per second
            float2 Unused;
            float4 Bands[6];
        };

        """ + ShaderHelpers + DockOutline.Hlsl + """

        SamplerState Around : register(s1);   // round and round along the ribbon, held at its edges
        static const float2 Cells = float2(1056, 40);
        static const float Long = 66;

        // Catmull-Rom from five taps: keeps the fine folds that plain blending would wash out within a second
        float4 Cubic(Texture2D t, float2 uv, float2 size)
        {
            float2 p = uv * size, c = floor(p - .5) + .5, f = p - c;
            float2 w0 = f * (-.5 + f * (1 - .5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (.5 + f * (2 - 1.5 * f)), w3 = f * f * (-.5 + .5 * f);
            float2 w = w1 + w2, a = (c - 1) / size, b = (c + w2 / w) / size, d = (c + 2) / size;
            float4 o = t.SampleLevel(Around, float2(b.x, a.y), 0) * w.x * w0.y + t.SampleLevel(Around, float2(a.x, b.y), 0) * w0.x * w.y
                + t.SampleLevel(Around, b, 0) * w.x * w.y + t.SampleLevel(Around, float2(d.x, b.y), 0) * w3.x * w.y + t.SampleLevel(Around, float2(b.x, d.y), 0) * w.x * w3.y;
            return o / (w.x * w0.y + w0.x * w.y + w.x * w.y + w3.x * w.y + w.x * w3.y);
        }

        """;

    private const string PsiMain = """
        Texture2D State : register(t2);
        Texture2D<float> Weight : register(t3);

        float main(float4 pos : SV_Position) : SV_Target
        {
            int2 at = int2(pos.xy);
            float sum = 0;
            [loop] for (int k = 0; k < 20; k++)
            {
                float v = (k + .5) / 20;
                [loop] for (int i = -10; i <= 10; i++)
                {
                    float x = (at.x + i + .5) / 264;
                    float w = .5 * (State.SampleLevel(Around, float2(x - 1 / 1056.0, v), 0).r + State.SampleLevel(Around, float2(x + 1 / 1056.0, v), 0).r);
                    sum += w * Weight.Load(int3(10 - i, at.y * 20 + k, 0));
                }
            }
            return sum;
        }
        """;

    private const string FlowMain = """
        Texture2D State : register(t2);       // vorticity; how far the light here has come along the ribbon, and across it
        Texture2D<float> Psi : register(t3);  // the stream function, with a row beyond each edge

        // a smooth cubic spline, so the speed has no corners at the coarse cells
        float Stream(float2 uv)
        {
            float2 size = float2(264, 22), p = float2(uv.x * 264, uv.y * 20 + 1), c = floor(p - .5) + .5, f = p - c, g = 1 - f;
            float2 w0 = g * g * g / 6, w1 = (4 + f * f * (3 * f - 6)) / 6, w3 = f * f * f / 6, w2 = 1 - w0 - w1 - w3;
            float2 s = w0 + w1, t = w2 + w3, a = (c - 1 + w1 / s) / size, b = (c + 1 + w3 / t) / size;
            return (Psi.SampleLevel(Around, a, 0) * s.x + Psi.SampleLevel(Around, float2(b.x, a.y), 0) * t.x) * s.y
                + (Psi.SampleLevel(Around, float2(a.x, b.y), 0) * s.x + Psi.SampleLevel(Around, b, 0) * t.x) * t.y;
        }

        float Hash3(float3 p)
        {
            p = frac(p * float3(.1031, .1030, .0973));
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        // an unrest of its own, turns times round the ribbon
        float Gust(float x, float y, float t, float turns)
        {
            float3 p = float3(x * turns, y, t), i = floor(p), f = p - i;
            f = f * f * (3 - 2 * f);
            float2 xs = float2(i.x, fmod(i.x + 1, turns));
            float4 a = float4(Hash3(float3(xs.x, i.y, i.z)), Hash3(float3(xs.y, i.y, i.z)), Hash3(float3(xs.x, i.y + 1, i.z)), Hash3(float3(xs.y, i.y + 1, i.z)));
            float4 b = float4(Hash3(float3(xs.x, i.y, i.z + 1)), Hash3(float3(xs.y, i.y, i.z + 1)), Hash3(float3(xs.x, i.y + 1, i.z + 1)), Hash3(float3(xs.y, i.y + 1, i.z + 1)));
            a = lerp(a, b, f.z);
            return lerp(lerp(a.x, a.y, f.x), lerp(a.z, a.w, f.x), f.y) - .5;
        }

        // three streams side by side, each drifting in strength and place; the shear between them is what rolls up
        float Streams(float y)
        {
            float t = Time;
            float3 at = float3(.26 + .07 * sin(t * .31), .55 + .08 * sin(t * .23 + 2), .80 + .05 * sin(t * .37 + 4));
            float3 much = float3(.80 + .35 * sin(t * .40), .55 + .45 * sin(t * .29 + 1), .75 + .35 * sin(t * .35 + 3));
            float3 d = (y - at) / .13;
            return dot(much, exp(-d * d));
        }

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float2 uv = pos.xy / Cells, one = 1 / Cells;
            const float hx = .25 / 66.0, hy = .025;
            float u = (Stream(uv + float2(0, hy)) - Stream(uv - float2(0, hy))) / (2 * hy);
            float v = -(Stream(uv + float2(hx, 0)) - Stream(uv - float2(hx, 0))) / .5;
            float2 from = uv - float2((u + Mean) / Long, v) * Dt;

            float4 s = Cubic(State, from, Cells);
            float4 c = State.SampleLevel(Around, from, 0);
            float4 across = State.SampleLevel(Around, from + float2(0, one.y), 0) + State.SampleLevel(Around, from - float2(0, one.y), 0) - 2 * c;
            float4 along = State.SampleLevel(Around, from + float2(one.x, 0), 0) + State.SampleLevel(Around, from - float2(one.x, 0), 0) - 2 * c;
            s += min(Dt * 1.8, .2) * across + min(Dt * 6.0, .2) * along;

            // the streams keep driving; everything else the flow does by itself, the music only leans on it
            float mean = 0;
            [unroll] for (int i = 0; i < 24; i++) mean += State.SampleLevel(Around, float2((i + .5) / 24, uv.y), 0).r / 24;
            float drive = -(Streams(uv.y + .0125) - Streams(uv.y - .0125)) / .025;
            float gust = (.8 * Gust(uv.x, uv.y * 2.3, Time / .75, 14) + .6 * Gust(uv.x, uv.y * 2.3 + 40, Time / .9, 8)) * 5.5;
            float push = lerp(3.3 + 2.8 * Bass + 1.2 * Level + 4.5 * Kick, 1.8, Calm);
            s.r = (s.r + Dt * (drive * lerp(1, .6, Calm) - mean + gust * push)) * (1 - Dt * .45);
            // where each bit of light came from, slowly finding its way home
            s.gb = (s.gb - float2(u, v) * Dt) * (1 - Dt * .30);
            return s;
        }
        """;

    private const string LightMain = """
        // the path tracer's light, square roots of it: red what the ribbon's edges give, green what its glass gives when
        // all of it burns, blue the glare round the edges
        Texture2D Traced : register(t1);
        Texture2D State : register(t2);
        SamplerState Wrapped : register(s2);
        Texture2D Threads : register(t3);     // the folds of light in the ribbon, along and across

        // every 50 DIPs from 50 left of the picture: how far along the ribbon that is, its foot and its top there
        static const float3 Way[31] = { float3(80.48, 77.07, 51.51), float3(77.37, 83.68, 56.77), float3(75.13, 87.49, 59.81), float3(73.40, 88.98, 60.99), float3(71.82, 89.68, 61.55), float3(70.34, 89.66, 61.53), float3(68.92, 88.87, 60.91), float3(67.54, 87.27, 59.63), float3(66.15, 84.77, 57.64), float3(64.69, 81.16, 54.76), float3(63.01, 75.68, 50.41), float3(60.97, 68.76, 44.90), float3(58.57, 61.28, 38.95), float3(56.01, 54.73, 33.75), float3(53.67, 50.74, 30.58), float3(51.39, 48.13, 28.51), float3(49.15, 46.64, 27.32), float3(46.96, 46.53, 27.24), float3(44.79, 48.35, 28.68), float3(42.48, 52.57, 32.03), float3(40.21, 57.91, 36.28), float3(38.14, 63.40, 40.64), float3(36.33, 68.40, 44.62), float3(34.72, 72.56, 47.92), float3(33.22, 76.57, 51.11), float3(31.82, 80.46, 54.21), float3(30.51, 84.09, 57.10), float3(29.26, 87.33, 59.68), float3(28.04, 90.04, 61.84), float3(26.81, 92.07, 63.45), float3(25.52, 93.20, 64.35) };

        float3 Along(float x)
        {
            float f = clamp(x / 50.0 + 1, 1, 28.99);
            int i = (int)f;
            float t = f - i;
            float3 a = Way[i - 1], b = Way[i], c = Way[i + 1], d = Way[min(i + 2, 30)];
            return .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
        }

        float Soft(float2 p)
        {
            float2 i = floor(p), f = p - i;
            f = f * f * f * (f * (f * 6 - 15) + 10);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y) * 2 - 1;
        }

        // A scarf in a steady wind: long waves run down it, never two alike, growing towards its loose end on the left.
        float Scarf(float x)
        {
            float loose = lerp(1.15, .70, saturate(x / 1400.0));
            return loose * (7.0 * Soft(float2((x + Wind * 34.0) / 175.0, Wind * .10)) + 2.4 * Soft(float2((x + Wind * 46.0) / 88.0, Wind * .16 + 50.0)));
        }

        float3 Glow(float2 p, float2 S)
        {
            // the picture fills the height; a dock longer than it draws it out, a shorter one shows its middle
            float2 at = float2((p.x - .5 * S.x) / max(S.y / 68.0, S.x / 1400.0) + 700.0, p.y / S.y * 68.0);
            float3 way = Along(at.x);
            float hang = Scarf(at.x), lead = Scarf(at.x + 16.0);
            float slope = (Scarf(at.x + 4.0) - Scarf(at.x - 4.0)) / 8.0;
            // where the wind has it now: the upper edge goes first and the lower one follows, as cloth does
            float foot = 41.5 + (way.y - 69.5) * .72 + hang;
            float top = foot - (way.y - way.z) * .95 + (lead - hang) * .8;
            float tall = foot - top, z = (foot - at.y) / tall;
            float rows = way.y - z * (way.y - way.z);
            float2 uv = float2(at.x / 1400.0, rows / 120.0), half_ = float2(0, .22 / Dip / S.y * 68.0 / 120.0);
            float3 lit = .5 * (Traced.SampleLevel(Linear, uv - half_, 0).rgb + Traced.SampleLevel(Linear, uv + half_, 0).rgb);
            lit *= lit;

            float wet = saturate((.02 - z) / .25), up = saturate(abs(z));      // below its foot stands the reflection
            float along = (way.x - 26.0) / .84 + 1.5;
            float2 cell = float2(along / Long, up);
            float2 come = Cubic(State, cell, Cells).gb;
            float press = 1 + (State.SampleLevel(Around, cell + float2(0, .025), 0).b - State.SampleLevel(Around, cell - float2(0, .025), 0).b) / .05;
            float2 thread = float2((along - Run + come.x) / Long, (up + come.y) * .70);
            float fine = .25 / (tall * Dip) * abs(press) * .70;
            float blur = lerp(0, .004, wet), li = 0;
            [unroll] for (int i = -1; i <= 1; i++)
            {
                float q = Threads.SampleLevel(Wrapped, thread + float2(i * blur, i * max(fine, wet * .012)), 0).r;
                li += q * q;
            }
            // folded light lies closer together and shines more, drawn-out light less
            li *= pow(clamp(abs(press), .4, 1.9), .8) * lerp(1, .8, wet);

            float bass = Bass * (1 - Calm), level = Level * (1 - Calm);
            float glass = lit.g * (.035 + li * 1.9) * (1 - .60 * exp(-up / .10) - .35 * exp(-(1 - up) / .10)) * (.42 + .80 * bass + .38 * level + .25 * Kick);
            // cloth turned to the light is brighter than cloth turned away
            glass *= 1 + clamp(slope * 2.6, -.32, .45);
            float edge = (.75 + .5 * bass + .2 * level) * lerp(1, .62, Calm) * (1 + clamp(slope * 1.2, -.18, .22));

            const float3 ice = float3(.30, .78, 1.0);
            float3 o = ice * glass * 1.15 + float3(.85, .97, 1.0) * pow(max(glass - .42, 0), 1.5) * 1.3;
            o += lerp(ice, float3(.90, .98, 1.0), saturate((lit.r - .02) / .28)) * max(lit.r - .004, 0) * edge * 2.2;
            o += ice * lit.b * edge * .30;
            o = max(o - .010, 0);
            return pow(1 - exp(-o * 1.5), 1 / 1.6);
        }

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float2 p = pos.xy / Dip - Box.xy;
            [branch] if (Outline(p) > .5) return 0;
            return float4(Glow(p, Box.zw), 1);
        }
        """;

    private const string ShowMain = """
        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float3 c = Last.Load(int3(int2(pos.xy), 0)).rgb;
            c = saturate(lerp(dot(c, float3(.2126, .7152, .0722)), c, .86));    // the dock's glass adds colour of its own
            c = saturate(c + (Hash(pos.xy + frac(Time * 7.1) * 311.0) - .5) * .016 * saturate(max(c.g, c.b) * 6)) * Fade;
            // the dock's outline comes last, half a pixel in: whatever the light does, it ends where the glass ends
            float inside = saturate(-Outline(pos.xy / Dip - Box.xy) * Dip);
            c *= inside;
            return float4(c, max(saturate(max(c.r, max(c.g, c.b))), .94 * inside * Fade));
        }
        """;
}
