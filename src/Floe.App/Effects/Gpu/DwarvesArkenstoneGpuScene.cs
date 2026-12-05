using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Heart of the Mountain (Arkenstone &amp; Ithildin): deep basalt-indigo cavern base with slowly swirling
/// ice-blue, starlight-white, and soft-violet nebula ribbons, prism glints, and Erebor gold warmth on beats.
/// </summary>
public sealed class DwarvesArkenstoneGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public DwarvesArkenstoneGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 4.0f));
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
        cbuffer DwarvesArkenstone : register(b0)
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
            float2 drift = float2(0.0018 * cos(Time * 0.9 + uv.y * 4.0), 0.0024) * (0.7 + Level * 1.1);
            float4 prev = Last.Sample(Linear, saturate(uv + drift));
            float decay = pow(0.13, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            float b = Band(uv.x);
            float neb = (Noise(float2(uv.x * 14.0 - Time * 0.8, uv.y * 5.0 + Time * 0.6)) - 0.5) * 0.16;
            float yWave = 0.70 - (0.45 * b) + neb;
            float ribbon = exp(-pow((uv.y - yWave) * 7.6, 2.0)) * (0.34 + 0.96 * b);

            // Crystalline starlight glints
            float2 cell = float2(floor(uv.x * 84.0), floor((uv.y + Time * 0.16) * 18.0));
            float rnd = Hash(cell);
            float glint = step(0.962, rnd) * (0.40 + Surge * 0.95) * smoothstep(0.08, 0.95, uv.y);

            float3 iceBlue = float3(0.42, 0.88, 1.00);
            float3 softViolet = float3(0.76, 0.58, 1.00);
            float3 ereborGold = float3(0.94, 0.74, 0.34);
            float3 nebHue = lerp(iceBlue, softViolet, 0.35 + 0.35 * sin(uv.x * 8.0 + Time * 1.1));
            float3 fresh = nebHue * ribbon + lerp(float3(0.95, 0.98, 1.0), ereborGold, Surge * 0.45) * glint;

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
            float horizon = pow(saturate(uv.y), 2.1) * (0.26 + 0.52 * b + 0.26 * Surge);
            float3 cavernBlue = float3(0.08, 0.18, 0.32);
            float3 arkenIce = float3(0.54, 0.92, 1.00);
            float3 starWhite = float3(0.96, 0.98, 1.00);

            float shimmer = 0.85 + 0.15 * Noise(float2(uv.x * 32.0 - Time * 1.2, uv.y * 10.0));
            float3 baseGlow = lerp(cavernBlue, arkenIce, saturate(horizon * 1.3)) * horizon;
            float3 rgb = baseGlow + field * shimmer * 1.15 + starWhite * pow(saturate(field.b), 2.3) * 0.34;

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
