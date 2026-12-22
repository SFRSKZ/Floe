using System.Runtime.InteropServices;

namespace Floe.Core.Interop;

/// <summary>What the music is doing right now, as <see cref="AudioSpectrum.Read"/> fills it in.</summary>
public sealed class SpectrumFrame
{
    public SpectrumFrame(int bands) => Bands = new float[bands];

    /// <summary>Log-spaced bands from ~30 Hz to ~16 kHz, each 0..1 against its own recent loudest.</summary>
    public float[] Bands { get; }

    /// <summary>Energy of the lows (to 150 Hz), mids (to 2 kHz) and highs, 0..1, each self-normalised.</summary>
    public float Bass { get; set; }
    public float Mid { get; set; }
    public float Treble { get; set; }

    /// <summary>Overall loudness 0..1 against the recent loudest; 0 in silence.</summary>
    public float Level { get; set; }

    /// <summary>Stereo balance, -1 (all left) .. 1 (all right), smoothed.</summary>
    public float Balance { get; set; }

    /// <summary>Onsets since the last read: a kick in the lows, a snare in the mids, a hat in the highs; 0 or its strength 0..1.</summary>
    public float Kick { get; set; }
    public float Snare { get; set; }
    public float Hat { get; set; }

    /// <summary>
    /// The newest <see cref="WaveLength"/> samples as an oscilloscope shows them: mono, starting on a rising zero
    /// crossing so the trace stands still, scaled against its own recent loudest to -1..1; all 0 in silence.
    /// </summary>
    public float[] Wave { get; } = new float[WaveLength];

    public const int WaveLength = 512;

    /// <summary>
    /// The spectrum in fine detail, for a look that draws the sound itself: <see cref="FineRows"/> rows from low to high
    /// (see <see cref="FineHz"/>), 0..1 against the loudest recent row, with single tones standing out of the noise
    /// around them. All 0 in silence, and where only the bands are made up (previews, the idle dream).
    /// </summary>
    public float[] Fine { get; } = new float[FineRows];

    public const int FineRows = 128;

    /// <summary>The frequency a fine row stands for: closer to even steps than the bands, so overtones stack like a ladder.</summary>
    public static float FineHz(float row) => 35 + (11500 * MathF.Pow(Math.Clamp(row / (FineRows - 1), 0, 1), 1.9f));
}

/// <summary>
/// Listens to what the default render endpoint plays (WASAPI loopback) on a background thread and turns the
/// latest samples into a spectrum, three band energies and onsets (spectral flux against its own recent
/// average). Silence, a missing device or any failure reads as an all-zero frame; the capture re-attaches
/// itself when the default device changes.
/// </summary>
public sealed class AudioSpectrum : IDisposable
{
    private const int FftSize = 2048;
    private const int Ring = 32768; // room for the transform's window at 192 kHz, eight times over at 48
    private const float MinHz = 30, MaxHz = 16000;
    private const int FluxHistory = 64; // ~1 s of analyses at 60 a second, ~2 s at 30
    // The music is analysed at most this often, however fast the caller draws: a 180 Hz strip reads three times
    // between two capture packets, and those reads carry nothing new.
    private const int AnalysisRate = 60;
    // no packet for this long is silence; shorter gaps are only the capture thread's own rhythm
    private const double Starved = .12;

    private readonly object _gate = new();
    private readonly float[] _ring = new float[Ring];
    private readonly Thread _thread;
    private volatile bool _disposed;
    private int _write;
    private int _sampleRate = 48000;
    private long _received;

    // analysis state, only touched by Read
    private readonly float[] _re = new float[FftSize];
    private readonly float[] _im = new float[FftSize];
    private readonly float[] _window = new float[FftSize];
    private readonly float[] _magnitude = new float[FftSize / 2];
    private readonly float[] _previous = new float[FftSize / 2];
    // per band, then bass, mid, treble and level: a slow average of the loudness in dB and a decaying peak
    private float[] _average = Array.Empty<float>();
    private float[] _peak = Array.Empty<float>();
    private int _reads;
    private float _lastBass;
    private readonly float[][] _flux = { new float[FluxHistory], new float[FluxHistory], new float[FluxHistory] };
    private readonly double[] _sinceOnset = { 1, 1, 1 };
    private int _fluxAt;
    private long _lastSeen, _lastAnalysed;
    private double _starved, _sinceAnalysis;
    private bool _wasSilent = true;
    // what the last analysis found, handed out again on the reads between two analyses
    private float[] _held = Array.Empty<float>();
    private float _heldBass, _heldMid, _heldTreble, _heldLevel;
    private float[] _bandAt = Array.Empty<float>();
    // where each band starts and ends in the FFT bins, for the rate and band count they were worked out for
    private int[] _bandFrom = Array.Empty<int>(), _bandTo = Array.Empty<int>();
    private int _bandRate;
    private readonly float[] _scope = new float[SpectrumFrame.WaveLength * 2];
    private float _wavePeak;
    private readonly float[] _fine = new float[SpectrumFrame.FineRows];
    private float _finePeak = float.NaN;

    public AudioSpectrum()
        : this(true)
    {
    }

    /// <param name="listen">False leaves the loopback capture off: the samples come from <see cref="Feed"/> (tests, offline previews).</param>
    public AudioSpectrum(bool listen)
    {
        for (int i = 0; i < FftSize; i++) _window[i] = (float)(.5 - (.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1))));
        _thread = new Thread(CaptureLoop) { IsBackground = true, Name = "FloeSpectrum", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        if (listen) _thread.Start();
    }

    /// <summary>Hands mono samples to the analyser as the capture thread would, for a spectrum that does not listen.</summary>
    public void Feed(ReadOnlySpan<float> mono, int sampleRate)
    {
        lock (_gate)
        {
            _sampleRate = sampleRate;
            foreach (float sample in mono)
            {
                _ring[_write] = sample;
                _write = (_write + 1) % Ring;
                _leftEnergy += sample * sample;
                _rightEnergy += sample * sample;
            }

            _received += mono.Length;
        }
    }

    public void Dispose() => _disposed = true;

    /// <summary>
    /// Fills <paramref name="frame"/> with what the music is doing; <paramref name="dt"/> is the time since the last
    /// read. The analysis runs on the samples, not on the reads: a read that finds too little new sound gets the last
    /// levels again (and no onset), so a fast display neither sees silence between two packets nor counts one hit
    /// several times.
    /// </summary>
    public void Read(SpectrumFrame frame, double dt)
    {
        int rate, step;
        long received;
        float left, right;
        bool analyse;
        lock (_gate)
        {
            rate = _sampleRate;
            received = _received;
            left = _leftEnergy;
            right = _rightEnergy;
            _leftEnergy = _rightEnergy = 0;

            // 96 and 192 kHz devices: the same 2048 points over half or a quarter of the time would leave the whole
            // low end in two bins, so the samples are thinned back to ~48 kHz first
            step = Math.Clamp((int)Math.Round(rate / 48000.0), 1, Ring / FftSize / 2);
            analyse = received - _lastAnalysed >= rate / AnalysisRate;
            if (analyse)
            {
                int start = (_write - (FftSize * step) + Ring) % Ring;
                for (int i = 0; i < FftSize; i++)
                {
                    float sum = 0;
                    for (int s = 0; s < step; s++) sum += _ring[(start + (i * step) + s) % Ring];
                    _re[i] = sum / step * _window[i];
                }

                int scopeStart = (_write - _scope.Length + Ring) % Ring;
                for (int i = 0; i < _scope.Length; i++) _scope[i] = _ring[(scopeStart + i) % Ring];
            }
        }

        if (received != _lastSeen)
        {
            _lastSeen = received;
            _starved = 0;
        }
        else
        {
            _starved += dt;
        }

        // loopback sends no packets while nothing plays
        bool silent = _starved > Starved;
        float energy = left + right;
        if (energy > 1e-6f)
        {
            float balance = (right - left) / energy;
            frame.Balance += (balance - frame.Balance) * (float)Math.Min(1, dt * 6);
        }
        else if (silent)
        {
            frame.Balance -= frame.Balance * (float)Math.Min(1, dt * 2);
        }

        var bands = frame.Bands;
        if (_average.Length != bands.Length + 4)
        {
            _average = new float[bands.Length + 4];
            _peak = new float[bands.Length + 4];
            _held = new float[bands.Length];
            Array.Fill(_average, float.NaN);
        }

        _sinceAnalysis += dt;
        frame.Kick = frame.Snare = frame.Hat = 0;
        if (silent)
        {
            if (!_wasSilent)
            {
                _wasSilent = true;
                Array.Clear(_magnitude);
                Array.Clear(_previous);
                Array.Clear(_held);
                _heldBass = _heldMid = _heldTreble = _heldLevel = 0;
                ReadWave(frame.Wave, dt, true);
                Array.Clear(frame.Fine);
                _finePeak = float.NaN;
            }

            _lastAnalysed = received;
            _sinceAnalysis = 0;
        }
        else if (analyse)
        {
            Analyse(frame, rate / (float)step, _sinceAnalysis);
            _lastAnalysed = received;
            _sinceAnalysis = 0;
        }

        // the caller may have reshaped the last frame's levels (AudioCalm does): always hand out the analyser's own
        Array.Copy(_held, bands, bands.Length);
        frame.Bass = _heldBass;
        frame.Mid = _heldMid;
        frame.Treble = _heldTreble;
        frame.Level = _heldLevel;

        // no music: the visualizers play on with a calm made-up spectrum, like a screensaver
        if (Dreams && IdleDream.Active)
        {
            _dream.Fill(frame);
            _dreamt = true;
        }
        else if (_dreamt)
        {
            _dreamt = false;
            if (silent) Array.Clear(frame.Wave);
        }
    }

    /// <summary>Whether this reader plays the <see cref="IdleDream"/> while it is on; off for readers that should stay still without music.</summary>
    public bool Dreams { get; set; } = true;

    private readonly IdleDream _dream = new();
    private bool _dreamt;

    private void Analyse(SpectrumFrame frame, float rate, double dt)
    {
        int bins = FftSize / 2;
        float total = 0;
        Array.Clear(_im);
        Fft(_re, _im);
        for (int k = 1; k < bins; k++)
        {
            float m = MathF.Sqrt((_re[k] * _re[k]) + (_im[k] * _im[k]));
            _magnitude[k] = m;
            total += m;
        }

        float hzPerBin = rate / FftSize;
        var bands = frame.Bands;
        if (_bandFrom.Length != bands.Length || _bandRate != (int)rate)
        {
            _bandFrom = new int[bands.Length];
            _bandTo = new int[bands.Length];
            _bandAt = new float[bands.Length];
            _bandRate = (int)rate;
            for (int b = 0; b < bands.Length; b++)
            {
                float lo = MinHz * MathF.Pow(MaxHz / MinHz, b / (float)bands.Length);
                float hi = MinHz * MathF.Pow(MaxHz / MinHz, (b + 1) / (float)bands.Length);
                _bandFrom[b] = Math.Clamp((int)(lo / hzPerBin), 1, bins - 1);
                _bandTo[b] = Math.Clamp((int)MathF.Ceiling(hi / hzPerBin), _bandFrom[b] + 1, bins);
                // a band narrower than the bins it sits between is read at its own centre, between the two: the
                // lowest bands would otherwise share one bin and move as a block
                _bandAt[b] = (hi - lo) / hzPerBin < 1.5f ? Math.Clamp((lo + hi) / (2 * hzPerBin), 1, bins - 2) : -1;
            }
        }

        // the first sound after a silence has nothing before it to grow from: it is no onset
        bool prime = _wasSilent;
        _wasSilent = false;
        _reads++;
        for (int b = 0; b < bands.Length; b++)
        {
            float sum = 0;
            if (_bandAt[b] >= 0)
            {
                int k = (int)_bandAt[b];
                sum = _magnitude[k] + ((_magnitude[k + 1] - _magnitude[k]) * (_bandAt[b] - k));
            }
            else
            {
                for (int k = _bandFrom[b]; k < _bandTo[b]; k++) sum = Math.Max(sum, _magnitude[k]);
            }

            _held[b] = Normalise(b, 20 * MathF.Log10(sum + 1e-6f), dt, false);
        }

        int n = bands.Length;
        _heldBass = Normalise(n, Group(30, 150, hzPerBin), dt, false);
        _heldMid = Normalise(n + 1, Group(150, 2000, hzPerBin), dt, false);
        _heldTreble = Normalise(n + 2, Group(2000, 16000, hzPerBin), dt, false);
        _heldLevel = Normalise(n + 3, 20 * MathF.Log10((total / bins) + 1e-6f), dt, false);

        frame.Kick = Onset(0, 30, 150, hzPerBin, dt, .14, prime);
        // a kick also shows as the lows leaping up from where they stood a moment ago (about two frames at 60)
        float jump = _heldBass - _lastBass;
        _lastBass += (_heldBass - _lastBass) * (float)(1 - Math.Exp(-dt / .03));
        if (!prime && frame.Kick == 0 && jump > .3f && _heldBass > .6f && _sinceOnset[0] >= .14)
        {
            _sinceOnset[0] = 0;
            frame.Kick = Math.Clamp(jump * 1.5f, .3f, 1);
        }

        frame.Snare = Onset(1, 150, 2500, hzPerBin, dt, .12, prime);
        frame.Hat = Onset(2, 6000, 16000, hzPerBin, dt, .07, prime);
        ReadWave(frame.Wave, dt, false);
        ReadFine(frame.Fine, hzPerBin, dt);
        _fluxAt = (_fluxAt + 1) % FluxHistory;
        Array.Copy(_magnitude, _previous, bins);
    }

    // The transform's own bins laid on the fine rows, in dB under the loudest recent row; music falls off towards the
    // highs, so they are lifted, and each row is pushed away from its neighbourhood, which draws a tone as a line.
    private void ReadFine(float[] fine, float hzPerBin, double dt)
    {
        const float range = 46, tilt = 3.6f;
        int rows = fine.Length, bins = FftSize / 2;
        float top = float.MinValue;
        for (int r = 0; r < rows; r++)
        {
            float hz = SpectrumFrame.FineHz(r);
            float lo = SpectrumFrame.FineHz(r - .5f) / hzPerBin, hi = SpectrumFrame.FineHz(r + .5f) / hzPerBin;
            float m = 0;
            if (hi - lo < 1.5f)
            {
                float at = Math.Clamp(hz / hzPerBin, 1, bins - 2);
                int k = (int)at;
                m = _magnitude[k] + ((_magnitude[k + 1] - _magnitude[k]) * (at - k));
            }
            else
            {
                for (int k = Math.Clamp((int)lo, 1, bins - 1); k < Math.Clamp((int)hi + 1, 2, bins); k++) m = Math.Max(m, _magnitude[k]);
            }

            _fine[r] = (20 * MathF.Log10(m + 1e-6f)) + (tilt * MathF.Log2(Math.Max(hz, 80) / 1000));
            top = Math.Max(top, _fine[r]);
        }

        // quick up, slow down, and never so low that a whisper of noise fills the picture
        _finePeak = float.IsNaN(_finePeak) ? top : Math.Max(top, _finePeak - (float)(5 * dt));
        float floor = Math.Max(_finePeak, -6) - range;
        for (int r = 0; r < rows; r++)
        {
            float around = 0;
            int n = 0;
            for (int o = -6; o <= 6; o++)
            {
                if (r + o < 0 || r + o >= rows) continue;
                around += _fine[r + o];
                n++;
            }

            around /= n;
            fine[r] = Math.Clamp((_fine[r] - floor + ((_fine[r] - around) * .9f)) / range, 0, 1);
        }
    }

    // The newest half of the scope buffer, from the last rising zero crossing that still leaves a full trace.
    private void ReadWave(float[] wave, double dt, bool silent)
    {
        int n = wave.Length;
        if (silent)
        {
            Array.Clear(wave);
            _wavePeak = 0;
            return;
        }

        int from = n;
        for (int i = n; i > 0; i--)
        {
            if (_scope[i - 1] < 0 && _scope[i] >= 0)
            {
                from = i;
                break;
            }
        }

        float peak = 0;
        for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(_scope[from + i]));
        // quick to rise, slow to fall, so quiet passages still show a trace without loud ones clipping long
        _wavePeak = Math.Max(peak, _wavePeak * (float)Math.Exp(-dt * 1.2));
        float gain = 1 / Math.Max(_wavePeak, .02f);
        for (int i = 0; i < n; i++) wave[i] = Math.Clamp(_scope[from + i] * gain, -1, 1);
    }

    private float Group(float loHz, float hiHz, float hzPerBin)
    {
        int k0 = Math.Max(1, (int)(loHz / hzPerBin)), k1 = Math.Min(FftSize / 2, (int)(hiHz / hzPerBin) + 1);
        float sum = 0;
        for (int k = k0; k < k1; k++) sum += _magnitude[k];
        return 20 * MathF.Log10((sum / Math.Max(1, k1 - k0)) + 1e-6f);
    }

    // Loudness the way it is heard, in dB, against what this band has done lately: its average sits low,
    // its recent peak at the top, so mastered-loud music still moves instead of pinning at full.
    private float Normalise(int i, float db, double dt, bool silent)
    {
        if (silent || db < -90) return 0;
        if (float.IsNaN(_average[i]))
        {
            // the first sound sets where this band sits
            _average[i] = db;
            _peak[i] = db + 6;
        }

        _average[i] += (db - _average[i]) * (float)(1 - Math.Exp(-dt / 2.5));
        // the peak sinks back towards the average at 8 dB a second
        _peak[i] = Math.Max(db, Math.Max(_average[i], _peak[i] - (float)(8 * dt)));
        float floor = _average[i] - 6;
        return Math.Clamp((db - floor) / Math.Max(10, _peak[i] - floor), 0, 1);
    }

    // Spectral flux: how much the band grew since the last read, against its own recent average and spread.
    private float Onset(int g, float loHz, float hiHz, float hzPerBin, double dt, double refractory, bool prime)
    {
        int k0 = Math.Max(1, (int)(loHz / hzPerBin)), k1 = Math.Min(FftSize / 2, (int)(hiHz / hzPerBin) + 1);
        float flux = 0, energy = 0;
        for (int k = k0; k < k1; k++)
        {
            float d = _magnitude[k] - _previous[k];
            if (d > 0) flux += d;
            energy += _magnitude[k];
        }

        flux /= energy + 1e-3f;
        var history = _flux[g];
        float mean = 0, spread = 0;
        for (int i = 0; i < FluxHistory; i++) mean += history[i];
        mean /= FluxHistory;
        for (int i = 0; i < FluxHistory; i++) spread += (history[i] - mean) * (history[i] - mean);
        spread = MathF.Sqrt(spread / FluxHistory);
        history[_fluxAt] = flux;
        _sinceOnset[g] += dt;
        float threshold = mean + (1.6f * spread) + .02f;
        if (prime || _reads < FluxHistory / 2 || flux <= threshold || _sinceOnset[g] < refractory) return 0;
        _sinceOnset[g] = 0;
        return Math.Clamp((flux - threshold) / (threshold + 1e-3f), .25f, 1);
    }

    private static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = -2 * Math.PI / len;
            float wr = (float)Math.Cos(angle), wi = (float)Math.Sin(angle);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + (len / 2);
                    float tr = (re[b] * cr) - (im[b] * ci), ti = (re[b] * ci) + (im[b] * cr);
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                    float next = (cr * wr) - (ci * wi);
                    ci = (cr * wi) + (ci * wr);
                    cr = next;
                }
            }
        }
    }

    // ---- capture ---------------------------------------------------------------------------------

    private const int ERender = 0;
    private const int EMultimedia = 1;
    private const uint ClsCtxAll = 23;
    private const int SharedMode = 0;
    private const uint LoopbackFlag = 0x00020000;
    private const uint SilentFlag = 0x2;
    private static readonly Guid AudioClientIid = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private static readonly Guid CaptureClientIid = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");

    private void CaptureLoop()
    {
        while (!_disposed)
        {
            try
            {
                Capture();
            }
            catch
            {
                // a device that went away, or none at all: try again shortly
            }

            if (!_disposed) Thread.Sleep(1000);
        }
    }

    private void Capture()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        IntPtr format = IntPtr.Zero;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out device) < 0 || device is null) return;
            device.GetId(out string id);
            var iid = AudioClientIid;
            if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out object activated) < 0) return;
            client = (IAudioClient)activated;
            if (client.GetMixFormat(out format) < 0) return;

            int tag = Marshal.ReadInt16(format, 0) & 0xFFFF;
            int channels = Marshal.ReadInt16(format, 2);
            int rate = Marshal.ReadInt32(format, 4);
            int bits = Marshal.ReadInt16(format, 14);
            bool isFloat = tag == 3 || (tag == 0xFFFE && new Guid(ReadBytes(format, 24, 16)) == FloatSubtype);
            if (channels <= 0 || (isFloat && bits != 32) || (!isFloat && bits != 16)) return;

            // 100 ms of buffer; the loop drains it every 10 ms
            if (client.Initialize(SharedMode, LoopbackFlag, 1_000_000, 0, format, IntPtr.Zero) < 0) return;
            var ciid = CaptureClientIid;
            if (client.GetService(ref ciid, out object service) < 0) return;
            capture = (IAudioCaptureClient)service;
            lock (_gate) _sampleRate = rate;
            if (client.Start() < 0) return;
            Note($"audio attach rate={rate} ch={channels} float={isFloat}");

            int checks = 0;
            while (!_disposed)
            {
                Thread.Sleep(10);
                while (true)
                {
                    // a device that was reset or lost its stream fails here; the same id would never re-attach otherwise
                    int hr = capture.GetNextPacketSize(out uint packet);
                    if (hr < 0)
                    {
                        Note($"audio lost hr=0x{hr:X8}, re-attaching");
                        return;
                    }

                    if (packet == 0) break;
                    if (capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _) < 0) return;
                    Push(data, (int)frames, channels, isFloat, (flags & SilentFlag) != 0);
                    capture.ReleaseBuffer(frames);
                }

                // the default device may have changed: re-attach to the new one
                if (++checks % 200 == 0
                    && (enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var current) < 0 || current is null || Changed(current, id)))
                {
                    Note("audio default device changed, re-attaching");
                    return;
                }
            }

            client.Stop();
        }
        finally
        {
            if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
            Release(capture);
            Release(client);
            Release(device);
            Release(enumerator);
        }
    }

    // rare events only: an attach, a lost stream, a device switch
    private static void Note(string text)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "floe.log"), $"{DateTime.Now:HH:mm:ss} {text}{Environment.NewLine}");
        }
        catch
        {
            // logging must never throw
        }
    }

    private static bool Changed(IMMDevice current, string id)
    {
        current.GetId(out string now);
        Release(current);
        return now != id;
    }

    private float _leftEnergy, _rightEnergy;

    private unsafe void Push(IntPtr data, int frames, int channels, bool isFloat, bool silent)
    {
        lock (_gate)
        {
            for (int f = 0; f < frames; f++)
            {
                float mono = 0;
                if (!silent)
                {
                    for (int c = 0; c < channels; c++)
                    {
                        float sample = isFloat ? ((float*)data)[(f * channels) + c] : ((short*)data)[(f * channels) + c] / 32768f;
                        mono += sample;
                        // the first two channels are left and right
                        if (c == 0) _leftEnergy += sample * sample;
                        else if (c == 1) _rightEnergy += sample * sample;
                    }

                    mono /= channels;
                }

                _ring[_write] = mono;
                _write = (_write + 1) % Ring;
            }

            _received += frames;
        }
    }

    private static byte[] ReadBytes(IntPtr p, int offset, int count)
    {
        var bytes = new byte[count];
        Marshal.Copy(p + offset, bytes, 0, count);
        return bytes;
    }

    private static void Release(object? o)
    {
        if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? endpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);

        [PreserveSig]
        int OpenPropertyStore(uint access, out IntPtr properties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig]
        int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);

        [PreserveSig]
        int GetBufferSize(out uint frames);

        [PreserveSig]
        int GetStreamLatency(out long latency);

        [PreserveSig]
        int GetCurrentPadding(out uint padding);

        [PreserveSig]
        int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);

        [PreserveSig]
        int GetMixFormat(out IntPtr format);

        [PreserveSig]
        int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

        [PreserveSig]
        int Start();

        [PreserveSig]
        int Stop();

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int SetEventHandle(IntPtr handle);

        [PreserveSig]
        int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig]
        int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);

        [PreserveSig]
        int ReleaseBuffer(uint frames);

        [PreserveSig]
        int GetNextPacketSize(out uint frames);
    }
}
