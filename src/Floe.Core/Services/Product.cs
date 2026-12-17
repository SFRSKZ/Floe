namespace Floe.Core.Services;

/// <summary>
/// Floe One: the glass dock and the CP77 dock in one app. Which one is on the screen is the settings
/// profile the process started with (<see cref="Profiles"/>); a switch between the two restarts the app.
/// </summary>
public static class Product
{
    public const string Name = "Floe One";

    public const string Folder = "FloeOne";

    /// <summary>The exe and assembly name; pack URIs of the app's resources use it.</summary>
    public const string Exe = "FloeOne";

    /// <summary>The two docks Floe One replaces. Their settings are copied once; their login entries are dropped.</summary>
    public static readonly string[] Legacy = { "Floe", "FloeCP77" };

    /// <summary>True when this process runs the CP77 profile (the Cyber theme and its own settings).</summary>
    public static bool Cp77 => Profiles.IsCp77;

    /// <summary>True when this process runs the Blade Runner dock (a cyber dock too: <see cref="Cp77"/> is true as well).</summary>
    public static bool Br => Profiles.IsBr;

    public const string QuitLabel = "Floe One'ı kapat";
}
