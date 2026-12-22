using System.Text;
using Whisper.net;

namespace Floe.App.Services.Voice;

/// <summary>
/// Turns a recording into Turkish text with a Whisper model, on this PC's processor: no sound leaves it. The model stays in
/// memory for a few minutes after a command, so a second one is read at once, and is then let go.
/// </summary>
public sealed class VoiceReader : IDisposable
{
    // Whisper leans towards the words it has just "heard", so it is told the ones the commands use
    private const string Prompt = "Floe dock ayarları. Ayarları aç. Görselleştiriciyi kapat. Yağmuru yüzde elli yap. Temayı Blade Runner yap. Hologram, yıldız tozu, "
        + "spektrogram, Blackwall yap. Dock'u sola al. Dock'u alta al. Yüzeyi grafit yap. Kenarı altın yap. Dock ışığını prizma yap. "
        + "Dock rengini mor yap. İkon efektini Aurora yap. Sıradaki görsel. Geri al.";

    private const int Lead = VoiceRecorder.Rate * 3 / 10;

    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(3);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly System.Threading.Timer _release;
    private WhisperFactory? _factory;
    private string? _path;

    public VoiceReader() => _release = new System.Threading.Timer(_ => Release());

    /// <summary>Loads the model ahead of its use, while the command is still being spoken.</summary>
    public Task WarmAsync(string model) => Use(model, _ => Task.FromResult(""));

    public Task<string> ReadAsync(string model, float[] spoken) => Use(model, async factory =>
    {
        // a word right at the edge of the sound is misheard; a little silence around it is enough
        var sound = new float[spoken.Length + (Lead * 2)];
        spoken.CopyTo(sound, Lead);
        // the encoder always reads 30 s; told how much of it is sound (50 steps a second), a short command takes a fraction
        int steps = Math.Clamp((int)(sound.Length / (double)VoiceRecorder.Rate * 50) + 128, 512, 1500);
        await using var processor = factory.CreateBuilder()
            .WithLanguage("tr")
            .WithPrompt(Prompt)
            .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 2, 8))
            .WithAudioContextSize(steps)
            .WithNoContext()
            .WithSingleSegment()
            .Build();
        var text = new StringBuilder();
        await foreach (var segment in processor.ProcessAsync(sound)) text.Append(segment.Text);
        return text.ToString().Trim();
    });

    private Task<string> Use(string model, Func<WhisperFactory, Task<string>> work) => Task.Run(async () =>
    {
        await _gate.WaitAsync();
        try
        {
            if (_factory is null || _path != model)
            {
                _factory?.Dispose();
                _factory = null;
                _factory = WhisperFactory.FromPath(model);
                _path = model;
            }

            return await work(_factory);
        }
        finally
        {
            _release.Change(Keep, Timeout.InfiniteTimeSpan);
            _gate.Release();
        }
    });

    private void Release()
    {
        if (!_gate.Wait(0)) return; // in use: the use sets the timer again
        try
        {
            _factory?.Dispose();
            _factory = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _release.Dispose();
        Release();
    }
}
