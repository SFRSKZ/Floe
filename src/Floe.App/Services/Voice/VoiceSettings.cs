using System.IO;
using System.Text.Json;
using System.Windows.Input;
using Floe.Core.Services;

namespace Floe.App.Services.Voice;

/// <summary>
/// The voice commands' own settings, in <c>voice.json</c> beside the profiles: one microphone and one shortcut for
/// every dock profile. The Whisper model does not travel with Floe; without one the shortcut only says so.
/// </summary>
public sealed record VoiceSettings
{
    public const string DefaultHotkey = "Ctrl+Alt+K";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public bool On { get; init; } = true;

    public string Hotkey { get; init; } = DefaultHotkey;

    // where the model was put on this PC (22.12.2026); a copy in the settings folder's "models" comes first
    private const string KeptModel = @"Y:\Yapay Zeka Projeleri\Windows ve Otomasyon\Floe One Sesli Komut\model\ggml-small-q5_1.bin";

    /// <summary>The ggml Whisper model; empty looks in <c>models</c> beside this file, then at <see cref="KeptModel"/>.</summary>
    public string Model { get; init; } = "";

    public static event Action? Changed;

    public static VoiceSettings Current { get; private set; } = new();

    private static string FilePath => Profiles.Shared("voice.json");

    [System.Text.Json.Serialization.JsonIgnore]
    public string ModelPath
    {
        get
        {
            if (Model.Length > 0) return Model;
            var own = Profiles.Shared(Path.Combine("models", "ggml-small-q5_1.bin"));
            // with neither there, the card names the settings folder: that is where a model goes on any other PC
            return File.Exists(own) || !File.Exists(KeptModel) ? own : KeptModel;
        }
    }

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<VoiceSettings>(File.ReadAllText(FilePath)) ?? new VoiceSettings();
        }
        catch
        {
            // hand-broken: the defaults
        }
    }

    public static void SetOn(bool on)
    {
        if (Current.On == on) return;
        Current = Current with { On = on };
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
        }
        catch
        {
            // settings are best effort; the choice still holds for this run
        }

        Changed?.Invoke();
    }

    /// <summary>"Ctrl+Alt+K" as RegisterHotKey takes it; false when the text names no key or no modifier.</summary>
    public static bool TryParseHotkey(string? text, out uint modifiers, out uint key)
    {
        modifiers = key = 0;
        foreach (var part in (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "alt": modifiers |= 1; break;
                case "ctrl" or "control": modifiers |= 2; break;
                case "shift": modifiers |= 4; break;
                case "win": modifiers |= 8; break;
                default:
                    if (key != 0) return false;
                    var name = part.Length == 1 && char.IsAsciiDigit(part[0]) ? "D" + part : part;
                    if (!Enum.TryParse<Key>(name, true, out var parsed)) return false;
                    key = (uint)KeyInterop.VirtualKeyFromKey(parsed);
                    break;
            }
        }

        return modifiers != 0 && key != 0;
    }
}
