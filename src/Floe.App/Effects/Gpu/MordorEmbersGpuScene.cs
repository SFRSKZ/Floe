using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Mount Doom Embers &amp; Ring-Fire (Mordor): volcanic crimson-black horizon, turbulent molten lava
/// wave ribbons driven by the 24-band spectrum, and rising glowing ash/cinders on beats.
/// </summary>
public sealed class MordorEmbersGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public MordorEmbersGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 4.8f));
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
    }

    private const string Shared = """
        cbuffer MordorEmbers : register(b0)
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
        };

        """ + ShaderHelpers;

    private const string FeedbackPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float2 drift = float2(0.0014 * sin(Time * 1.7 + uv.y * 6.0), 0.0036) * (0.7 + Level * 1.3);
            float4 prev = Last.Sample(Linear, saturate(uv + drift));
            float decay = pow(0.11, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            float b = Band(uv.x);
            float turb = (Noise(float2(uv.x * 16.0, uv.y * 6.0 + Time * 1.4)) - 0.5) * 0.14;
            float yLava = 0.74 - (0.50 * b) + turb;
            float ribbon = exp(-pow((uv.y - yLava) * 7.2, 2.0)) * (0.38 + 1.05 * b);

            // Rising volcanic cinders
            float2 cell = float2(floor(uv.x * 72.0), floor((uv.y + Time * 0.24) * 16.0));
            float rnd = Hash(cell);
            float cinder = step(0.955, rnd) * (0.42 + Surge * 1.05) * smoothstep(0.08, 0.95, uv.y);

            float3 crimson = float3(0.86, 0.14, 0.06);
            float3 ringFire = float3(1.00, 0.52, 0.10);
            float3 fresh = lerp(crimson, ringFire, saturate(b * 1.3 + Surge * 0.45)) * (ribbon + cinder);

            float3 outRgb = max(trail, fresh * 0.95);
            return float4(outRgb, 1.0);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float3 field = Last.Sample(Linear, uv).rgb;

            float b = Band(uv.x);
            float horizon = pow(saturate(uv.y), 2.0) * (0.30 + 0.56 * b + 0.30 * Surge);
            float3 ashRed = float3(0.32, 0.05, 0.03);
            float3 molten = float3(1.00, 0.42, 0.09);
            float3 whiteHot = float3(1.00, 0.88, 0.48);

            float shimmer = 0.84 + 0.16 * Noise(float2(uv.x * 30.0 + Time * 1.8, uv.y * 12.0));
            float3 baseGlow = lerp(ashRed, molten, saturate(horizon * 1.3)) * horizon;
            float3 rgb = baseGlow + field * shimmer * 1.18 + whiteHot * pow(saturate(field.r), 2.5) * 0.38;

            float topFade = smoothstep(0.0, 0.32, uv.y);
            float edgeFade = smoothstep(0.0, 0.03, uv.x) * smoothstep(1.0, 0.97, uv.x);
            rgb *= topFade * edgeFade * Fade;

            if (DockRight > DockLeft)
            {
                float clearance = max(DockLeft - uv.x, uv.x - DockRight) * Size.x;
                float dockFade = clearance < 0 ? 0.18 : 1.0 - (0.82 * exp(-clearance / max(1.0, 26.0 * Dip)));
                rgb *= dockFade;
            }

            float alpha = saturate(max(rgb.r, max(rgb.g, rgb.b)));
            return float4(rgb, alpha);
        }
        """;
}
