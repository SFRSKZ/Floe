namespace Floe.App.Services.Voice;

/// <summary>
/// Decides when a spoken command is over from the loudness of each 50 ms of sound. It judges against the whole recording
/// so far (its quiet parts and its loud parts) rather than a fixed level, so a hissing microphone and a gated one both work.
/// </summary>
public sealed class SpeechGate
{
    public const double ChunkSeconds = 0.05;
    private const double Pause = 0.9, GiveUp = 5, Longest = 9;
    private readonly List<double> _levels = [];

    /// <summary>Somebody has spoken: enough loud chunks that a key click does not count.</summary>
    public bool Heard { get; private set; }

    /// <summary>Takes the next chunk's RMS (0 .. 1); true when the recording should stop.</summary>
    public bool Add(double rms)
    {
        _levels.Add(rms);
        double length = _levels.Count * ChunkSeconds;
        var sorted = _levels.Order().ToArray();
        double floor = Math.Max(0.0005, sorted[sorted.Length / 10]);
        double peak = sorted[(int)((sorted.Length - 1) * .95)];
        int tail = 0;
        if (peak > 0.006 && peak > floor * 3)
        {
            double line = Math.Sqrt(floor * peak);
            if (_levels.Count(l => l > line) >= 5) Heard = true;
            for (int i = _levels.Count - 1; i >= 0 && _levels[i] <= line; i--) tail++;
        }

        if (Heard && tail * ChunkSeconds >= Pause) return true;
        return length >= (Heard ? Longest : GiveUp);
    }

    /// <summary>The user ended it by hand: whatever was recorded is worth reading if it was not silence.</summary>
    public void Finish() => Heard |= _levels.Count > 5 && _levels.Max() > 0.006;
}
