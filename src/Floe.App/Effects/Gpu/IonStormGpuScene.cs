namespace Floe.App.Effects.Gpu;

/// <summary>
/// Ion Storm: three crackling ribbons of charge (violet to ember) thrown about by layered noise; the bass widens
/// their writhing, the treble brightens them. A port of the "glass.ion" WebGL plugin, with the top of the strip
/// dissolving towards its upper edge.
/// </summary>
public sealed class IonStormGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 32;

    private float _clock, _energy;

    public IonStormGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock = (_clock + frame.Dt) % 3600;
        _energy += (frame.Audio.Bass - _energy) * (1 - MathF.Exp(-frame.Dt * 13));
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = Math.Clamp(frame.Fade, 0, 1);
        d[3] = _clock;
        d[4] = _energy;
        d[5] = frame.Audio.Treble;
        PutBands(8, frame);
    }

    private const string Shared = """
        cbuffer IonStorm : register(b0)
        {
            float2 Size;
            float Fade;
            float Time;
            float Bass;
            float High;
            float2 Pad;
            float4 Bands[6];
        };

        """ + ShaderHelpers;

    // everything is drawn in one pass; nothing is carried from frame to frame
    private const string FeedbackPs = """
        float4 main(float4 position : SV_Position) : SV_Target { return 0; }
        """;

    private const string ShowPs = """
        float Cloud(float2 p)
        {
            float a = 0;
            for (int i = 0; i < 5; i++)
            {
                a += exp2(-float(i + 1)) * Noise(p);
                p = float2((1.6 * p.x) - (1.2 * p.y), (1.2 * p.x) + (1.6 * p.y)) + 5.0;
            }
            return a;
        }

        float Glow(float d, float w) { return w / (abs(d) + w); }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 u = float2(position.x / Size.x, 1.0 - position.y / Size.y);
            float2 p = (u - 0.5) * float2(Size.x / Size.y, 1.0);
            float x = p.x, y = p.y, t = Time;
            float3 c = 0;
            for (int i = 0; i < 3; i++)
            {
                float j = i;
                float2 q = float2(x * 2.0 + j * 7.0, y - t * 0.3);
                float d = y + 0.04 + j * 0.08 - (Cloud(q + float2(t * 0.6, 0)) - 0.48) * (0.95 + Bass) - 0.15 * sin(x * 4.0 + t + j);
                d += 0.13 * (Cloud(q * 5.0 + t) - 0.5);
                c += lerp(float3(0.48, 0.16, 1.0), float3(1.0, 0.38, 0.12), j * 0.5) * (Glow(d, 0.012) * 1.3 + Glow(d, 0.0015) * 2.0) * (0.6 + High);
            }
            c *= smoothstep(0.0, 0.18, u.y) * smoothstep(0.0, 0.12, min(u.x, 1.0 - u.x));
            c = 1.0 - exp(-c * 1.6);
            // the upper half thins away to nothing at the top edge
            c *= smoothstep(0.0, 0.58, 1.0 - u.y) * Fade;
            return float4(c, max(c.r, max(c.g, c.b)));
        }
        """;
}
