using System.Text.Json;

namespace Floe.Keys;

/// <summary>
/// The dock's colours as Floe One keeps them for the active profile: the accent (hovered and running icons) and the
/// strip. Re-read whenever the settings files change, so the keyboard follows the dock when its colours are changed.
/// Unset colours take the defaults CyberLook gives them.
/// </summary>
public sealed class FloeColours
{
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FloeOne");
    private DateTime _seen;

    public (byte R, byte G, byte B) Accent { get; private set; } = (0x2E, 0xC4, 0xC4);
    public (byte R, byte G, byte B) Strip { get; private set; } = (0xFF, 0x8A, 0x1F);
    public string Profile { get; private set; } = "?";

    /// <summary>True when the colours changed since the last call.</summary>
    public bool Refresh()
    {
        try
        {
            string profileFile = Path.Combine(Root, "profile.json");
            string active = Read(profileFile)?.RootElement.GetProperty("Active").GetString() ?? "cam";
            string glassFile = Path.Combine(Root, "profiles", active, "glass.json");
            var stamp = Max(File.GetLastWriteTimeUtc(profileFile), File.GetLastWriteTimeUtc(glassFile));
            if (stamp == _seen && active == Profile) return false;
            _seen = stamp;

            using var glass = Read(glassFile);
            bool br = active == "br";
            var accent = Colour(glass, "CyberAccent") ?? (br ? ((byte)0xFF, (byte)0x9A, (byte)0x2E) : ((byte)0xFF, (byte)0x00, (byte)0x3C));
            var strip = Colour(glass, "CyberStrip") ?? (br ? ((byte)0x49, (byte)0xC6, (byte)0xD6) : ((byte)0xFC, (byte)0xEE, (byte)0x0A));
            bool changed = accent != Accent || strip != Strip || active != Profile;
            (Accent, Strip, Profile) = (accent, strip, active);
            return changed;
        }
        catch
        {
            // a settings file mid-write, or no Floe at all: keep the last colours
            return false;
        }
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static JsonDocument? Read(string file)
    {
        if (!File.Exists(file)) return null;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonDocument.Parse(stream);
    }

    private static (byte, byte, byte)? Colour(JsonDocument? doc, string key)
    {
        if (doc is null || !doc.RootElement.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String) return null;
        string hex = value.GetString()!.TrimStart('#');
        if (hex.Length == 8) hex = hex[2..];
        if (hex.Length != 6) return null;
        int v = Convert.ToInt32(hex, 16);
        return ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}
