namespace Floe.Core.Services;

/// <summary>
/// The first start of Floe One copies the settings of the two docks it replaces: <c>Floe</c> becomes the glass
/// profile, <c>FloeCP77</c> the CP77 profile. The pins and icon choices come from whichever dock was used last,
/// and that dock's theme is the one Floe One opens with. The old folders are only read, never changed, and
/// nothing already in Floe One is overwritten. It runs once: the profile note marks it done.
/// </summary>
public static class OneMigration
{
    /// <summary>The settings each profile keeps for itself.</summary>
    public static readonly string[] ProfileFiles = { "glass.json", "aura.json", "dock.json", "desktop-button.json", "perf.json" };

    /// <summary>The settings both profiles share.</summary>
    public static readonly string[] SharedFiles = { "icons.json", "pinned.json", "plugins.json" };

    private const string CustomCards = "custom-cards";

    /// <summary>Copies the old docks' settings under <paramref name="appData"/> (the roaming folder); returns whether it ran.</summary>
    public static bool Run(string appData)
    {
        var root = Path.Combine(appData, Product.Folder);
        if (File.Exists(Path.Combine(root, Profiles.StateFile))) return false;

        var glass = Path.Combine(appData, "Floe");
        var cyber = Path.Combine(appData, "FloeCP77");
        var glassUsed = LastUsed(glass);
        var cyberUsed = LastUsed(cyber);

        CopyFiles(glass, Path.Combine(root, "profiles", Profiles.Cam), ProfileFiles);
        CopyFiles(cyber, Path.Combine(root, "profiles", Profiles.Cyber), ProfileFiles);

        // the shared files: the last used dock's first, then whatever only the other one has
        var cyberFirst = cyberUsed > glassUsed;
        var (first, second) = cyberFirst ? (cyber, glass) : (glass, cyber);
        CopyFiles(first, root, SharedFiles);
        CopyFiles(second, root, SharedFiles);
        CopyFolder(Path.Combine(first, CustomCards), Path.Combine(root, CustomCards));
        CopyFolder(Path.Combine(second, CustomCards), Path.Combine(root, CustomCards));

        var nothingOld = glassUsed == DateTime.MinValue && cyberUsed == DateTime.MinValue;
        Profiles.WriteState(root, new Profiles.State
        {
            Active = cyberFirst ? Profiles.Cyber : Profiles.Cam,
            MigratedFrom = nothingOld ? null : cyberFirst ? "FloeCP77" : "Floe",
        });
        return true;
    }

    /// <summary>When the dock in <paramref name="folder"/> last saved a setting; MinValue when it never did.</summary>
    public static DateTime LastUsed(string folder)
    {
        var last = DateTime.MinValue;
        if (!Directory.Exists(folder)) return last;
        foreach (var name in ProfileFiles.Concat(SharedFiles))
        {
            var path = Path.Combine(folder, name);
            if (File.Exists(path))
            {
                var time = File.GetLastWriteTimeUtc(path);
                if (time > last) last = time;
            }
        }

        return last;
    }

    private static void CopyFiles(string from, string to, IEnumerable<string> names)
    {
        if (!Directory.Exists(from)) return;
        foreach (var name in names)
        {
            var source = Path.Combine(from, name);
            var target = Path.Combine(to, name);
            if (!File.Exists(source) || File.Exists(target)) continue;
            try
            {
                Directory.CreateDirectory(to);
                File.Copy(source, target, false);
            }
            catch
            {
                // best effort: that setting starts from its default
            }
        }
    }

    private static void CopyFolder(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        try
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                var target = Path.Combine(to, Path.GetFileName(file));
                if (!File.Exists(target)) File.Copy(file, target, false);
            }

            foreach (var directory in Directory.GetDirectories(from))
            {
                CopyFolder(directory, Path.Combine(to, Path.GetFileName(directory)));
            }
        }
        catch
        {
            // best effort
        }
    }
}
