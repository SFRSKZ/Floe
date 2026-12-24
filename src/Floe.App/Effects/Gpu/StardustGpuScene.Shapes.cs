using Floe.App.Services;

namespace Floe.App.Effects.Gpu;

/// <summary>What the dust's grains make, beyond the wave: each shape keeps the trails, the glow and the aurora.</summary>
public enum DustShape
{
    Wave,
    // fireflies that drift apart and slowly fall into step with the beat
    Fireflies,
    // a magnetic liquid at the bottom, raising a spike field from the spectrum
    Ferro,
}

public sealed partial class StardustGpuScene
{
    /// <summary>What the grains draw; anything but <see cref="DustShape.Wave"/> runs without the free dust.</summary>
    public DustShape Shape { get; init; }

    private bool Shaped => Shape != DustShape.Wave;

    // per grain, for the shapes: two fixed random numbers, and for the fireflies an anchor, a phase and its pace
    private float[] _gu = Array.Empty<float>(), _gv = Array.Empty<float>();
    private float[] _theta = Array.Empty<float>(), _omega = Array.Empty<float>(), _flash = Array.Empty<float>();

    private int ShapeCount(PerformanceLevel performance)
    {
        float lite = performance == PerformanceLevel.Lite ? .5f : 1;
        return Shape switch
        {
            // one for every 8 DIP or so, so a wide screen is as alive as a narrow one
            DustShape.Fireflies => (int)(Math.Clamp(_width / 8, 90, 340) * lite),
            // the liquid is a surface the composite shades; only the springs under it live here
            _ => 60,
        };
    }

    private void ShapeInit(int n)
    {
        _gu = new float[n];
        _gv = new float[n];
        _theta = new float[n];
        _omega = new float[n];
        _flash = new float[n];
        for (int i = 0; i < n; i++)
        {
            _gu[i] = (float)_random.NextDouble();
            _gv[i] = (float)_random.NextDouble();
            _theta[i] = (float)(_random.NextDouble() * Math.PI * 2);
            _omega[i] = (float)(1 + (Gaussian() * .07));
            _wx[i] = _gu[i] * _width;
            _wy[i] = Shape == DustShape.Ferro ? _height - 2 : 3 + (_gv[i] * (_height - 6));
        }

        if (Shape == DustShape.Ferro) PlaceSpikes();
    }

    private void MoveShape(float dt)
    {
        switch (Shape)
        {
            case DustShape.Fireflies: MoveFireflies(dt); break;
            case DustShape.Ferro: MoveFerro(dt); break;
        }
    }

    private void ShapeKick(float kick)
    {
        switch (Shape)
        {
            case DustShape.Fireflies:
                Beat(kick);
                break;
            case DustShape.Ferro:
                for (int k = 0; k < _spikes; k++) _spikeV[k] += kick * _height * (2.5f + (4 * (float)_random.NextDouble())) * _spikeGain[k];
                break;
        }
    }

    // trails and how much aurora shows behind each shape
    private float ShapeDecayTau => Shape switch { DustShape.Fireflies => .08f, _ => .12f };

    private float ShapeAura => Shape switch { DustShape.Fireflies => .5f, DustShape.Ferro => .5f, _ => 1 };

    // ---- fireflies --------------------------------------------------------------------------------

    private double _beatPeriod = 1, _lastBeat = -10, _irregular = 1, _coupling = .1;

    private void Beat(float kick)
    {
        double interval = _time - _lastBeat;
        _lastBeat = _time;
        if (interval > .28 && interval < 2.2)
        {
            // a steady beat lowers the irregularity, a stumbling one raises it
            double miss = Math.Abs(interval - _beatPeriod) / _beatPeriod;
            _irregular += (Math.Min(1, miss * 3) - _irregular) * .25;
            _beatPeriod += (interval - _beatPeriod) * .3;
        }

        // the beat nudges every phase towards a flash, harder the more they already agree
        float pull = (float)(.08 + (.3 * _coupling / 1.6)) * kick;
        for (int i = 0; i < _waveCount; i++) _theta[i] -= pull * MathF.Sin(_theta[i]);
    }

    private void MoveFireflies(float dt)
    {
        int n = _waveCount;
        // the swarm couples while the beat is steady and the music plays; silence lets it drift apart
        bool steady = _time - _lastBeat < 2.5;
        double target = steady ? 1.6 * (1 - _irregular) * Math.Min(1, _level * 4) : .05;
        _coupling += (target - _coupling) * (1 - Math.Exp(-dt / 6));
        float k = (float)_coupling;
        float baseOmega = (float)(2 * Math.PI / Math.Clamp(_beatPeriod, .35, 2));
        float t = (float)_time;
        const float reach = 1f / (2 * 110 * 110);

        for (int i = 0; i < n; i++)
        {
            // neighbours pull each other's phases: sync spreads as waves through the swarm
            float sum = 0, weight = 0, xi = _wx[i], yi = _wy[i], ti = _theta[i];
            for (int j = 0; j < n; j++)
            {
                float dx = _wx[j] - xi;
                if (dx > 330 || dx < -330) continue;
                float dy = _wy[j] - yi;
                float w = MathF.Exp(-((dx * dx) + (dy * dy)) * reach);
                sum += w * MathF.Sin(_theta[j] - ti);
                weight += w;
            }

            float next = ti + ((baseOmega * _omega[i]) + (k * sum / MathF.Max(weight, 1e-3f))) * dt;
            if (next >= MathF.PI * 2)
            {
                next -= MathF.PI * 2;
                _flash[i] = 1;
            }

            _theta[i] = next;
        }

        float decay = MathF.Exp(-dt / .38f);
        for (int i = 0; i < n; i++)
        {
            _flash[i] *= decay;
            // a lazy wander round a drifting anchor, and a little hop as it lights
            float ax = _gu[i] * _width + (MathF.Sin((t * .05f) + (_gv[i] * 40)) * 60);
            float ay = (.2f + (.65f * _gv[i])) * _height + (MathF.Sin((t * .19f) + (_gu[i] * 30)) * _height * .18f);
            _wvx[i] += (((ax - _wx[i]) * .2f) + (MathF.Sin((t * .6f) + (i * 1.7f)) * 6) - (_wvx[i] * 2.5f)) * dt;
            _wvy[i] += (((ay - _wy[i]) * .3f) + (MathF.Cos((t * .8f) + (i * 2.3f)) * 4) - (_flash[i] * 14) - (_wvy[i] * 2.5f)) * dt;
            _wx[i] += _wvx[i] * dt;
            _wy[i] = Math.Clamp(_wy[i] + (_wvy[i] * dt), 4, _height - 4);
        }
    }

    // ---- ferrofluid -------------------------------------------------------------------------------

    private int _spikes;
    private float[] _spikeX = Array.Empty<float>(), _spikeR = Array.Empty<float>(), _spikeGain = Array.Empty<float>();
    private float[] _spikeH = Array.Empty<float>(), _spikeV = Array.Empty<float>();
    private float[] _surface = Array.Empty<float>();
    private double _sheen;

    private void PlaceSpikes()
    {
        // a loose lattice: a spike every ~34 DIP, nudged, of varied girth and strength
        var xs = new List<float>();
        for (float x = 10; x < _width - 6; x += 24 + (float)(_random.NextDouble() * 20)) xs.Add(x);
        _spikes = xs.Count;
        _spikeX = xs.ToArray();
        _spikeR = new float[_spikes];
        _spikeGain = new float[_spikes];
        _spikeH = new float[_spikes];
        _spikeV = new float[_spikes];
        for (int k = 0; k < _spikes; k++)
        {
            _spikeR[k] = 17 + (float)(_random.NextDouble() * 13);
            _spikeGain[k] = .55f + (float)(_random.NextDouble() * .6);
        }

        _surface = new float[(int)_width + 2];
    }

    private void MoveFerro(float dt)
    {
        if (_surface.Length != (int)_width + 2) PlaceSpikes();
        float height = _height, level = (float)_level;
        _sheen += dt * (.12 + (.5 * level));
        for (int k = 0; k < _spikes; k++)
        {
            // each spike listens to the band under it, laid out from the middle outwards like the aurora
            float xn = MathF.Abs((_spikeX[k] / _width) - .5f) * 2;
            float at = xn * (Bands - 1);
            int b0 = Math.Min(Bands - 2, (int)at);
            float band = _band[b0] + ((_band[b0 + 1] - _band[b0]) * (at - b0));
            float target = (.05f + (1.15f * MathF.Pow(band, .6f) * (.45f + (.55f * level)) * _spikeGain[k])) * height * .95f;
            // underdamped: a spike overshoots and wobbles like a liquid
            _spikeV[k] += ((240 * (target - _spikeH[k])) - (11 * _spikeV[k])) * dt;
            _spikeH[k] = Math.Clamp(_spikeH[k] + (_spikeV[k] * dt), 0, height * .86f);

            // a spike shot up hard throws a spark from its tip
            if (_spikeV[k] > height * 5 && _count < 500 && _random.NextDouble() < .35)
            {
                float xs = _spikeX[k] / _width;
                Spawn(_spikeX[k], height - 6 - _spikeH[k], Gaussian() * 18, -(30 + (40 * _random.NextDouble())),
                    .8 + (.6 * _random.NextDouble()), .9, .15, Hue(MathF.Abs(xs - .5f) * 2));
            }
        }

        // the surface: a shallow pool with sharp cones on it
        float floor = 7 + (4 * level);
        for (int x = 0; x < _surface.Length; x++) _surface[x] = floor;
        for (int k = 0; k < _spikes; k++)
        {
            float r = _spikeR[k] * (1 + (_spikeH[k] / height * .5f));
            int from = Math.Max(0, (int)(_spikeX[k] - r)), to = Math.Min(_surface.Length - 1, (int)(_spikeX[k] + r) + 1);
            for (int x = from; x <= to; x++)
            {
                float d = 1 - (MathF.Abs(x - _spikeX[k]) / r);
                if (d <= 0) continue;
                float h = floor + (_spikeH[k] * MathF.Pow(d, 2.5f));
                // neighbours run together at the foot as a liquid does, instead of meeting in a crease
                float a = _surface[x] - floor, b = h - floor;
                _surface[x] = floor + MathF.Sqrt((a * a) + (b * b));
            }
        }
    }

    // What the composite needs to know of the shape, in its spare constant: 0 nothing, 1..2 the liquid and where its
    // lamp stands, below 0 the meadow's clock
    private float ShapeMark => Shape switch
    {
        DustShape.Ferro => 1 + (float)(_sheen % 1.4 / 1.4),
        DustShape.Fireflies => -1 - (float)(_time % 600),
        _ => 0,
    };

    // the height of the liquid at a pixel column, in pixels
    private float SurfaceAt(int pixel)
    {
        if (_surface.Length < 2) return 0;
        float x = Math.Clamp(pixel / _ppd, 0, _surface.Length - 1.001f);
        int c = (int)x;
        return (_surface[c] + ((_surface[c + 1] - _surface[c]) * (x - c))) * _ppd;
    }

    // ---- drawing ----------------------------------------------------------------------------------

    private int ShapeInstances(int n, float fade)
    {
        float ppd = _ppd, t = (float)_time, level = (float)_level;
        float trail = Math.Min(1, fade * 1.5f);
        switch (Shape)
        {
            case DustShape.Fireflies:
            {
                for (int i = 0; i < _waveCount; i++)
                {
                    float flash = _flash[i];
                    // near ones are larger and brighter, most are far off in the dark
                    float near = _gu[i] * 7.31f % 1;
                    int s = near > .86f ? 2 : near > .55f ? 1 : 0;
                    float glow = (.30f + (1.25f * flash)) * (.5f + (.6f * near)) * trail;
                    int hue = (int)(_gu[i] * (PaletteSize - 1));
                    // the insect's own light, amber to lime, with a breath of the chosen colours
                    float lime = _gv[i];
                    float r = (1f - (.42f * lime)) * .8f + (_palR[hue] * .2f), g = (.72f + (.24f * lime)) * .8f + (_palG[hue] * .2f), bl = .14f * .8f + (_palB[hue] * .2f);
                    float hot = flash * flash * .28f;
                    _instanceCount = n;
                    n = Add(_wx[i] * ppd, _wy[i] * ppd, s, (r + hot) * glow * _norm[s], (g + hot) * glow * _norm[s], (bl + (hot * .7f)) * glow * _norm[s]);
                    float halo = (.08f + (.60f * flash)) * (.4f + (.6f * near)) * trail;
                    int wide = Math.Min(Sigmas.Length - 1, s + 2);
                    _instanceCount = n;
                    n = Add(_wx[i] * ppd, _wy[i] * ppd, wide, r * halo * _norm[wide], g * halo * _norm[wide], bl * halo * _norm[wide]);
                }
                break;
            }
        }

        return n;
    }
}
