using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Drifting cumulus along the strip: a short volumetric march through soft ellipsoid masses eroded by tiled 3D noise,
/// lit from behind by a low sun. Each mass swells with its own frequency band; a beat lights one of them from inside.
/// The noise flows through the masses, so they billow instead of sliding. Original code; the technique (Beer-Lambert
/// march, forward scattering, eroded density) is the standard one.
/// </summary>
public sealed class CloudGpuScene : FeedbackGpuScene
{
    private const int ConstantFloats = 40;
    private const int Noise3D = 64;

    private float _clock, _wind, _surge, _flashX = 0.5f;
    private float _dockLeft, _dockRight;
    private readonly float[] _swell = new float[24];
    private readonly Random _random = new(7);

    private ID3D11Texture3D? _noise;
    private ID3D11ShaderResourceView? _noiseView;

    public CloudGpuScene() : base(ConstantFloats, Shared + FeedbackPs, Shared + ShowPs)
    {
    }

    protected override ID3D11ShaderResourceView? Extra => _noiseView;

    public override void Initialize(ID3D11Device device)
    {
        base.Initialize(device);
        BuildNoise(device);
    }

    public override void ReleaseDevice()
    {
        _noiseView?.Dispose(); _noiseView = null;
        _noise?.Dispose(); _noise = null;
        base.ReleaseDevice();
    }

    protected override void Advance(GpuFrame frame)
    {
        _clock += frame.Dt;
        _wind += frame.Dt * (0.05f + (0.16f * frame.Audio.Level));
        float glide = _dockRight <= 0 ? 1 : 1 - MathF.Exp(-frame.Dt * 10);
        _dockLeft += (frame.DockLeft - _dockLeft) * glide;
        _dockRight += (frame.DockRight - _dockRight) * glide;

        var bands = frame.Audio.Bands;
        for (int i = 0; i < _swell.Length; i++)
        {
            float to = Math.Clamp(bands[i * bands.Length / _swell.Length], 0, 1);
            float rate = to > _swell[i] ? 9 : 2.2f; // rises quickly, sinks like a cloud
            _swell[i] += (to - _swell[i]) * (1 - MathF.Exp(-frame.Dt * rate));
        }

        if (Beat.Hit)
        {
            _surge = Beat.Pulse / 0.75f;
            // outside the dock, so the flash is seen
            float side = _random.NextSingle();
            _flashX = _random.Next(2) == 0 ? side * _dockLeft : _dockRight + (side * (1 - _dockRight));
        }
        else _surge = MathF.Max(0, _surge - (frame.Dt * 2.6f));
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _clock;
        d[5] = _wind;
        d[6] = _surge;
        d[7] = frame.Audio.Level;
        d[8] = _dockLeft;
        d[9] = _dockRight;
        d[10] = _flashX;
        d[11] = frame.Dt;
        d[12] = frame.Audio.Bass;
        d[13] = frame.Audio.Treble;
        d[14] = 0;
        d[15] = 0;
        for (int i = 0; i < _swell.Length; i++) d[16 + i] = _swell[i];
    }

    /// <summary>Red: smooth value noise; green: inverted cell noise (the cauliflower bumps). Both tile.</summary>
    private void BuildNoise(ID3D11Device device)
    {
        const int n = Noise3D, side = n + 1; // the last slice repeats the first: a clamped sampler tiles
        var random = new Random(1234);
        float[] Lattice(int cells)
        {
            var v = new float[cells * cells * cells];
            for (int i = 0; i < v.Length; i++) v[i] = random.NextSingle();
            return v;
        }

        var coarse = Lattice(8);
        var fine = Lattice(16);
        const int cellCount = 8;
        var points = new float[cellCount * cellCount * cellCount * 3];
        for (int i = 0; i < points.Length; i++) points[i] = random.NextSingle();

        static float Value(float[] v, int cells, float x, float y, float z)
        {
            int ix = (int)x, iy = (int)y, iz = (int)z;
            float fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3 - (2 * fx)); fy = fy * fy * (3 - (2 * fy)); fz = fz * fz * (3 - (2 * fz));
            float At(int a, int b, int c) => v[((((c % cells) * cells) + (b % cells)) * cells) + (a % cells)];
            float low = float.Lerp(float.Lerp(At(ix, iy, iz), At(ix + 1, iy, iz), fx), float.Lerp(At(ix, iy + 1, iz), At(ix + 1, iy + 1, iz), fx), fy);
            float high = float.Lerp(float.Lerp(At(ix, iy, iz + 1), At(ix + 1, iy, iz + 1), fx), float.Lerp(At(ix, iy + 1, iz + 1), At(ix + 1, iy + 1, iz + 1), fx), fy);
            return float.Lerp(low, high, fz);
        }

        var data = new byte[side * side * side * 4];
        Parallel.For(0, side, z =>
        {
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float u = (x % n) / (float)n, v = (y % n) / (float)n, w = (z % n) / (float)n;
                float value = (Value(coarse, 8, u * 8, v * 8, w * 8) * 0.67f) + (Value(fine, 16, u * 16, v * 16, w * 16) * 0.33f);
                float px = u * cellCount, py = v * cellCount, pz = w * cellCount;
                float nearest = 9;
                for (int c = -1; c <= 1; c++)
                for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    int cx = (int)px + a, cy = (int)py + b, cz = (int)pz + c;
                    int at = ((((((cz + cellCount) % cellCount) * cellCount) + ((cy + cellCount) % cellCount)) * cellCount) + ((cx + cellCount) % cellCount)) * 3;
                    float dx = cx + points[at] - px, dy = cy + points[at + 1] - py, dz = cz + points[at + 2] - pz;
                    nearest = MathF.Min(nearest, (dx * dx) + (dy * dy) + (dz * dz));
                }

                int o = ((((z * side) + y) * side) + x) * 4;
                data[o] = (byte)Math.Clamp(value * 255, 0, 255);
                data[o + 1] = (byte)Math.Clamp((1 - MathF.Sqrt(nearest)) * 255, 0, 255);
                data[o + 3] = 255;
            }
        });

        var description = new Texture3DDescription
        {
            Width = side, Height = side, Depth = side, MipLevels = 1, Format = Format.R8G8B8A8_UNorm,
            Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource,
        };
        var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            _noise = device.CreateTexture3D(description, new[] { new SubresourceData(pinned.AddrOfPinnedObject(), side * 4, side * side * 4) });
        }
        finally
        {
            pinned.Free();
        }

        _noiseView = device.CreateShaderResourceView(_noise);
    }

    private const string Shared = """
        cbuffer Clouds : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Time;
            float Wind;
            float Surge;
            float Level;
            float DockLeft;
            float DockRight;
            float FlashX;
            float Dt;
            float Bass;
            float Treble;
            float2 Pad;
            float4 Bands[6];
        };

        """ + ShaderHelpers;

    private const string FeedbackPs = """
        Texture3D Puff : register(t1);

        float2 Sample3(float3 p)
        {
            return Puff.SampleLevel(Linear, frac(p) * (64.0 / 65.0) + (0.5 / 65.0), 0).rg;
        }

        // the masses: one soft ellipsoid a cell, in strip heights; its own band lifts and fattens it
        float Mass(float3 p)
        {
            const float cell = 1.15;
            float x = p.x - Wind * 2.0;
            float first = floor(x / cell);
            float best = 9.0;
            for (int k = -1; k <= 1; k++)
            {
                float i = first + k;
                float a = Hash(float2(i, 3.1)), b = Hash(float2(i, 7.7)), c = Hash(float2(i, 11.3));
                float cx = (i + 0.2 + 0.6 * a) * cell;
                float screen = (cx + Wind * 2.0) / (Size.x / Size.y);
                // bass in the middle of the strip, treble at its ends
                float band = Band(saturate(abs(screen - 0.5) * 2.0));
                float r = 0.24 + 0.22 * b + 0.26 * band;
                float3 centre = float3(cx, 0.02 + 0.16 * c + 0.22 * band + 0.03 * sin(Time * (0.5 + a) + 6.0 * b), (c - 0.5) * 0.3);
                float3 q = float3(x, p.y, p.z) - centre;
                q.x *= 0.68; // wider than tall
                float d = length(q) - r;
                float h = saturate(0.5 + 0.5 * (best - d) / 0.22);
                best = lerp(best, d, h) - 0.22 * h * (1.0 - h);
            }
            return best;
        }

        float Density(float3 p, bool detail)
        {
            float d = Mass(p);
            if (d > 0.3) return 0;
            float3 q = p * float3(1.0, 1.0, 1.0) - float3(Wind * 2.0, 0, 0);
            // the noise rolls upwards and sideways through the mass: billowing, not sliding
            float3 flow = float3(Time * 0.022, -Time * 0.035, Time * 0.017);
            float2 big = Sample3(q * 0.34 + flow);
            float carve = (big.g - 0.55) * 0.48 + (big.r - 0.5) * 0.30;
            if (detail)
            {
                float2 mid = Sample3(q * 0.93 + flow * 1.9 + big.r * 0.12);
                float2 small = Sample3(q * 2.4 + flow * 3.1);
                carve += (mid.g - 0.55) * 0.24 + (small.g - 0.55) * (0.09 + 0.06 * Treble);
            }
            return saturate((carve - d) * 7.0);
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float3 ro = float3(position.x / Size.y, 1.0 - uv.y, -0.65);

            const int steps = 26;
            float step = 1.3 / steps;
            float jitter = frac(Hash(position.xy) + Time * 7.31);
            float3 sun = normalize(float3(0.45, 0.75, 0.50));
            float flashX = FlashX * Size.x / Size.y;

            float clear = 1.0;
            float3 colour = 0;
            for (int i = 0; i < steps; i++)
            {
                float3 p = ro + float3(0, 0, (i + jitter) * step);
                float rho = Density(p, true);
                if (rho <= 0.001) continue;

                float shade = Density(p + sun * 0.07, true) * 0.9 + Density(p + sun * 0.19, false) * 1.2 + Density(p + sun * 0.40, false) * 1.4;
                float lit = exp(-shade * 1.25);
                float powder = 1.0 - exp(-rho * 2.2 - shade * 0.8);

                float3 warm = float3(1.00, 0.76, 0.48);
                float3 sky = lerp(float3(0.30, 0.20, 0.42), float3(0.38, 0.52, 0.90), saturate(p.y * 1.5));
                float3 light = warm * (lit * (0.90 + 0.30 * powder) * (1.0 + 0.35 * Level)) + sky * (0.62 + 0.10 * lit);
                // thin edges against the sun glow gold
                light += float3(1.0, 0.72, 0.42) * (lit * (1.0 - rho) * 0.55);

                // a beat: warm light from inside the mass under it
                float3 toFlash = float3((p.x - flashX) * 0.55, p.y - 0.22, p.z);
                light += float3(1.0, 0.46, 0.22) * (Surge * 2.4 * exp(-dot(toFlash, toFlash) * 3.0));

                float a = 1.0 - exp(-rho * step * 17.0);
                colour += light * (a * clear);
                clear *= 1.0 - a;
                if (clear < 0.02) break;
            }

            float4 fresh = float4(colour, 1.0 - clear);
            // the last frame, carried with the wind, takes the grain out of the short march
            float2 carried = uv - float2(Dt * (0.05 + 0.16 * Level) * 2.0 * Size.y / Size.x, 0);
            float4 prev = Last.SampleLevel(Linear, carried, 0);
            float keep = pow(0.001, max(Dt, 0.001) * 1.4);
            return lerp(fresh, prev, keep);
        }
        """;

    private const string ShowPs = """
        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 uv = position.xy / max(Size, 1.0);
            float4 cloud = Last.SampleLevel(Linear, uv, 0);
            float3 rgb = cloud.rgb / (1.0 + cloud.rgb * 0.28) * 1.12;
            float alpha = cloud.a;

            float fade = Fade * smoothstep(0.0, 0.22, uv.y) * smoothstep(0.0, 0.02, uv.x) * smoothstep(1.0, 0.98, uv.x);
            if (DockRight > DockLeft)
            {
                float clearance = max(DockLeft - uv.x, uv.x - DockRight) * Size.x;
                fade *= clearance < 0 ? 0.35 : 1.0 - 0.65 * exp(-clearance / max(1.0, 30.0 * Dip));
            }

            alpha = saturate(alpha * fade);
            return float4(min(rgb * fade, alpha), alpha);
        }
        """;
}
