using System.Text.Json;

namespace Floe.Core.Services;

/// <summary>
/// Floe One keeps two settings profiles under <c>%APPDATA%\FloeOne\profiles</c>: <c>cam</c> for the glass
/// themes (None) and <c>cp77</c> for the Cyber theme. The look, effect, dock and performance settings
/// live in the profile; the pinned apps and icon choices are shared at the root. The active profile is read
/// once at start, so a switch between the two is saved here and takes effect when the app restarts.
/// </summary>
public static class Profiles
{
    public const string Cam = "cam";
    public const string Cyber = "cp77";
    /// <summary>The Blade Runner dock: the same flat cyber dock as CP77, with a settings folder and defaults of its own.</summary>
    public const string Br = "br";
    public const string StateFile = "profile.json";

    private static string? _active;

    public static string Root { get; private set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Product.Folder);

    /// <summary>The profile this process runs; the glass one until <see cref="Initialize"/> has read the saved choice.</summary>
    public static string Active => _active ?? Cam;

    /// <summary>True for both flat cyber docks (CP77 and Blade Runner): the code that draws and behaves as the cyber dock.</summary>
    public static bool IsCp77 => Active is Cyber or Br;

    public static bool IsBr => Active == Br;

    /// <summary>A settings file of the active profile.</summary>
    public static string File(string name) => Path.Combine(Root, "profiles", Active, name);

    /// <summary>A file both profiles share (pins, icon choices, custom cards).</summary>
    public static string Shared(string name) => Path.Combine(Root, name);

    /// <summary>
    /// Called first thing at start: copies the old docks' settings over on the very first run, then reads which
    /// profile to run. <c>--profile=cam|cp77</c> picks one for this process only, without saving it.
    /// </summary>
    public static void Initialize(string[] args)
    {
        try
        {
            OneMigration.Run(Path.GetDirectoryName(Root)!);
        }
        catch
        {
            // best effort: Floe One starts with defaults
        }

        var forced = args.FirstOrDefault(a => a.StartsWith("--profile=", StringComparison.OrdinalIgnoreCase))?["--profile=".Length..];
        _active = Normalize(forced) ?? Normalize(ReadState().Active) ?? Cam;
    }

    /// <summary>Saves the profile the next start runs; <paramref name="theme"/> is the glass theme to land on.</summary>
    public static void Switch(string profile, string? theme = null)
    {
        profile = Normalize(profile) ?? Cam;
        WriteState(new State { Active = profile, PendingTheme = profile == Cam ? theme : null });
    }

    /// <summary>The glass theme picked from the CP77 profile's settings, once; null when there is none.</summary>
    public static string? TakePendingTheme()
    {
        var state = ReadState();
        if (state.PendingTheme is not { Length: > 0 } theme) return null;
        state.PendingTheme = null;
        WriteState(state);
        return theme;
    }

    /// <summary>For tests: points the profiles at another folder and picks the active one.</summary>
    public static void UseRoot(string root, string active)
    {
        Root = root;
        _active = Normalize(active) ?? Cam;
    }

    private static string? Normalize(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        Cam or "glass" or "floe" => Cam,
        Cyber or "cyber" => Cyber,
        Br or "bladerunner" or "2049" => Br,
        _ => null,
    };

    internal static State ReadState() => ReadState(Root);

    internal static State ReadState(string root)
    {
        try
        {
            var path = Path.Combine(root, StateFile);
            if (System.IO.File.Exists(path))
            {
                return JsonSerializer.Deserialize<State>(System.IO.File.ReadAllText(path)) ?? new State();
            }
        }
        catch
        {
            // a broken note means the glass profile
        }

        return new State();
    }

    private static void WriteState(State state) => WriteState(Root, state);

    internal static void WriteState(string root, State state)
    {
        try
        {
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, StateFile);
            var temp = path + ".tmp";
            System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
            System.IO.File.Move(temp, path, true);
        }
        catch
        {
            // best effort
        }
    }

    internal sealed class State
    {
        public string? Active { get; set; }

        public string? PendingTheme { get; set; }

        /// <summary>Which old dock the first run took its pins and theme from; kept for the log.</summary>
        public string? MigratedFrom { get; set; }
    }
}
