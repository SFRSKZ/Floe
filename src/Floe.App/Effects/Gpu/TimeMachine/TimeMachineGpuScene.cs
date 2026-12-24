using System.Numerics;
using System.Runtime.InteropServices;
using Floe.App.Services;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Floe.App.Effects.Gpu.TimeMachine;

/// <summary>
/// The time machine of the 2002 film, laid along the strip: the dock is the traveller's seat, a great wheel of ribbed
/// glass stands on either side of it, and the frame runs out to both ends with a column of glass for every band.
/// <list type="bullet">
/// <item>the columns rise out of their sockets with their band, a wire glowing inside; the drum under each one turns with it;</item>
/// <item>the gears behind them are one meshed train, driven by the loudness;</item>
/// <item>the counters start at today: the left one runs back into the past, the right one into the future, the louder the faster;</item>
/// <item>as the song builds the machine charges: the lamplight turns from warm to cold, the lenses throw a beam and the
/// bubble closes round the dock; a quiet passage lets it cool down.</item>
/// </list>
/// Real meshes under a lamp with a shadow map, a prefiltered room, ambient occlusion and bloom, drawn at twice the size.
/// </summary>
public sealed class TimeMachineGpuScene : IGpuScene
{
    private const int InstanceFloats = 20, MaxInstances = 1024, MaxColumns = 48, ConstantFloats = 36 + 96;
    private const int ShadowWidth = 4096, ShadowHeight = 1024, BloomLevels = 5;
    private const float Bay = 22, LensRadius = 63.5f * WheelScale, WheelScale = .72f, WheelRoom = 80, GearScale = .56f;
    private const float SinPitch = .20f, CosPitch = .98f, Shear = .20f, Base = 2.5f, HubY = 37;

    // back to front inside each pass does not matter: the depth buffer sorts the metal, the glass only adds to it
    private static readonly string[] Metal = ["bay", "bracket", "barrel", "digit", "socket", "filament", "crown", "post", "gear12", "gear16", "gear22", "gear30", "gear38", "ring", "spider", "strut"];
    private static readonly string[] Glass = ["lens", "blade", "glass"];

    private readonly float[] _constants = new float[ConstantFloats];
    private readonly float[] _instances = new float[MaxInstances * InstanceFloats];
    private readonly Dictionary<string, List<float>> _lists = Metal.Concat(Glass).ToDictionary(n => n, _ => new List<float>());

    private readonly float[] _lift = new float[MaxColumns], _speed = new float[MaxColumns], _heat = new float[MaxColumns], _roll = new float[MaxColumns];
    private readonly float[] _bands = new float[24];
    private float _time, _level, _charge, _kick, _wheel, _wheelSpeed, _train, _sway, _dockLeft = -1, _dockRight;
    private double _travelled;
    private float _travelSpeed;
    private float _unit = 1;
    private int _song = -1;

    private ID3D11Device? _device;
    private TimeMachineMeshes? _meshes;
    private readonly List<IDisposable> _fixed = new(), _sized = new();
    private ID3D11VertexShader? _mainVs, _shadowVs, _fullVs;
    private ID3D11PixelShader? _mainPs, _glassPs, _aoPs, _brightPs, _downPs, _upPs, _showPs;
    private ID3D11InputLayout? _layout;
    private ID3D11Buffer? _constantBuffer, _instanceBuffer;
    private ID3D11BlendState? _opaque, _over, _multiply, _add;
    private ID3D11DepthStencilState? _depthWrite, _depthRead, _depthOff;
    private ID3D11RasterizerState? _raster, _shadowRaster;
    private ID3D11SamplerState[] _samplers = [];
    private ID3D11DepthStencilView? _shadowDsv, _depthDsv;
    private ID3D11ShaderResourceView? _shadowSrv, _depthSrv, _colourSrv;
    private ID3D11RenderTargetView? _colourRtv;
    private readonly ID3D11RenderTargetView[] _bloomRtv = new ID3D11RenderTargetView[BloomLevels];
    private readonly ID3D11ShaderResourceView[] _bloomSrv = new ID3D11ShaderResourceView[BloomLevels];
    private readonly (int W, int H)[] _bloomSize = new (int, int)[BloomLevels];
    private readonly ID3D11ShaderResourceView[] _none = new ID3D11ShaderResourceView[8];
    private int _width, _height, _samples;

    // ---- device ----

    public void Initialize(ID3D11Device device)
    {
        _device = device;
        _meshes = new TimeMachineMeshes(device);
        string source = TimeMachineMeshes.Text("TimeMachine.hlsl");
        ReadOnlyMemory<byte> Code(string entry, string profile) =>
            GpuShaderCache.Compile(source, entry, "TimeMachine", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);
        ID3D11PixelShader Pixel(string entry) => Own(device.CreatePixelShader(Code(entry, "ps_4_0").Span, null));

        var vertexCode = Code("MainVs", "vs_4_0");
        _mainVs = Own(device.CreateVertexShader(vertexCode.Span, null));
        _shadowVs = Own(device.CreateVertexShader(Code("ShadowVs", "vs_4_0").Span, null));
        _fullVs = Own(device.CreateVertexShader(Code("FullVs", "vs_4_0").Span, null));
        _mainPs = Pixel("MainPs");
        _glassPs = Pixel("GlassPs");
        _aoPs = Pixel("AoPs");
        _brightPs = Pixel("BrightPs");
        _downPs = Pixel("DownPs");
        _upPs = Pixel("UpPs");
        _showPs = Pixel("ShowPs");

        var elements = new List<InputElementDescription>
        {
            new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
            new("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
        };
        for (uint i = 0; i < 5; i++) elements.Add(new("INSTANCE", i, Format.R32G32B32A32_Float, i * 16, 1, InputClassification.PerInstanceData, 1));
        _layout = Own(device.CreateInputLayout(elements.ToArray(), vertexCode.Span));

        _constantBuffer = Own(device.CreateBuffer(new BufferDescription(ConstantFloats * 4, BindFlags.ConstantBuffer, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0)));
        _instanceBuffer = Own(device.CreateBuffer(new BufferDescription(MaxInstances * InstanceFloats * 4, BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.None, 0)));

        _opaque = Own(device.CreateBlendState(BlendDescription.Opaque));
        _over = Own(device.CreateBlendState(Mix(Blend.One, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha)));
        _multiply = Own(device.CreateBlendState(Mix(Blend.Zero, Blend.SourceColor, Blend.Zero, Blend.One)));
        _add = Own(device.CreateBlendState(Mix(Blend.One, Blend.One, Blend.Zero, Blend.One)));
        _depthWrite = Own(device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual)));
        _depthRead = Own(device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual)));
        _depthOff = Own(device.CreateDepthStencilState(DepthStencilDescription.None));
        _raster = Own(device.CreateRasterizerState(RasterizerDescription.CullNone));
        _shadowRaster = Own(device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { DepthBias = 40, SlopeScaledDepthBias = 1.5f, DepthClipEnable = false }));
        _samplers =
        [
            Own(device.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Wrap, 0, 8, ComparisonFunction.Never, 0, float.MaxValue))),
            Own(device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue))),
            Own(device.CreateSamplerState(new SamplerDescription(Filter.ComparisonMinMagLinearMipPoint, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.LessEqual, 0, float.MaxValue))),
        ];
        (_shadowDsv, _shadowSrv) = Depth(ShadowWidth, ShadowHeight, _fixed);
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        if (_device is null || width < 2 || height < 2) return;
        FreeSized();
        _samples = Performance.Level == PerformanceLevel.Lite ? 1 : 2;
        // a very wide screen would pass the largest texture there is
        if (width * _samples > 16384) _samples = 1;
        (_colourRtv, _colourSrv) = Colour(width * _samples, height * _samples);
        (_depthDsv, _depthSrv) = Depth(width * _samples, height * _samples, _sized);
        for (int i = 0; i < BloomLevels; i++)
        {
            _bloomSize[i] = (Math.Max(2, width >> (i + 1)), Math.Max(2, height >> (i + 1)));
            (_bloomRtv[i], _bloomSrv[i]) = Colour(_bloomSize[i].W, _bloomSize[i].H);
        }
    }

    public void ReleaseDevice()
    {
        FreeSized();
        for (int i = _fixed.Count - 1; i >= 0; i--) _fixed[i].Dispose();
        _fixed.Clear();
        _meshes?.Dispose();
        _meshes = null;
        _device = null;
    }

    public void Dispose() => ReleaseDevice();

    private void FreeSized()
    {
        for (int i = _sized.Count - 1; i >= 0; i--) _sized[i].Dispose();
        _sized.Clear();
        _colourRtv = null;
    }

    private T Own<T>(T item) where T : IDisposable
    {
        _fixed.Add(item);
        return item;
    }

    private static BlendDescription Mix(Blend source, Blend target, Blend sourceAlpha, Blend targetAlpha)
    {
        var blend = new BlendDescription { AlphaToCoverageEnable = false, IndependentBlendEnable = false };
        blend.RenderTarget[0] = new RenderTargetBlendDescription
        {
            BlendEnable = true,
            SourceBlend = source,
            DestinationBlend = target,
            BlendOperation = BlendOperation.Add,
            SourceBlendAlpha = sourceAlpha,
            DestinationBlendAlpha = targetAlpha,
            BlendOperationAlpha = BlendOperation.Add,
            RenderTargetWriteMask = ColorWriteEnable.All,
        };
        return blend;
    }

    private (ID3D11RenderTargetView, ID3D11ShaderResourceView) Colour(int width, int height)
    {
        var texture = _device!.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
        var target = _device.CreateRenderTargetView(texture, null);
        var view = _device.CreateShaderResourceView(texture);
        _sized.AddRange([texture, target, view]);
        return (target, view);
    }

    private (ID3D11DepthStencilView, ID3D11ShaderResourceView) Depth(int width, int height, List<IDisposable> owner)
    {
        var texture = _device!.CreateTexture2D(new Texture2DDescription(Format.R32_Typeless, (uint)width, (uint)height, 1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
        var depth = _device.CreateDepthStencilView(texture, new DepthStencilViewDescription(DepthStencilViewDimension.Texture2D, Format.D32_Float));
        var view = _device.CreateShaderResourceView(texture, new ShaderResourceViewDescription(ShaderResourceViewDimension.Texture2D, Format.R32_Float, 0, 1));
        owner.AddRange([texture, depth, view]);
        return (depth, view);
    }

    // ---- one frame ----

    public void Render(ID3D11DeviceContext context, ID3D11RenderTargetView target, GpuFrame frame)
    {
        if (_device is null || _meshes is null || frame.Width < 2 || frame.Height < 2) return;
        int samples = frame.Performance == PerformanceLevel.Lite || frame.Width > 8192 ? 1 : 2;
        if (frame.Width != _width || frame.Height != _height || samples != _samples || _colourRtv is null) Resize(frame.Width, frame.Height);
        if (_colourRtv is null) return;

        // the machine is 84 units tall whatever the strip's height, so nothing is cut off a lower dock
        _unit = frame.Height / 84f;
        float width = frame.Width / _unit;
        Advance(frame);
        Build(frame, width);
        Upload(context);

        context.VSSetConstantBuffers(0, [_constantBuffer!]);
        context.PSSetConstantBuffers(0, [_constantBuffer!]);
        context.PSSetSamplers(0, _samplers);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.IASetInputLayout(_layout);
        context.IASetVertexBuffers(0, [_meshes.Vertices, _instanceBuffer!], [TimeMachineMeshes.VertexFloats * 4u, InstanceFloats * 4u], [0u, 0u]);
        context.IASetIndexBuffer(_meshes.Indices, Format.R32_UInt, 0);

        // the lamp's view of the metal
        context.PSSetShaderResources(0, _none);
        context.OMSetRenderTargets((ID3D11RenderTargetView?)null!, _shadowDsv);
        context.ClearDepthStencilView(_shadowDsv!, DepthStencilClearFlags.Depth, 1, 0);
        context.OMSetDepthStencilState(_depthWrite, 0);
        context.RSSetState(_shadowRaster);
        context.RSSetViewport(0, 0, ShadowWidth, ShadowHeight);
        context.VSSetShader(_shadowVs);
        context.PSSetShader(null);
        Draw(context, Metal);

        // the metal
        int w = _width * _samples, h = _height * _samples;
        context.OMSetRenderTargets(_colourRtv, _depthDsv);
        context.ClearRenderTargetView(_colourRtv, new Color4(0, 0, 0, 0));
        context.ClearDepthStencilView(_depthDsv!, DepthStencilClearFlags.Depth, 1, 0);
        context.OMSetBlendState(_opaque);
        context.RSSetState(_raster);
        context.RSSetViewport(0, 0, w, h);
        context.VSSetShader(_mainVs);
        context.PSSetShader(_mainPs);
        context.PSSetShaderResources(0, [_meshes.Brass, _meshes.Room, _meshes.Marks, _shadowSrv!]);
        Draw(context, Metal);

        // the shade in the corners, read off the depth
        context.OMSetRenderTargets(_colourRtv, null);
        context.OMSetDepthStencilState(_depthOff, 0);
        context.OMSetBlendState(_multiply);
        Screen(context, _aoPs!, 7, _depthSrv!);

        // the glass over it
        context.PSSetShaderResource(7, null!);
        context.OMSetRenderTargets(_colourRtv, _depthDsv);
        context.OMSetDepthStencilState(_depthRead, 0);
        context.OMSetBlendState(_over);
        context.IASetInputLayout(_layout);
        context.VSSetShader(_mainVs);
        context.PSSetShader(_glassPs);
        Draw(context, Glass);

        // the glow: bright spots down through ever smaller pictures and back up
        context.OMSetDepthStencilState(_depthOff, 0);
        context.OMSetBlendState(_opaque);
        for (int i = 0; i < BloomLevels; i++)
        {
            context.PSSetShaderResource(4, null!);
            context.OMSetRenderTargets(_bloomRtv[i], null);
            context.RSSetViewport(0, 0, _bloomSize[i].W, _bloomSize[i].H);
            Screen(context, i == 0 ? _brightPs! : _downPs!, 4, i == 0 ? _colourSrv! : _bloomSrv[i - 1]);
        }

        context.OMSetBlendState(_add);
        for (int i = BloomLevels - 2; i >= 0; i--)
        {
            context.PSSetShaderResource(4, null!);
            context.OMSetRenderTargets(_bloomRtv[i], null);
            context.RSSetViewport(0, 0, _bloomSize[i].W, _bloomSize[i].H);
            Screen(context, _upPs!, 4, _bloomSrv[i + 1]);
        }

        context.PSSetShaderResource(4, null!);
        context.OMSetRenderTargets(target, null);
        context.OMSetBlendState(_opaque);
        context.RSSetViewport(0, 0, _width, _height);
        context.PSSetShaderResource(5, _bloomSrv[0]);
        context.PSSetShaderResource(6, _bloomSrv[2]);
        Screen(context, _showPs!, 4, _colourSrv!);
        context.PSSetShaderResources(0, _none);
    }

    private void Screen(ID3D11DeviceContext context, ID3D11PixelShader shader, uint slot, ID3D11ShaderResourceView source)
    {
        context.IASetInputLayout(null);
        context.VSSetShader(_fullVs);
        context.PSSetShader(shader);
        context.PSSetShaderResource(slot, source);
        context.Draw(3, 0);
    }

    private void Draw(ID3D11DeviceContext context, string[] names)
    {
        foreach (var name in names)
        {
            var (start, count) = _ranges[name];
            if (count == 0) continue;
            var part = _meshes!.Parts[_meshes.Names[name]];
            context.DrawIndexedInstanced((uint)part.IndexCount, (uint)count, (uint)part.IndexStart, part.VertexStart, (uint)start);
        }
    }

    private readonly Dictionary<string, (int Start, int Count)> _ranges = new();

    private void Upload(ID3D11DeviceContext context)
    {
        int at = 0;
        foreach (var (name, list) in _lists)
        {
            int count = Math.Min(list.Count / InstanceFloats, MaxInstances - at);
            _ranges[name] = (at, count);
            list.CopyTo(0, _instances, at * InstanceFloats, count * InstanceFloats);
            at += count;
        }

        var mapped = context.Map(_instanceBuffer!, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try { Marshal.Copy(_instances, 0, mapped.DataPointer, at * InstanceFloats); }
        finally { context.Unmap(_instanceBuffer!); }
        context.UpdateSubresource(_constants, _constantBuffer!);
    }

    // ---- the music moves it ----

    private static float Ease(float value, float target, float dt, float up, float down) =>
        value + ((target - value) * (1 - MathF.Exp(-dt * (target > value ? up : down))));

    private static float Smooth(float a, float b, float x)
    {
        x = Math.Clamp((x - a) / (b - a), 0, 1);
        return x * x * (3 - (2 * x));
    }

    private void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0, .1f);
        var audio = frame.Audio;
        _time = (_time + dt) % 3600;
        _level = Ease(_level, audio.Level, dt, 9, 3);
        _kick = Math.Max(audio.Kick, _kick * MathF.Exp(-dt * 7));
        // the charge gathers over seconds: only a stretch of loud music lights the beam
        _charge = Ease(_charge, Smooth(.42f, .85f, (_level * .75f) + (audio.Bass * .3f)), dt, .9f, .45f);

        _wheelSpeed = Ease(_wheelSpeed, .12f + (_level * 1.5f) + (_charge * 6) + (_kick * 2.2f * _level), dt, 2.2f, 1.1f);
        _wheel = (_wheel + (_wheelSpeed * dt)) % MathF.Tau;
        // every wheel of the train turns at its own rate, so the drive is kept as a long count, wrapped at a whole
        // number of turns for all of them
        _train = (_train + (dt * (.08f + (_level * .9f) + (_kick * 1.4f)))) % (MathF.Tau * 5016);
        _sway = Ease(_sway, (audio.Bass - .4f) * .22f, dt, 3, 2);

        for (int i = 0; i < 24; i++) _bands[i] = Ease(_bands[i], Math.Clamp(audio.Bands[i * audio.Bands.Length / 24], 0, 1), dt, 26, 7);

        float glide = _dockLeft < 0 ? 1 : 1 - MathF.Exp(-dt * 10);
        float left = frame.DockLeft, right = frame.DockRight;
        if (right <= left) left = right = .5f;
        _dockLeft += (left - _dockLeft) * glide;
        _dockRight += (right - _dockRight) * glide;

        if (_song != frame.CoverVersion)
        {
            _song = frame.CoverVersion;
            _travelled = 0;
        }

        // years a second
        _travelSpeed = Ease(_travelSpeed, .02f + (_level * _level * 2.2f) + (_charge * 9), dt, 1.5f, 1.5f);
        _travelled = Math.Min(_travelled + (_travelSpeed * dt), 7900);
    }

    private void Build(GpuFrame frame, float width)
    {
        foreach (var list in _lists.Values) list.Clear();
        float left = _dockLeft * width, right = _dockRight * width;
        // the narrower side sets the number of bays, so the two wings match
        float wing = Math.Min(left, width - right);
        int bays = Math.Clamp((int)MathF.Ceiling((wing - WheelRoom) / Bay), 0, MaxColumns - 1);
        float hubLeft = left - 36, hubRight = right + 36, firstLeft = left - WheelRoom - (Bay / 2), firstRight = right + WheelRoom + (Bay / 2);

        Columns(bays, Math.Clamp(frame.Dt, .001f, .1f));
        for (int side = 0; side < 2; side++)
        {
            float dir = side == 0 ? -1 : 1;
            float first = side == 0 ? firstLeft : firstRight;
            Wheel(side, side == 0 ? hubLeft : hubRight);
            Frame(side, first, dir, bays);
            Train(side, first - (dir * Bay), dir, bays * Bay);
        }

        var lamp = Vector3.Normalize(new Vector3(-.42f + (_sway * .6f), .78f, .62f));
        var warm = new Vector3(1f, .80f, .54f);
        var cold = new Vector3(.74f, .88f, 1.12f);
        var tint = Vector3.Lerp(warm, cold, _charge * .28f);
        float glow = Math.Clamp(.10f + (_level * .30f) + (_charge * .55f) + (_kick * .30f * (.3f + _charge)), 0, 1.25f);
        float half = wing / 2;
        Span<float> c = _constants;
        Put(c, 0, frame.Width, frame.Height, _unit, _samples);
        Put(c, 1, SinPitch, CosPitch, Shear, Base);
        Put(c, 2, left - half, right + half, half, _charge);
        Put(c, 3, lamp.X, lamp.Y, lamp.Z, 4.6f + (_kick * .9f));
        Put(c, 4, tint.X, tint.Y, tint.Z, _time);
        Put(c, 5, firstLeft, firstRight, Bay, bays);
        Put(c, 6, hubLeft, hubRight, HubY, glow);
        Put(c, 7, Math.Clamp(frame.Fade, 0, 1), _kick, _sway, _level);
        Put(c, 8, left, right, LensRadius + 3, width);
        _heat.CopyTo(c[36..]);
        _lift.CopyTo(c[84..]);
    }

    private static void Put(Span<float> c, int row, float x, float y, float z, float w)
    {
        c[row * 4] = x;
        c[(row * 4) + 1] = y;
        c[(row * 4) + 2] = z;
        c[(row * 4) + 3] = w;
    }

    private void Columns(int count, float dt)
    {
        for (int i = 0; i < MaxColumns; i++)
        {
            float band = 0;
            if (i < count)
            {
                // the lows by the wheel, the highs at the far end
                float at = i / MathF.Max(1, count - 1) * 22.5f;
                int low = (int)at;
                band = _bands[low] + ((_bands[Math.Min(23, low + 1)] - _bands[low]) * (at - low));
            }

            // a weight on a spring, so a column overshoots a little and settles like a plunger does
            float target = 1.5f + (40 * MathF.Min(1, 1.06f * MathF.Pow(band, 1.2f)));
            for (int step = 0; step < 4; step++)
            {
                float h = dt / 4;
                _speed[i] += (((target - _lift[i]) * 420) - (_speed[i] * 30)) * h;
                _lift[i] = Math.Clamp(_lift[i] + (_speed[i] * h), .5f, 42);
            }

            _heat[i] = Ease(_heat[i], Math.Clamp(.16f + (.95f * MathF.Pow(band, 1.05f)), 0, 1), dt, 24, 6);
            _roll[i] = (_roll[i] + (_speed[i] * dt / 7.5f)) % MathF.Tau;
        }
    }

    private void Add(string part, Matrix4x4 m, int side, float glow = 0, float opacity = 1, float seed = 0, float value = 0, float blur = 0, float faces = 0, float column = 0)
    {
        // Matrix4x4 multiplies rows on the left; the shader takes the three world rows
        _lists[part].AddRange([
            m.M11, m.M21, m.M31, m.M41,
            m.M12, m.M22, m.M32, m.M42,
            m.M13, m.M23, m.M33, m.M43,
            glow, side, opacity, seed,
            value, blur, faces, column]);
    }

    private void Wheel(int side, float x)
    {
        // turned to face the traveller, leaning back a little
        float yaw = side == 0 ? .74f : -.74f;
        var stand = Matrix4x4.CreateScale(WheelScale) * Matrix4x4.CreateRotationX(-.16f) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(x, HubY, 0);
        float spin = side == 0 ? -_wheel : _wheel;
        Add("ring", Matrix4x4.CreateRotationZ(spin) * stand, side, seed: .3f);
        Add("spider", Matrix4x4.CreateRotationZ(-spin) * stand, side, seed: .6f);
        Add("strut", stand, side, seed: .1f + side);
        Add("lens", Matrix4x4.CreateRotationZ(-spin) * stand, side, glow: .16f + (_charge * .42f), opacity: 1);
        // a blade that turns fast is seen where it was a moment ago as well
        float sweep = _wheelSpeed * .022f;
        int ghosts = Math.Clamp((int)MathF.Ceiling(sweep / .022f), 1, 6);
        for (int b = 0; b < 7; b++)
        {
            for (int g = 0; g < ghosts; g++)
            {
                float at = (b * MathF.Tau / 7) + spin + ((g - ((ghosts - 1) / 2f)) * sweep / ghosts);
                Add("blade", Matrix4x4.CreateRotationZ(at) * stand, side, glow: _charge * .55f, opacity: 1f / MathF.Pow(ghosts, .85f));
            }
        }
    }

    private void Frame(int side, float first, float dir, int bays)
    {
        // the counter: seven drums over four bays, in the middle of the wing
        const int counterBays = 4;
        int counter = bays >= counterBays + 4 ? Math.Max(1, (bays / 2) - 3) : -1;
        for (int i = 0; i < bays; i++)
        {
            float x = first + (dir * i * Bay);
            Add("bay", Matrix4x4.CreateTranslation(x, 0, 0), side, seed: i * .137f);
            Add("socket", Matrix4x4.CreateScale(.94f) * Matrix4x4.CreateTranslation(x, 19.8f, -4.6f), side, seed: i * .31f);
            var top = Matrix4x4.CreateTranslation(x, 25.5f + _lift[i], -4.6f);
            Add("filament", top, side, glow: _heat[i]);
            Add("crown", top, side, seed: i * .23f);
            Add("glass", top, side, glow: _heat[i], seed: 9);
            if (counter < 0 || i < counter || i >= counter + counterBays)
            {
                Add("barrel", Matrix4x4.CreateRotationZ(-_roll[i]) * AcrossAt(x, 1), side, seed: i * .41f);
                Add("bracket", Matrix4x4.CreateTranslation(x + (Bay / 2), 10.6f, 6.5f), side);
            }
        }

        Add("post", Matrix4x4.CreateTranslation(first - (dir * ((Bay / 2) + 3)), 0, 1), side, seed: .2f);
        if (counter >= 0) Counter(side, first + (dir * (counter + ((counterBays - 1) / 2f)) * Bay));
    }

    // a part turned about z, laid across the strip
    private static Matrix4x4 AcrossAt(float x, float length) =>
        new Matrix4x4(0, 0, 1, 0, 0, 1, 0, 0, length, 0, 0, 0, 0, 0, 0, 1) * Matrix4x4.CreateTranslation(x, 10.6f, 3.4f);

    private void Counter(int side, float middle)
    {
        // the left machine goes back, the right one forward
        double years = side == 0 ? -Math.Min(_travelled, DateTime.Today.Year - 2) : _travelled;
        var date = DateTime.Today.AddDays(years * 365.2425);
        float speed = _travelSpeed;
        double year = date.Year + ((date.DayOfYear - 1 + date.TimeOfDay.TotalDays) / 366.0);
        double month = date.Month - 1 + ((date.Day - 1 + date.TimeOfDay.TotalDays) / DateTime.DaysInMonth(date.Year, date.Month));
        double day = date.Day + date.TimeOfDay.TotalDays;

        float x = middle - 41.4f;
        for (int place = 3; place >= 0; place--)
        {
            Drum(x, Wheelwork(year, place), speed / MathF.Pow(10, place), 10, 0, 1);
            x += 11;
        }

        x += 4;
        Drum(x, (float)(Math.Floor(month) + Carry(month)), speed * 12, 12, 1, 1.62f);
        x += 15;
        Drum(x, Wheelwork(day, 1), speed * 36, 10, 0, 1);
        x += 11;
        Drum(x, Wheelwork(day, 0), speed * 365, 10, 0, 1);

        void Drum(float at, float value, float rate, int faces, int column, float length) =>
            Add("digit", AcrossAt(at, length), side, seed: at * .13f, value: value, blur: Math.Clamp(rate * .03f, 0, 1), faces: faces, column: column);
    }

    // a drum steps in the last tenth of the turn of the one below it
    private static float Carry(double value) => Smooth(.88f, 1f, (float)(value - Math.Floor(value)));

    private static float Wheelwork(double value, int place)
    {
        double whole = Math.Floor(value);
        float carry = Carry(value);
        for (int i = 0; i < place; i++)
        {
            if ((long)whole % 10 != 9) carry = 0;
            whole = Math.Floor(whole / 10);
        }

        return (long)whole % 10 + carry;
    }

    private static readonly (string Part, int Teeth, float Y, float Z)[] TrainParts =
    [
        ("gear38", 38, 38, -19), ("gear16", 16, 55, -19), ("gear30", 30, 40, -19), ("gear12", 12, 27, -19), ("gear22", 22, 45, -19),
        ("gear16", 16, 32, -19), ("gear38", 38, 41, -19), ("gear12", 12, 57, -19), ("gear30", 30, 39, -19), ("gear22", 22, 53, -19),
    ];

    private void Train(int side, float from, float dir, float length)
    {
        if (length < Bay) return;
        float x = from + (dir * 18), angle = _train * 22 / 38 * -dir, y = TrainParts[0].Y;
        int teeth = TrainParts[0].Teeth;
        for (int i = 0; i < 60; i++)
        {
            var part = TrainParts[i % TrainParts.Length];
            if (i > 0)
            {
                float reach = (teeth + part.Teeth) * GearScale, dy = part.Y - y;
                float dx = dir * MathF.Sqrt(MathF.Max(1, (reach * reach) - (dy * dy)));
                // the angle that puts a gap of this wheel where the last one has a tooth
                float contact = MathF.Atan2(dy, dx);
                float phase = (contact - angle) * teeth / MathF.Tau;
                phase -= MathF.Floor(phase);
                float turned = contact + MathF.PI - ((.5f - phase) * MathF.Tau / part.Teeth);
                x += dx;
                y = part.Y;
                angle = turned;
                teeth = part.Teeth;
            }

            if ((x - from) * dir > length + 30) break;
            Add(part.Part, Matrix4x4.CreateRotationZ(angle) * Matrix4x4.CreateScale(GearScale) * Matrix4x4.CreateTranslation(x, part.Y, part.Z), side, seed: i * .19f);
        }
    }
}
