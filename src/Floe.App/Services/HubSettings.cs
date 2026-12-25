using System.IO;
using System.Text.Json;
using Floe.Core.Services;

namespace Floe.App.Services;

/// <summary>A named set of settings: what each setting (by its id in the panel) stood at.</summary>
public sealed class HubScene
{
    public string Name { get; set; } = "";

    /// <summary>A few words under the name; the built-in scenes' are translated when shown.</summary>
    public string Note { get; set; } = "";

    public Dictionary<string, string> Values { get; set; } = new();
}

/// <summary>The settings panel's own state, one per profile: its size, the pinned settings and the scenes.</summary>
public sealed class HubSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static readonly string[] RemovedLooks = ["VisualizerLookTimeMachine", "VisualizerLookFireflies", "VisualizerLookFerrofluid"];

    /// <summary>The narrow panel over the dock instead of the wide window.</summary>
    public bool Small { get; set; }

    public List<string> Pins { get; set; } = new();

    public List<HubScene> Scenes { get; set; } = new();

    /// <summary>The scene last played; -1 for none.</summary>
    public int Current { get; set; } = -1;

    private static string FilePath => Profiles.File("settings-hub.json");

    /// <summary>The saved state, or null on the first run (or with a broken file): the panel makes its own then.</summary>
    public static HubSettings? Load()
    {
        try
        {
            return File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath)) : null;
        }
        catch
        {
            return null;
        }
    }

    public static HubSettings? Parse(string text)
    {
        var state = JsonSerializer.Deserialize<HubSettings>(text);
        if (state is null) return null;
        // a hand-edited file may hold nulls where the panel expects lists
        state.Pins = (state.Pins ?? new()).Where(pin => !string.IsNullOrEmpty(pin)).Distinct().ToList();
        state.Scenes = (state.Scenes ?? new()).Where(scene => scene?.Values is not null).ToList();
        foreach (var scene in state.Scenes)
        {
            // a scene saved with a look that was taken out plays the one its owners get instead
            if (scene.Values.TryGetValue("VisualizerLook", out var look) && RemovedLooks.Contains(look)) scene.Values["VisualizerLook"] = "VisualizerLookStardust";
            if (scene.Note == "Ateşböcekleri, kor, yağmur") scene.Note = "Yıldız tozu, kor, yağmur";
        }

        if (state.Current >= state.Scenes.Count) state.Current = -1;
        return state;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public void Save()
    {
        try
        {
            AtomicFile.WriteAllText(FilePath, ToJson());
        }
        catch
        {
            // settings are best effort; the choice still holds while the panel is open
        }
    }

    public void RemoveScene(int index)
    {
        if (index < 0 || index >= Scenes.Count) return;
        Scenes.RemoveAt(index);
        if (index < Current) Current--;
        else if (index == Current) Current = -1;
    }
}

/// <summary>The panel's search: Turkish letters and suffixes do not get in the way ("ışığı" finds "ışık").</summary>
public static class HubSearch
{
    private static readonly HashSet<string> Verbs = new() { "ac", "kapat", "yap", "olsun", "al", "sec", "ayarla" };

    public static string[] Words(string text)
    {
        var folded = new System.Text.StringBuilder();
        var suffix = false;
        foreach (var letter in text.ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).Replace('ı', 'i').Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(letter) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            // what follows an apostrophe is only a case ending: dock'u, Floe'nun
            if (letter is '\'' or '’') suffix = true;
            else if (!char.IsLetterOrDigit(letter))
            {
                suffix = false;
                folded.Append(' ');
            }
            else if (!suffix) folded.Append(letter);
        }

        return folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The words that say which setting; "aç" and the like only say what to do with it.</summary>
    public static string[] Query(string text)
    {
        var words = Words(text);
        var named = words.Where(word => !Verbs.Contains(word)).ToArray();
        return named.Length > 0 ? named : words;
    }

    public static bool Matches(string[] query, string[] words) => query.All(asked => Hits(asked, words));

    public static bool Hits(string asked, string[] words)
    {
        // ışığı, rengi: the k at the end of the bare word softens
        var hard = asked.Length > 3 && asked[^1] is 'i' or 'u' && asked.Length > 3 && asked[^2] == 'g' ? asked[..^2] + "k" : asked;
        return words.Any(word => word.StartsWith(asked, StringComparison.Ordinal) || word.StartsWith(hard, StringComparison.Ordinal)
            || (asked.Length >= 4 && word.Length >= 3 && asked.StartsWith(word, StringComparison.Ordinal)));
    }
}
