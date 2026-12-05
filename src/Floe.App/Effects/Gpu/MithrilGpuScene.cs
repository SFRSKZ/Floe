using System;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Forged Mithril (True-silver): high-contrast sculpted liquid-silver veins over dark/clear glass,
/// 3D finite-difference metallic specular highlights, subtle chainmail glints, and soft Reinhard tonemapping.
/// </summary>
public sealed class MithrilGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 36;

    private float _clock;
    private float _surge;
    private float _dockLeft;
    private float _dockRight;

    public MithrilGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        if (Beat.Hit) _surge = 1;
        else _surge = Math.Max(0, _surge - (frame.Dt * 4.4f));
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
        cbuffer Mithril : register(b0)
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
            float2 drift = float2(-0.0014, 0.0016) * (0.55 + Level * 0.9);
            float4 prev = Last.Sample(Linear, saturate(uv + drift));
            float decay = pow(0.06, max(Dt, 0.001));
            float3 trail = prev.rgb * decay;

            float b = Band(uv.x);
            float b2 = Band(saturate(uv.x * 0.85 + 0.08));

            // Two thin, interwoven molten-silver veins (no full-height white wash)
            float y1 = 0.68 - (0.44 * b) + 0.06 * sin(uv.x * 16.0 - Time * 2.4);
            float y2 = 0.74 - (0.36 * b2) + 0.05 * cos(uv.x * 23.0 + Time * 1.9);

            float vein1 = exp(-pow((uv.y - y1) * 14.0, 2.0)) * (0.28 + 0.95 * b);
            float vein2 = exp(-pow((uv.y - y2) * 17.0, 2.0)) * (0.22 + 0.80 * b2);

            // Fine rising starlight sparks on beats
            float2 cell = float2(floor(uv.x * 84.0), floor((uv.y + Time * 0.24) * 18.0));
            float spark = step(0.972, Hash(cell)) * (0.30 + Surge * 0.90) * smoothstep(0.08, 0.95, uv.y);

            float3 fresh = float3(vein1, vein2, spark);
            float3 outRgb = max(trail, fresh * 0.92);
            return float4(outRgb, 1.0);
        }
        """;

    private const string ShowPs = """
        float RingWeave(float2 px)
        {
            float2 g1 = frac(px / 12.0) - 0.5;
            float2 g2 = frac((px + float2(6.0, 6.0)) / 12.0) - 0.5;
            float r1 = exp(-pow(abs(length(g1) - 0.34) * 12.0, 2.0));
            float r2 = exp(-pow(abs(length(g2) - 0.34) * 12.0, 2.0));
            return saturate(max(r1, r2));
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 invSize = 1.0 / max(Size, 1.0);
            float2 uv = position.xy * invSize;
            float3 field = Last.Sample(Linear, uv).rgb;

            // Finite-difference 3D metallic surface normal from the thin liquid veins
            float2 texel = invSize * 2.0;
            float3 fL = Last.Sample(Linear, saturate(uv - float2(texel.x, 0))).rgb;
            float3 fR = Last.Sample(Linear, saturate(uv + float2(texel.x, 0))).rgb;
            float3 fU = Last.Sample(Linear, saturate(uv - float2(0, texel.y))).rgb;
            float3 fD = Last.Sample(Linear, saturate(uv + float2(0, texel.y))).rgb;

            float hL = fL.r * 0.7 + fL.g * 0.5;
            float hR = fR.r * 0.7 + fR.g * 0.5;
            float hU = fU.r * 0.7 + fU.g * 0.5;
            float hD = fD.r * 0.7 + fD.g * 0.5;
            float3 n = normalize(float3((hL - hR) * 4.5, (hU - hD) * 4.5, 0.42));

            float3 lightDir = normalize(float3(0.45 * sin(Time * 0.9), -0.70, 0.55));
            float3 halfVec = normalize(lightDir + float3(0, 0, 1));
            float spec = pow(saturate(dot(n, halfVec)), 24.0);
            float fresnel = pow(1.0 - saturate(n.z), 2.4);

            float2 dipPx = position.xy / max(1.0, Dip);
            float weave = RingWeave(dipPx);

            float3 troughSteel = float3(0.06, 0.11, 0.19);
            float3 mirrorSilver = float3(0.54, 0.66, 0.78);
            float3 starCrest = float3(0.96, 0.98, 1.00);
            float3 iceBlue = float3(0.40, 0.86, 1.00);
            float3 paleViolet = float3(0.72, 0.59, 1.00);

            float veinMask = saturate(field.r * 0.85 + field.g * 0.65);
            float3 irid = lerp(iceBlue, paleViolet, 0.5 + 0.5 * sin(uv.x * 11.0 - Time * 1.4));

            float3 metal = lerp(troughSteel * veinMask, mirrorSilver, smoothstep(0.15, 0.85, veinMask));
            metal += irid * (fresnel * (0.45 + 0.50 * Surge) * veinMask);
            metal += starCrest * (spec * (0.55 + 0.45 * Surge) * veinMask);

            // Subtle chainmail glint strictly inside lit vein/beat regions
            float weaveMask = smoothstep(0.18, 0.75, veinMask) * (0.20 + 0.80 * Surge);
            metal += lerp(mirrorSilver, starCrest, spec) * (weave * weaveMask * 0.28);
            metal += starCrest * field.b * 0.75;

            // Soft Reinhard tonemap so highlights never clip flat white
            metal = metal / (1.0 + metal * 0.85);

            float topFade = smoothstep(0.0, 0.28, uv.y);
            float edgeFade = smoothstep(0.0, 0.03, uv.x) * smoothstep(1.0, 0.97, uv.x);
            float3 rgb = metal * topFade * edgeFade * Fade;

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
