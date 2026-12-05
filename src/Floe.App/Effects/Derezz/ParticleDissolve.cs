using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Effects.Derezz;

/// <summary>
/// The dock comes apart into a river of sharp points: a front sweeps the bar from left to right, every pixel it
/// passes lets go and streams off to the right as a rippling ribbon that spreads into spray and fades. Each point's
/// path is closed-form in time, so the same field plays backwards to put the dock together again.
/// Works in the snapshot's own pixels; the layer is drawn at that resolution, one dot per point, no blur.
/// </summary>
internal sealed class ParticleDissolve
{
    // tuned on a 1.5x screen: distances scale with the snapshot's pixels per dock unit
    private const double TunedScale = 1.5;
    private const double Sweep = 1.0;
    private const double MaxJitter = .18;
    private const double MaxLife = 1.15;

    public const double SweepDuration = Sweep;
    public const double WakeStart = SweepDuration + 0.15;

    private readonly int _count;
    private readonly float[] _homeX, _homeY, _sampleX, _sampleY, _release, _speed, _gain, _life, _sprayX, _sprayY, _band, _lift;
    private readonly int[] _hot;
    private readonly bool[] _star;
    private readonly int _step;
    private readonly double _k;

    public ParticleDissolve(BitmapSource snapshot, Rect capsule, int seed = 7)
    {
        Capsule = capsule;
        int sw = snapshot.PixelWidth, sh = snapshot.PixelHeight;
        Scale = sw / Math.Max(1, capsule.Width);
        _k = Scale / TunedScale;
        var pixels = new uint[sw * sh];
        var source = snapshot.Format == PixelFormats.Pbgra32 ? snapshot : new FormatConvertedBitmap(snapshot, PixelFormats.Pbgra32, null, 0);
        source.CopyPixels(pixels, sw * 4, 0);

        // one point per step x step block, coarser on big screens so the count stays near 45k
        _step = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(sw * (double)sh / 45000)));
        var rng = new Random(seed);

        // the bar's own bright colour: what its dark parts glow as once they let go
        double ar = 0, ag = 0, ab = 0, an = 0;
        foreach (var p in pixels)
        {
            int a = (int)(p >> 24);
            if (a < 128) continue;
            int r = (int)((p >> 16) & 255), g = (int)((p >> 8) & 255), b = (int)(p & 255);
            double lum = (.3 * r) + (.59 * g) + (.11 * b);
            if (lum < 90) continue;
            double w = lum * lum;
            ar += r * w; ag += g * w; ab += b * w; an += w;
        }

        if (an <= 0) { ar = 0x02; ag = 0xD7; ab = 0xF2; an = 1; }
        ar /= an; ag /= an; ab /= an;
        bool rohan = Floe.App.Services.GlassSettings.Rohan;
        bool gondor = Floe.App.Services.GlassSettings.Gondor;
        bool mordor = Floe.App.Services.GlassSettings.Mordor;
        bool dwarves = Floe.App.Services.GlassSettings.Dwarves;
        if (rohan) { ar = 232; ag = 184; ab = 75; }
        else if (gondor) { ar = 220; ag = 230; ab = 245; }
        else if (mordor) { ar = 255; ag = 96; ab = 28; }
        else if (dwarves) { ar = 135; ag = 228; ab = 255; }

        var list = new List<int>();
        for (int y = 0; y < sh; y += _step)
        {
            for (int x = 0; x < sw; x += _step)
            {
                uint p = pixels[(y * sw) + x];
                if ((p >> 24) < 96) continue;
                list.Add((y * sw) + x);
            }
        }

        _count = list.Count;
        _homeX = new float[_count]; _homeY = new float[_count]; _sampleX = new float[_count]; _sampleY = new float[_count];
        _release = new float[_count]; _speed = new float[_count]; _gain = new float[_count]; _life = new float[_count];
        _sprayX = new float[_count]; _sprayY = new float[_count]; _band = new float[_count]; _lift = new float[_count];
        _hot = new int[_count]; _star = new bool[_count];

        double left = capsule.Left * Scale, top = capsule.Top * Scale;
        int kept = 0;
        foreach (int index in list)
        {
            int x = index % sw, y = index / sw;
            uint p = pixels[index];
            int a = (int)(p >> 24);
            double alpha0 = a / 255.0;
            // premultiplied: back to straight colour
            double r = ((p >> 16) & 255) * 255.0 / a, g = ((p >> 8) & 255) * 255.0 / a, b = (p & 255) * 255.0 / a;
            double lum = (.3 * r) + (.59 * g) + (.11 * b);
            bool dark = lum < 64;
            if (dark && rng.NextDouble() < .55) continue;

            double u = x / (double)sw, v = y / (double)sh;
            double xd = x / _k, yd = y / _k;
            int i = kept++;
            _homeX[i] = (float)(left + x);
            _homeY[i] = (float)(top + y);
            _sampleX[i] = (float)xd;
            _sampleY[i] = (float)yd;
            double jitter = rng.NextDouble();
            _release[i] = (float)((Sweep * u) + (jitter * jitter * MaxJitter) + ((1 - v) * .06));
            _speed[i] = (float)(28 + (34 * ((Coherent(xd, yd, .006, .02, .4, .0021) * .5) + .5)) + (rng.NextDouble() * 16));
            _gain[i] = (float)(18 + (24 * rng.NextDouble()));
            _life[i] = (float)(.55 + (.60 * rng.NextDouble()));
            _sprayX[i] = (float)Gauss(rng);
            _sprayY[i] = (float)Gauss(rng);
            _band[i] = (float)((Math.Sin((yd * .21) + (xd * .004)) * .5) + .5);
            _lift[i] = (float)(24 + (18 * (1 - v)));
            _star[i] = rng.NextDouble() < .008;

            double hr, hg, hb;
            if (dark) { hr = ar * .45; hg = ag * .45; hb = ab * .45; }
            else if (rohan) { hr = Math.Min(255, (r * .85) + 52); hg = Math.Min(255, (g * .82) + 40); hb = Math.Min(255, (b * .70) + 18); }
            else if (gondor) { hr = Math.Min(255, (r * .84) + 42); hg = Math.Min(255, (g * .86) + 46); hb = Math.Min(255, (b * .92) + 54); }
            else if (mordor) { hr = Math.Min(255, (r * .80) + 64); hg = Math.Min(255, (g * .58) + 22); hb = Math.Min(255, (b * .38) + 8); }
            else if (dwarves) { hr = Math.Min(255, (r * .78) + 34); hg = Math.Min(255, (g * .88) + 52); hb = Math.Min(255, (b * .95) + 68); }
            else { hr = Math.Min(255, (r * 1.05) + 24); hg = Math.Min(255, (g * 1.05) + 24); hb = Math.Min(255, (b * 1.05) + 24); }
            hr *= alpha0; hg *= alpha0; hb *= alpha0;
            _hot[i] = ((int)hr << 16) | ((int)hg << 8) | (int)hb;
        }

        _count = kept;
    }

    /// <summary>Snapshot pixels per dock unit: the layer is drawn at this resolution.</summary>
    public double Scale { get; }

    public Rect Capsule { get; }

    public int Count => _count;

    /// <summary>Seconds until the last point has faded, at speed 1.</summary>
    public static double Duration => Sweep + MaxJitter + .06 + MaxLife;

    /// <summary>Where the front stands, in dock units: the live dock shows only to its right.</summary>
    public double FrontX(double t) => Capsule.Left + (Math.Clamp(t / Sweep, 0, 1) * Capsule.Width);

    /// <summary>Draws the points at time t into a Pbgra32 buffer of the layer; returns the touched rows' bounds.</summary>
    public Int32Rect Render(uint[] buffer, int width, int height, double t)
    {
        int minX = width, minY = height, maxX = -1, maxY = -1;
        double k = _k;
        double fadeTop = 22 * k, fadeBottom = 14 * k;
        for (int i = 0; i < _count; i++)
        {
            double a = t - _release[i];
            if (a <= 0) continue;

            double life = _life[i];
            if (a >= life) continue;
            double band = _band[i];
            double d = ((_speed[i] * (.65 + (.7 * band))) * a) + (.5 * _gain[i] * a * a);
            double px = _homeX[i] + (d * k);
            double lift = _lift[i] * (1 - Math.Exp(-a * 2.0));
            double amp = 9 * (1 - Math.Exp(-a * 1.8));
            double py = _homeY[i] + (k * (-lift + (amp * Math.Sin((px / k * .009) - (t * 2.6) + (_sampleY[i] * .035) + (band * 1.2)))));
            double spray = Math.Pow(a, 1.4) * 14 * k;
            px += _sprayX[i] * spray;
            py += _sprayY[i] * spray * .6;

            // soft mist fade-in and organic fade-out along the ribbon crests
            double fadeIn = Math.Clamp(a / .14, 0, 1);
            double fadeOut = Math.Pow(1 - (a / life), 1.6);
            double crest = band * band * band;
            crest *= crest;
            double alpha = fadeIn * fadeOut * (.65 + (.55 * crest));
            alpha *= Math.Clamp(py / fadeTop, 0, 1) * Math.Clamp((height - py) / fadeBottom, 0, 1);
            if (alpha <= .015) continue;

            int ix = (int)Math.Round(px), iy = (int)Math.Round(py);
            if (ix < 1 || iy < 1 || ix >= width - 1 || iy >= height - 1) continue;
            int hot = _hot[i];
            int r = (int)(((hot >> 16) & 255) * alpha), g = (int)(((hot >> 8) & 255) * alpha), b = (int)((hot & 255) * alpha);
            Add(buffer, (iy * width) + ix, r, g, b);
            if (_star[i])
            {
                int r2 = r * 4 / 10, g2 = g * 4 / 10, b2 = b * 4 / 10;
                Add(buffer, (iy * width) + ix - 1, r2, g2, b2);
                Add(buffer, (iy * width) + ix + 1, r2, g2, b2);
                Add(buffer, ((iy - 1) * width) + ix, r2, g2, b2);
                Add(buffer, ((iy + 1) * width) + ix, r2, g2, b2);
            }

            Grow(ix - 1, iy - 1, ix + 2, iy + 2);
        }

        return maxX < 0 ? Int32Rect.Empty : new Int32Rect(minX, minY, maxX - minX, maxY - minY);

        void Grow(int x0, int y0, int x1, int y1)
        {
            if (x0 < minX) minX = x0;
            if (y0 < minY) minY = y0;
            if (x1 > maxX) maxX = x1;
            if (y1 > maxY) maxY = y1;
        }
    }

    // additive light: the channels add up and saturate, alpha follows the brightest so it reads as glow on a clear window
    private static void Add(uint[] buffer, int at, int r, int g, int b)
    {
        uint p = buffer[at];
        int nr = Math.Min(255, (int)((p >> 16) & 255) + r);
        int ng = Math.Min(255, (int)((p >> 8) & 255) + g);
        int nb = Math.Min(255, (int)(p & 255) + b);
        int na = Math.Max((int)(p >> 24), Math.Max(nr, Math.Max(ng, nb)));
        buffer[at] = ((uint)na << 24) | ((uint)nr << 16) | ((uint)ng << 8) | (uint)nb;
    }

    private static double Coherent(double x, double y, double a, double b, double c, double d) =>
        Math.Sin((x * a) + (y * b) + c) * Math.Cos((x * d) - (c * 1.7));

    private static double Gauss(Random rng)
    {
        double u1 = 1 - rng.NextDouble(), u2 = rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
