using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Pelennor Dawn (Rohan): wind-swept golden silk waves, rising dawn embers on audio beats, and a soft
/// Riddermark emerald-to-gold horizon shimmer drawn as premultiplied light over the glass/taskbar.
/// </summary>
public sealed class RohanDawnGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public RohanDawnGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 4.5f));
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
        cbuffer RohanDawn : register(b0)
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
            // Wind-swept drift to the right and slightly upward
            float2 drift = float2(-0.0022, 0.0018) * (0.6 + Level * 1.4);
            float4 prev = Last.Sample(Linear, saturate(uv + drift));
            float decay = pow(0.14, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            // Audio-driven golden dawn silk wave + beat embers
            float b = Band(uv.x);
            float yWave = 0.72 - (0.48 * b) + 0.08 * sin(uv.x * 11.0 - Time * 1.9);
            float ribbon = exp(-pow((uv.y - yWave) * 7.5, 2.0)) * (0.35 + 0.95 * b);

            // Rising dawn embers on beats
            float2 cell = float2(floor(uv.x * 64.0), floor((uv.y + Time * 0.18) * 14.0));
            float rnd = Hash(cell);
            float ember = step(0.965, rnd) * (0.35 + Surge * 0.9) * smoothstep(0.1, 0.95, uv.y);

            float waveBoost = ribbon + ember;
            float3 gold = float3(0.96, 0.74, 0.28);
            float3 emerald = float3(0.18, 0.56, 0.32);
            float3 fresh = lerp(emerald, gold, saturate(b * 1.4 + Surge * 0.4)) * waveBoost;

            float3 outRgb = max(trail, fresh * 0.92);
            return float4(outRgb, 1.0);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float3 field = Last.Sample(Linear, uv).rgb;

            // Subtle Pelennor dawn horizon glow along the lower edge
            float b = Band(uv.x);
            float horizon = pow(saturate(uv.y), 2.1) * (0.28 + 0.55 * b + 0.25 * Surge);
            float3 emeraldDeep = float3(0.08, 0.30, 0.17);
            float3 meduseldGold = float3(0.94, 0.72, 0.28);
            float3 dawnWhite = float3(1.00, 0.93, 0.72);

            float shimmer = 0.85 + 0.15 * Noise(float2(uv.x * 28.0 - Time * 1.4, uv.y * 8.0));
            float3 baseGlow = lerp(emeraldDeep, meduseldGold, saturate(horizon * 1.35)) * horizon;
            float3 silk = field * shimmer;
            float3 rgb = baseGlow + silk * 1.15 + dawnWhite * pow(saturate(max(field.r, field.g)), 2.4) * 0.35;

            // Soft top & edge fade so the light melts into the glass
            float topFade = smoothstep(0.0, 0.35, uv.y);
            float edgeFade = smoothstep(0.0, 0.03, uv.x) * smoothstep(1.0, 0.97, uv.x);
            rgb *= topFade * edgeFade * Fade;

            // When floating dock sits in front, soften behind it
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
