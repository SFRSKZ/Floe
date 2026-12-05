using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Unseen / Wraith World (Weathertop): sharp spectral silhouette crests shedding turbulent,
/// wind-swept ghostly ash-green and pale bone-white mist wisps with subtle edge heat-haze warp.
/// </summary>
public sealed class WraithWorldGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public WraithWorldGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 4.2f));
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
        cbuffer WraithWorld : register(b0)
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

            // Turbulent domain-warped storm wind tearing mist wisps upward and outward
            float nA = Noise(float2(uv.x * 16.0 - Time * 1.4, uv.y * 6.0 + Time * 1.1));
            float nB = Noise(float2(uv.x * 32.0 + Time * 0.9, uv.y * 12.0 - Time * 1.6));
            float2 wind = float2(-0.0028 + (nA - 0.5) * 0.0032, 0.0046 + (nB - 0.5) * 0.0022) * (0.75 + Level * 1.35);

            float4 prev = Last.Sample(Linear, saturate(uv + wind));
            float decay = pow(0.08, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            // Jagged spectral silhouette crests driven by audio bands
            float b = Band(uv.x);
            float jag = (nA - 0.5) * 0.12 + (nB - 0.5) * 0.06;
            float yCrest = 0.74 - (0.50 * b) + jag;

            // Core mist, sharp trembling edge corona, and fine wisp filaments
            float coreMist = smoothstep(yCrest - 0.04, yCrest + 0.28, uv.y) * (0.20 + 0.65 * b);
            float corona = exp(-pow((uv.y - yCrest) * 14.0, 2.0)) * (0.35 + 0.95 * b + 0.35 * Surge);
            float wisps = exp(-pow((uv.y - (yCrest - 0.06 * nA)) * 9.0, 2.0)) * smoothstep(0.35, 0.9, nB) * (0.30 + 0.85 * b);

            float3 fresh = float3(coreMist, corona, wisps);
            float3 outRgb = max(trail, fresh * 0.92);
            return float4(outRgb, 1.0);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);

            // Subtle wraith heat-haze UV warp
            float haze = Noise(float2(uv.x * 26.0 - Time * 2.1, uv.y * 10.0 + Time * 1.5)) - 0.5;
            float3 field = Last.Sample(Linear, saturate(uv + float2(haze * 0.004, haze * 0.008))).rgb;

            // Weathertop Unseen World palette: dark slate -> ghostly ash-green -> pale bone-white
            float3 darkSlate = float3(0.04, 0.07, 0.08);
            float3 ashGreen = float3(0.36, 0.44, 0.42);
            float3 boneWhite = float3(0.86, 0.91, 0.87);

            float3 col = darkSlate * field.r * 0.75;
            col += ashGreen * (field.r * 0.55 + field.b * 0.95);
            col += boneWhite * (field.g * (0.85 + 0.35 * Surge) + field.b * 0.30);

            // Reinhard tonemap so mist stays atmospheric and never blows out flat
            col = col / (1.0 + col * 0.90);

            float topFade = smoothstep(0.0, 0.30, uv.y);
            float edgeFade = smoothstep(0.0, 0.03, uv.x) * smoothstep(1.0, 0.97, uv.x);
            float3 rgb = col * topFade * edgeFade * Fade;

            if (DockRight > DockLeft)
            {
                float clearance = max(DockLeft - uv.x, uv.x - DockRight) * Size.x;
                float dockFade = clearance < 0 ? 0.18 : 1.0 - (0.82 * exp(-clearance / max(1.0, 26.0 * Dip)));
                rgb *= dockFade;
            }

            float alpha = saturate(max(rgb.r, max(rgb.g, rgb.b)) * 1.15);
            return float4(rgb, alpha);
        }
        """;
}
