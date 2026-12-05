using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Beacons of Gondor &amp; Night Sky: deep midnight-navy horizon, shimmering silver starlight bands,
/// and warm golden-white beacon flames that flare on beats and glide smoothly with feedback trails.
/// </summary>
public sealed class GondorBeaconsGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public GondorBeaconsGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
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
        cbuffer GondorBeacons : register(b0)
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
            float2 drift = float2(0.0, 0.0028) * (0.7 + Level * 1.1);
            float4 prev = Last.Sample(Linear, saturate(uv + drift));
            float decay = pow(0.12, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            float b = Band(uv.x);
            // Silver starlight wave
            float yStar = 0.70 - (0.44 * b) + 0.06 * cos(uv.x * 13.0 + Time * 1.6);
            float ribbon = exp(-pow((uv.y - yStar) * 8.0, 2.0)) * (0.30 + 0.90 * b);

            // Beacon peaks along the horizon
            float beaconX = abs(frac(uv.x * 7.0) - 0.5) * 2.0;
            float beacon = exp(-beaconX * beaconX * 14.0) * pow(saturate(uv.y), 1.6) * (0.25 + 1.05 * b + 0.55 * Surge);

            float3 silver = float3(0.74, 0.84, 0.98);
            float3 beaconGold = float3(1.00, 0.84, 0.48);
            float3 fresh = silver * ribbon + beaconGold * beacon;

            float3 outRgb = max(trail, fresh * 0.92);
            return float4(outRgb, 1.0);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float3 field = Last.Sample(Linear, uv).rgb;

            float b = Band(uv.x);
            float horizon = pow(saturate(uv.y), 2.2) * (0.26 + 0.50 * b + 0.28 * Surge);
            float3 navyDeep = float3(0.10, 0.19, 0.36);
            float3 silverCore = float3(0.84, 0.90, 0.98);
            float3 flameWhite = float3(1.00, 0.95, 0.80);

            float shimmer = 0.86 + 0.14 * Noise(float2(uv.x * 32.0 + Time * 1.1, uv.y * 10.0));
            float3 baseGlow = lerp(navyDeep, silverCore, saturate(horizon * 1.25)) * horizon;
            float3 rgb = baseGlow + field * shimmer * 1.12 + flameWhite * pow(saturate(field.r), 2.3) * 0.32;

            float topFade = smoothstep(0.0, 0.34, uv.y);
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
