using System.Text.Json;
using Floe.Core.Services;

namespace Floe.Tests;

/// <summary>The first start of Floe One copies the two old docks' settings into its profiles, and only copies.</summary>
[Collection("SettingsProfile")]
public sealed class OneMigrationTests : IDisposable
{
    private readonly string _appData = Path.Combine(Path.GetTempPath(), "floe-one-tests-" + Guid.NewGuid().ToString("N"));

    public OneMigrationTests() => Directory.CreateDirectory(_appData);

    public void Dispose()
    {
        try { Directory.Delete(_appData, true); } catch { /* temp */ }
    }

    private string Old(string dock, string file, string text, DateTime written)
    {
        var dir = Path.Combine(_appData, dock);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, file);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }

    private string One(params string[] parts) => Path.Combine(new[] { _appData, "FloeOne" }.Concat(parts).ToArray());

    private string ActiveProfile()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(One("profile.json")));
        return doc.RootElement.GetProperty("Active").GetString()!;
    }

    [Fact]
    public void EachDockBecomesItsOwnProfile()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Old("Floe", "glass.json", "glass-of-floe", day);
        Old("Floe", "aura.json", "aura-of-floe", day);
        Old("FloeCP77", "glass.json", "glass-of-cp77", day.AddHours(1));
        Old("FloeCP77", "dock.json", "dock-of-cp77", day.AddHours(1));

        Assert.True(OneMigration.Run(_appData));

        Assert.Equal("glass-of-floe", File.ReadAllText(One("profiles", "cam", "glass.json")));
        Assert.Equal("aura-of-floe", File.ReadAllText(One("profiles", "cam", "aura.json")));
        Assert.Equal("glass-of-cp77", File.ReadAllText(One("profiles", "cp77", "glass.json")));
        Assert.Equal("dock-of-cp77", File.ReadAllText(One("profiles", "cp77", "dock.json")));
        Assert.False(File.Exists(One("profiles", "cam", "dock.json")));
    }

    [Fact]
    public void TheLastUsedDockGivesThePinsAndTheTheme()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Old("Floe", "pinned.json", "pins-of-floe", day.AddDays(2));
        Old("Floe", "icons.json", "icons-of-floe", day.AddDays(2));
        Old("FloeCP77", "pinned.json", "pins-of-cp77", day);
        Old("FloeCP77", "plugins.json", "plugins-of-cp77", day);

        OneMigration.Run(_appData);

        Assert.Equal("cam", ActiveProfile());
        Assert.Equal("pins-of-floe", File.ReadAllText(One("pinned.json")));
        Assert.Equal("icons-of-floe", File.ReadAllText(One("icons.json")));
        // what only the other dock had still comes over
        Assert.Equal("plugins-of-cp77", File.ReadAllText(One("plugins.json")));
    }

    [Fact]
    public void Cp77UsedLastOpensCp77()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Old("Floe", "pinned.json", "pins-of-floe", day);
        Old("FloeCP77", "glass.json", "glass-of-cp77", day.AddDays(1));
        Old("FloeCP77", "pinned.json", "pins-of-cp77", day.AddDays(1));

        OneMigration.Run(_appData);

        Assert.Equal("cp77", ActiveProfile());
        Assert.Equal("pins-of-cp77", File.ReadAllText(One("pinned.json")));
    }

    [Fact]
    public void TheOldFoldersAreLeftExactlyAsTheyWere()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var floe = Old("Floe", "glass.json", "glass-of-floe", day);
        var cp77 = Old("FloeCP77", "glass.json", "glass-of-cp77", day);
        var cards = Path.Combine(_appData, "FloeCP77", "custom-cards");
        Directory.CreateDirectory(cards);
        File.WriteAllText(Path.Combine(cards, "a.png"), "card");

        OneMigration.Run(_appData);

        Assert.Equal("glass-of-floe", File.ReadAllText(floe));
        Assert.Equal("glass-of-cp77", File.ReadAllText(cp77));
        Assert.Equal(day, File.GetLastWriteTimeUtc(floe));
        Assert.Equal(day, File.GetLastWriteTimeUtc(cp77));
        Assert.Single(Directory.GetFiles(Path.Combine(_appData, "Floe")));
        Assert.Equal(2, Directory.GetFileSystemEntries(Path.Combine(_appData, "FloeCP77")).Length);
        Assert.Equal("card", File.ReadAllText(One("custom-cards", "a.png")));
    }

    [Fact]
    public void ItRunsOnceAndNeverOverwrites()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Old("Floe", "glass.json", "first", day);
        Assert.True(OneMigration.Run(_appData));

        File.WriteAllText(One("profiles", "cam", "glass.json"), "changed in Floe One");
        Old("Floe", "glass.json", "second", day.AddDays(1));
        Assert.False(OneMigration.Run(_appData));
        Assert.Equal("changed in Floe One", File.ReadAllText(One("profiles", "cam", "glass.json")));
    }

    [Fact]
    public void ExistingFloeOneFilesWinOverTheOldOnes()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Old("FloeCP77", "glass.json", "old", day);
        Directory.CreateDirectory(One("profiles", "cp77"));
        File.WriteAllText(One("profiles", "cp77", "glass.json"), "already here");

        OneMigration.Run(_appData);

        Assert.Equal("already here", File.ReadAllText(One("profiles", "cp77", "glass.json")));
    }

    [Fact]
    public void NoOldDocksStartsTheGlassProfileEmpty()
    {
        Assert.True(OneMigration.Run(_appData));
        Assert.Equal("cam", ActiveProfile());
        Assert.False(Directory.Exists(One("profiles")));
    }

    [Fact]
    public void ProfilesKeepTheirFilesApartAndShareThePins()
    {
        var root = One();
        Profiles.UseRoot(root, "cp77");
        try
        {
            Assert.True(Product.Cp77);
            Assert.Equal(Path.Combine(root, "profiles", "cp77", "glass.json"), Profiles.File("glass.json"));
            Assert.Equal(Path.Combine(root, "pinned.json"), Profiles.Shared("pinned.json"));

            Profiles.Switch(Profiles.Cam, "CyberHud");
            Assert.Equal("CyberHud", Profiles.TakePendingTheme());
            Assert.Null(Profiles.TakePendingTheme());
        }
        finally
        {
            Profiles.UseRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Product.Folder), "cam");
        }
    }
}
