using System.Text.Json;
using Floe.Core.Services;

namespace Floe.Core.Keys;

/// <summary>
/// What Floe Keys shows on the keyboard, as Floe's settings window chooses it: kept in <c>keys.json</c> beside the
/// profiles (one choice for every dock profile; the keyboard is the same one). Floe writes it; Floe Keys reads it
/// again whenever the file changes, so a choice reaches the keys within a second.
/// </summary>
public sealed record KeysSettings
{
    public const string Mirror = "mirror", Spectrum = "spectrum", Pixel = "pixel";

    public static string FilePath => Path.Combine(Profiles.Root, "keys.json");

    /// <summary>False: Floe Keys lets the board rest in a calm glow and stops drawing.</summary>
    public bool On { get; init; } = true;

    /// <summary><see cref="Mirror"/>, <see cref="Spectrum"/> or <see cref="Pixel"/>.</summary>
    public string Mode { get; init; } = Mirror;

    /// <summary>One of <see cref="PixelPictures.Names"/>, or empty for all of them in turn.</summary>
    public string Anim { get; init; } = "";

    /// <summary>In mirror and spectrum: the pixel pictures fill the board while no music plays.</summary>
    public bool IdlePixels { get; init; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static KeysSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new KeysSettings();
            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<KeysSettings>(stream) ?? new KeysSettings();
        }
        catch
        {
            // mid-write or hand-broken: the defaults until it reads again
            return new KeysSettings();
        }
    }

    public void Save() => AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
}
