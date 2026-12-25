using System;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// The strip under a dock that has shrunk: the scene draws into this pass's own picture (<see cref="SceneTarget"/>),
/// which then stands on the strip's foot as high as the dock is now, the rest of the strip staying empty. The window
/// keeps its size, so nothing moves on the desktop and picture and height always arrive in the same frame.
/// <para>While the dock moves the picture is stretched to its height. Once it rests the scene is laid out anew for that
/// height, and the last picture of the old layout fades over the new one (<see cref="Keep"/>).</para>
/// <para>Every method runs on the GPU host's render thread.</para>
/// </summary>
internal sealed class ShrinkPass : IDisposable
{
    private const float FadeSeconds = .24f;

    private readonly float[] _values = new float[8];
    private readonly ID3D11Buffer[] _constantBuffer = new ID3D11Buffer[1];
    private readonly ID3D11SamplerState[] _sampler = new ID3D11SamplerState[1];
    private readonly ID3D11ShaderResourceView[] _inputs = new ID3D11ShaderResourceView[2];
    private readonly ID3D11ShaderResourceView[] _noInputs = new ID3D11ShaderResourceView[2];
    private readonly Viewport[] _viewport = new Viewport[1];

    private int _width;
    private int _height;
    private float _old;
    // whether the picture holds the frame just shown
    private bool _shown;
    private ID3D11Device? _device;
    private ID3D11Texture2D? _sceneTexture, _oldTexture;
    private ID3D11RenderTargetView? _sceneTarget;
    private ID3D11ShaderResourceView? _sceneView, _oldView;
    private ID3D11VertexShader? _vertexShader;
    private ID3D11PixelShader? _pixelShader;
    private ID3D11Buffer? _constants;
    private ID3D11BlendState? _opaque;
    private ID3D11RasterizerState? _raster;
    private ID3D11DepthStencilState? _noDepth;

    /// <summary>The strip as the scene draws it; null until <see cref="Resize"/> made one.</summary>
    public ID3D11RenderTargetView? SceneTarget => _sceneTarget;

    /// <summary>The picture of the old layout has not gone yet.</summary>
    public bool Fading => _old > 0;

    public void Initialize(ID3D11Device device)
    {
        ReleaseDevice();
        _device = device;
        _vertexShader = device.CreateVertexShader(Compile("vs_4_0", FullscreenVs).Span, null);
        _pixelShader = device.CreatePixelShader(Compile("ps_4_0", ShrinkPs).Span, null);
        _constants = device.CreateBuffer(new BufferDescription((uint)(_values.Length * 4), BindFlags.ConstantBuffer, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0));
        _opaque = device.CreateBlendState(BlendDescription.Opaque);
        _raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
        _noDepth = device.CreateDepthStencilState(DepthStencilDescription.None);
        _sampler[0] = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
    }

    /// <summary>The scene's strip, in the size the scene is laid out for.</summary>
    public void Resize(int sceneWidth, int sceneHeight)
    {
        sceneWidth = Math.Max(1, sceneWidth);
        sceneHeight = Math.Max(1, sceneHeight);
        if (sceneWidth == _width && sceneHeight == _height && _sceneTarget is not null) return;

        ReleaseScene();
        if (_device is null) return;
        _width = sceneWidth;
        _height = sceneHeight;
        _sceneTexture = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)sceneWidth, (uint)sceneHeight, 1, 1,
            BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
        _sceneTarget = _device.CreateRenderTargetView(_sceneTexture, null);
        _sceneView = _device.CreateShaderResourceView(_sceneTexture, null);
    }

    /// <summary>The scene is about to be laid out for another height: what it last drew stays, and fades from here on.</summary>
    public void Keep()
    {
        if (!_shown || _sceneView is null) return;
        ReleaseOld();
        _oldTexture = _sceneTexture;
        _oldView = _sceneView;
        _sceneTarget?.Dispose();
        _sceneTexture = null;
        _sceneView = null;
        _sceneTarget = null;
        _width = _height = 0;
        _shown = false;
        _old = 1;
    }

    /// <summary>The scene draws straight onto the strip again: what this pass holds is no longer the last frame.</summary>
    public void Rest()
    {
        _shown = false;
        ReleaseOld();
    }

    /// <summary>Stands the picture on the foot of <paramref name="target"/>, <paramref name="drawn"/> pixels high.</summary>
    public void Apply(ID3D11DeviceContext context, ID3D11RenderTargetView target, int width, int height, float drawn, float dt)
    {
        if (_sceneView is null || _pixelShader is null || _vertexShader is null || _constants is null) return;

        drawn = Math.Clamp(drawn, 1, Math.Max(1, height));
        if (_old > 0 && (_old -= dt / FadeSeconds) <= 0) ReleaseOld();
        _values[0] = Math.Max(1, width);
        _values[1] = Math.Max(1, height);
        _values[2] = drawn;
        // smootherstep, so the old picture neither starts nor ends its going with a jolt
        _values[3] = _old * _old * _old * ((_old * ((_old * 6) - 15)) + 10);
        // two looks per pixel while rows are squeezed together; one, dead on the texel, at rest
        _values[4] = _height > drawn + .5f ? .25f / drawn : 0;

        context.PSSetShaderResources(0, _noInputs);
        _viewport[0] = new Viewport(0, 0, Math.Max(1, width), Math.Max(1, height), 0, 1);
        context.RSSetViewports(_viewport);
        context.OMSetRenderTargets(target, null);
        context.OMSetDepthStencilState(_noDepth, 0);
        context.OMSetBlendState(_opaque);
        context.RSSetState(_raster);
        context.IASetInputLayout(null);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(_vertexShader);
        context.PSSetShader(_pixelShader);
        context.UpdateSubresource(_values, _constants);
        _constantBuffer[0] = _constants;
        context.PSSetConstantBuffers(0, _constantBuffer);
        context.PSSetSamplers(0, _sampler);
        _inputs[0] = _sceneView;
        _inputs[1] = _oldView!;
        context.PSSetShaderResources(0, _inputs);
        context.Draw(3, 0);
        context.PSSetShaderResources(0, _noInputs);
        _shown = true;
    }

    public void ReleaseDevice()
    {
        ReleaseScene();
        ReleaseOld();
        _vertexShader?.Dispose(); _vertexShader = null;
        _pixelShader?.Dispose(); _pixelShader = null;
        _constants?.Dispose(); _constants = null;
        _opaque?.Dispose(); _opaque = null;
        _raster?.Dispose(); _raster = null;
        _noDepth?.Dispose(); _noDepth = null;
        _sampler[0]?.Dispose(); _sampler[0] = null!;
        _constantBuffer[0] = null!;
        _device = null;
    }

    public void Dispose() => ReleaseDevice();

    private void ReleaseScene()
    {
        _sceneView?.Dispose(); _sceneView = null;
        _sceneTarget?.Dispose(); _sceneTarget = null;
        _sceneTexture?.Dispose(); _sceneTexture = null;
        _width = _height = 0;
        _shown = false;
    }

    private void ReleaseOld()
    {
        _old = 0;
        _oldView?.Dispose(); _oldView = null;
        _oldTexture?.Dispose(); _oldTexture = null;
        _inputs[1] = null!;
    }

    private static ReadOnlyMemory<byte> Compile(string profile, string source) =>
        Floe.App.Effects.Gpu.GpuShaderCache.Compile(source, "main", "Shrink", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);

    private const string FullscreenVs = """
        float4 main(uint id : SV_VertexID) : SV_Position
        {
            float2 uv = float2((id << 1) & 2, id & 2);
            return float4((uv.x * 2) - 1, 1 - (uv.y * 2), 0, 1);
        }
        """;

    private const string ShrinkPs = """
        cbuffer Params : register(b0)
        {
            float2 Size;
            float Drawn;
            float Old;
            float Tap;
            float3 Spare;
        };

        Texture2D<float4> Now : register(t0);
        Texture2D<float4> Before : register(t1);
        SamplerState Linear : register(s0);

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float up = Size.y - position.y;              // pixels above the strip's foot
            float cover = saturate(Drawn - up + .5);
            clip(cover - .001);
            float2 uv = float2(position.x / Size.x, 1 - (up / Drawn)), tap = float2(0, Tap);
            float4 now = (Now.SampleLevel(Linear, uv - tap, 0) + Now.SampleLevel(Linear, uv + tap, 0)) * .5;
            float4 before = (Before.SampleLevel(Linear, uv - tap, 0) + Before.SampleLevel(Linear, uv + tap, 0)) * .5;
            return lerp(now, before, Old) * cover;
        }
        """;
}
