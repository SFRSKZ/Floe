using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;
using Floe.App.ViewModels;
using Floe.Core.Services;

namespace Floe.App.Services;

public enum AuraColorMode
{
    Palette,
    Icon,
}

public enum ClickTone
{
    Dark,
    Light,
}

public enum CyberClickStyle
{
    Glitch,
    Hex,
    Datamosh,
    BitCrush,
    // the Blackwall Gateway kill from Phantom Liberty, burnt into the icon by a shader (IconLab F16)
    Blackwall,
    // the Blade Runner dock: the Trinitron degausses, tearing and flaring the whole picture
    Degauss,
    // the Blade Runner dock: the icon's lines throw light all round, under the screen's pixels
    Halation,
}

public enum CyberActiveStyle
{
    GlitchLines,
    SideStripe,
    FocusPop,
    ChromaticEcho,
    PerimeterRunner,
    // light studies drawn on the icon by ActiveIconEffect (IconLab F14 / F15), instead of the lock mark
    BlackwallLattice,
    Barcode,
    // the Blade Runner photo-analysis machine (IconLab S11)
    Esper,
    // The Peripheral: the icon echoed across several worlds (IconLab S12)
    Multiverse,
}

/// <summary>Colours of the click effect's rim; the values are the shader's Palette constant.</summary>
public enum ClickPalette
{
    Rainbow,
    Clear,
    Icon,
}

/// <summary>How things go to smoke in the unseen world; the values are the shaders' SMOKE_STYLE.</summary>
public enum SmokeStyle
{
    /// <summary>A wind from left to right.</summary>
    Wind = 1,
    /// <summary>Drained first, then from everywhere at once, upwards.</summary>
    Ring = 2,
    /// <summary>Burning, out from a slit of fire in the middle.</summary>
    Eye = 3,
}

/// <summary>What the dock does as it falls asleep, and backwards as it wakes.</summary>
public enum SleepStyle
{
    Cubes,
    Particles,
    SmokeWind,
    SmokeRing,
    SmokeEye,
}

public enum AuraEffect
{
    Glow,
    Burst,
    Neon,
    Glass,
    Aurora,
    // film studies drawn by ActiveIconEffect with an IconLab shader (see IconLab.StudyFor)
    Rain,
    LightCycle,
    Gargantua,
    Logogram,
    CodeRain,
    OneRing,
    Wraith,
    // kept from the removed Middle-earth themes so an old settings file still reads its number
    WhiteTree,
    Dawn,
    // CP77's light studies: never picked here, the cyber active style puts them on (see AuraSettings.ActiveEffect)
    CyberBlackwall,
    CyberBarcode,
    // kept from the removed Middle-earth themes, as WhiteTree and Dawn
    Erebor,
    // the Blade Runner photo-analysis machine on the active icon (IconLab S11)
    Esper,
    // The Peripheral: the icon echoed across several worlds (IconLab S12)
    Multiverse,
    // from the dock's own lights: a slab of glowing glass behind the icon (IconLab S13, its click F20)
    WarmMass,
    // level bands of light behind and across the icon (IconLab S14, its click F21)
    LightLayers,
}

public sealed class AuraPalette
{
    public AuraPalette(string name, Color first, Color second, Color third)
    {
        Name = name;
        Colors = new[] { first, second, third };
    }

    public string Name { get; }

    public Color[] Colors { get; }
}

public static class AuraSettings
{
    public static event Action? Changed;

    /// <summary>Asks the dock to play its sleep derezz once, so a new speed can be seen.</summary>
    public static event Action? DerezzPreviewRequested;

    public static void PreviewDerezz() => DerezzPreviewRequested?.Invoke();

    public static IReadOnlyList<AuraPalette> Palettes { get; } = new[]
    {
        new AuraPalette("Aurora", Rgb(0x5B, 0xC8, 0xFF), Rgb(0xA8, 0x55, 0xF7), Rgb(0x34, 0xE0, 0x7A)),
        new AuraPalette(Loc.T("Gün batımı"), Rgb(0xFF, 0x8A, 0x3D), Rgb(0xFF, 0x4D, 0x8D), Rgb(0xB1, 0x4D, 0xFF)),
        new AuraPalette(Loc.T("Okyanus"), Rgb(0x22, 0xD3, 0xEE), Rgb(0x3B, 0x82, 0xF6), Rgb(0x63, 0x66, 0xF1)),
        new AuraPalette(Loc.T("Neon"), Rgb(0xFF, 0x2D, 0x95), Rgb(0x00, 0xE5, 0xFF), Rgb(0xC6, 0xFF, 0x00)),
        new AuraPalette(Loc.T("Ateş"), Rgb(0xFF, 0xD1, 0x66), Rgb(0xFF, 0x6B, 0x35), Rgb(0xEF, 0x2D, 0x56)),
        new AuraPalette(Loc.T("Buz"), Rgb(0xE0, 0xF2, 0xFE), Rgb(0xA5, 0xB4, 0xFC), Rgb(0x7D, 0xD3, 0xFC)),
        new AuraPalette(Loc.T("Orman"), Rgb(0x9A, 0xE6, 0x6A), Rgb(0x2E, 0xC4, 0x8B), Rgb(0x0E, 0x9F, 0x8C)),
        new AuraPalette("Mono", Rgb(0xFF, 0xFF, 0xFF), Rgb(0xC7, 0xC9, 0xD3), Rgb(0x8A, 0x8F, 0x9C)),
    };

    private static readonly Dictionary<string, Color[]> IconCache = new();
    private static string ConfigPath => Floe.Core.Services.Profiles.File("aura.json");

    public static AuraColorMode Mode { get; private set; } = AuraColorMode.Palette;

    public static AuraEffect Effect { get; private set; } = AuraEffect.Glow;

    /// <summary>Spectral ("Hayalet") effect strength, 0.5 .. 2.5.</summary>
    public static double SpectralIntensity { get; private set; } = 1.5;

    public static bool ClickEffect { get; private set; } = true;

    /// <summary>The glass tinkle a click plays; independent of the visual click effect.</summary>
    // only the CP77 click still sounds: the glass sound left the settings, so the glass dock stays quiet
    // whatever an old file or a missing one says
    private static bool _clickSound = true;

    public static bool ClickSound
    {
        get => _clickSound && Floe.Core.Services.Product.Cp77;
        private set => _clickSound = value;
    }

    /// <summary>The click's glass shows the icon as an LED screen of light dots instead of clear glass.</summary>
    public static bool ClickScreen { get; private set; }

    /// <summary>Every icon at rest sits in the glass a click leaves behind, held still. Left the settings: always off.</summary>
    public static bool RestGlass { get; private set; }

    /// <summary>The click as Van Gogh's brush: swirling impasto strokes of the icon's own colours.</summary>
    public static bool ClickPaint { get; private set; }

    /// <summary>The click knocks the icon apart into cubes that tumble out and lock back in.</summary>
    public static bool ClickCubes { get; private set; }

    public static ClickTone ClickTone { get; private set; } = ClickTone.Dark;

    /// <summary>The effect the dock draws: the Cyber theme's own when it has one, else the one picked.</summary>
    public static AuraEffect ActiveEffect => GlassSettings.Theme switch
    {
        DockTheme.CyberHud when CyberActive == CyberActiveStyle.BlackwallLattice => AuraEffect.CyberBlackwall,
        DockTheme.CyberHud when CyberActive == CyberActiveStyle.Barcode => AuraEffect.CyberBarcode,
        DockTheme.CyberHud when CyberActive == CyberActiveStyle.Esper => AuraEffect.Esper,
        DockTheme.CyberHud when CyberActive == CyberActiveStyle.Multiverse => AuraEffect.Multiverse,
        _ => Effect,
    };

    public static CyberClickStyle CyberClick { get; private set; } = CyberClickStyle.Glitch;

    /// <summary>The glass profile plays the picked CP77 click (<see cref="CyberClick"/>) instead of its glass drop.</summary>
    public static bool GlassCyberClick { get; private set; }

    public static CyberActiveStyle CyberActive { get; private set; } = CyberActiveStyle.GlitchLines;

    public static ClickPalette ClickPalette { get; private set; } = ClickPalette.Clear;

    /// <summary>Playback speed of the click effect, 0.5 .. 2 (1 = 900 ms).</summary>
    public static double ClickSpeed { get; private set; } = 1.0;

    public static bool Derezz { get; private set; } = true;

    /// <summary>Playback speed of the sleep (derezz) effect, 0.5 .. 2.</summary>
    public static double DerezzSpeed { get; private set; } = 1.0;

    /// <summary>Edge of one sleep (derezz) cube in dock units, 4 .. 12.</summary>
    public static double DerezzCell { get; private set; } = 6;

    /// <summary>The glass dock's sleep: the cubes, or a river of particles or smoke, which autohide plays too.</summary>
    public static SleepStyle Sleep { get; private set; }

    /// <summary>The smoke the dock sleeps with, or null when it sleeps with something else.</summary>
    public static SmokeStyle? SleepSmoke => Sleep switch
    {
        SleepStyle.SmokeWind => SmokeStyle.Wind,
        SleepStyle.SmokeRing => SmokeStyle.Ring,
        SleepStyle.SmokeEye => SmokeStyle.Eye,
        _ => null,
    };

    /// <summary>The smoke of the Gölge Dünya effect, on the active icon and in its click.</summary>
    public static SmokeStyle WraithSmoke { get; private set; } = SmokeStyle.Wind;

    /// <summary>Smoke off the dock's outer line, always there; null: none.</summary>
    public static SmokeStyle? EdgeSmoke { get; private set; }

    public static int PaletteIndex { get; private set; }

    public static void Load()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                // the first start of the Blade Runner dock: column melt on click, the Esper scan on the active icon
                if (Floe.Core.Services.Product.Br)
                {
                    CyberClick = CyberClickStyle.Degauss;
                    CyberActive = CyberActiveStyle.Esper;
                }

                return;
            }

            var model = JsonSerializer.Deserialize<Model>(File.ReadAllText(ConfigPath));
            if (model is null)
            {
                return;
            }

            ClickEffect = model.ClickEffect;
            ClickSound = model.ClickSound;
            ClickScreen = model.ClickScreen;
            ClickPaint = model.ClickPaint;
            // the cube shatter, the glass plate on the icons and the click tone left the settings: an old file must not
            // keep them on with no switch
            ClickCubes = false;
            RestGlass = false;
            ClickTone = ClickTone.Dark;
            CyberClick = Enum.TryParse<CyberClickStyle>(model.CyberClick, true, out var cc) && Enum.IsDefined(cc) ? cc : CyberClickStyle.Glitch;
            GlassCyberClick = model.GlassCyberClick;
            // the Blade Runner dock was first seeded with Datamosh; its own click, Degauss, takes over from it (17.12.2026)
            if (Floe.Core.Services.Product.Br && CyberClick == CyberClickStyle.Datamosh) CyberClick = CyberClickStyle.Degauss;
            CyberActive = Enum.TryParse<CyberActiveStyle>(model.CyberActive, true, out var ca) && Enum.IsDefined(ca) ? ca : CyberActiveStyle.GlitchLines;
            // the Blade Runner dock does not offer the side stripe or the focus pop (17.12.2026); a saved choice of them becomes Esper
            if (Floe.Core.Services.Product.Br && CyberActive is CyberActiveStyle.SideStripe or CyberActiveStyle.FocusPop) CyberActive = CyberActiveStyle.Esper;
            ClickPalette = Enum.TryParse<ClickPalette>(model.ClickPalette, true, out var palette) && Enum.IsDefined(palette) ? palette : ClickPalette.Clear;
            ClickSpeed = model.ClickSpeed <= 0 ? 1.0 : Math.Clamp(model.ClickSpeed, 0.5, 2.0);
            Derezz = model.Derezz;
            DerezzSpeed = model.DerezzSpeed <= 0 ? 1.0 : Math.Clamp(model.DerezzSpeed, 0.5, 2.0);
            DerezzCell = model.DerezzCell <= 0 ? 6 : Math.Clamp(Math.Round(model.DerezzCell), 4, 24);
            // a file from before the smoke only knows the particles' switch
            Sleep = Enum.TryParse<SleepStyle>(model.Sleep, true, out var sleep) && Enum.IsDefined(sleep) ? sleep
                : model.DerezzParticles ? SleepStyle.Particles : SleepStyle.Cubes;
            WraithSmoke = Enum.TryParse<SmokeStyle>(model.WraithSmoke, true, out var smoke) && Enum.IsDefined(smoke) ? smoke : SmokeStyle.Wind;
            EdgeSmoke = Enum.TryParse<SmokeStyle>(model.EdgeSmoke, true, out var edge) && Enum.IsDefined(edge) ? edge : null;
            Mode = Enum.TryParse<AuraColorMode>(model.Mode, true, out var mode) ? mode : AuraColorMode.Palette;
            Effect = Enum.TryParse<AuraEffect>(model.Effect, true, out var effect) ? effect : AuraEffect.Glow;
            // Gargantua, Logogram, the code rain and the One Ring left the settings: a file that still picks one gets the glow
            if (Effect is AuraEffect.Gargantua or AuraEffect.Logogram or AuraEffect.CodeRain or AuraEffect.OneRing) Effect = AuraEffect.Glow;
            if (Floe.Core.Services.Product.Cp77) Effect = AuraEffect.Neon; // the only one with the theme's hard edges
            SpectralIntensity = model.SpectralIntensity <= 0 ? 1.5 : Math.Clamp(model.SpectralIntensity, 0.5, 2.5);
            PaletteIndex = Math.Clamp(model.PaletteIndex, 0, Palettes.Count - 1);

            // --sleep=SmokeEye, --effect=Wraith, --smoke=Eye: tries a look without saving it
            string? Tried(string name) => Environment.GetCommandLineArgs()
                .FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..];
            if (Enum.TryParse<SleepStyle>(Tried("--sleep="), true, out var trySleep)) Sleep = trySleep;
            if (Enum.TryParse<AuraEffect>(Tried("--effect="), true, out var tryEffect)) Effect = tryEffect;
            if (Enum.TryParse<SmokeStyle>(Tried("--smoke="), true, out var trySmoke)) WraithSmoke = trySmoke;
            if (Enum.TryParse<SmokeStyle>(Tried("--edge-smoke="), true, out var tryEdge)) EdgeSmoke = tryEdge;
        }
        catch
        {
            // fall back to defaults
        }
    }

    public static void SetClickEffect(bool enabled)
    {
        if (ClickEffect == enabled) return;
        ClickEffect = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickCubes(bool enabled)
    {
        if (ClickCubes == enabled) return;
        ClickCubes = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickPaint(bool enabled)
    {
        if (ClickPaint == enabled) return;
        ClickPaint = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetRestGlass(bool enabled)
    {
        if (RestGlass == enabled) return;
        RestGlass = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickScreen(bool enabled)
    {
        if (ClickScreen == enabled) return;
        ClickScreen = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickSound(bool enabled)
    {
        if (ClickSound == enabled) return;
        ClickSound = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickTone(ClickTone tone)
    {
        if (ClickTone == tone) return;
        ClickTone = tone;
        Save();
        Changed?.Invoke();
    }

    public static void SetCyberClick(CyberClickStyle style)
    {
        if (CyberClick == style) return;
        CyberClick = style;
        Save();
        Changed?.Invoke();
    }

    public static void SetGlassCyberClick(bool enabled)
    {
        if (GlassCyberClick == enabled) return;
        GlassCyberClick = enabled;
        Save();
        Changed?.Invoke();
    }

    internal static void PreviewCyberActive(CyberActiveStyle style) => CyberActive = style;

    public static void SetCyberActive(CyberActiveStyle style)
    {
        if (CyberActive == style) return;
        CyberActive = style;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickPalette(ClickPalette palette)
    {
        if (ClickPalette == palette) return;
        ClickPalette = palette;
        Save();
        Changed?.Invoke();
    }

    public static void SetClickSpeed(double speed)
    {
        speed = Math.Clamp(speed, 0.5, 2.0);
        if (Math.Abs(ClickSpeed - speed) < 0.001) return;
        ClickSpeed = speed;
        Save();
        Changed?.Invoke();
    }

    public static void SetDerezz(bool enabled)
    {
        if (Derezz == enabled) return;
        Derezz = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetDerezzCell(double cell)
    {
        cell = Math.Clamp(Math.Round(cell), 4, 24);
        if (Math.Abs(DerezzCell - cell) < 0.001) return;
        DerezzCell = cell;
        Save();
        Changed?.Invoke();
    }

    public static void SetSleep(SleepStyle style)
    {
        if (Sleep == style) return;
        Sleep = style;
        Save();
        Changed?.Invoke();
    }

    public static void SetWraithSmoke(SmokeStyle style)
    {
        if (WraithSmoke == style) return;
        WraithSmoke = style;
        Save();
        Changed?.Invoke();
    }

    public static void SetEdgeSmoke(SmokeStyle? style)
    {
        if (EdgeSmoke == style) return;
        EdgeSmoke = style;
        Save();
        Changed?.Invoke();
    }

    public static void SetDerezzSpeed(double speed)
    {
        speed = Math.Clamp(speed, 0.5, 2.0);
        if (Math.Abs(DerezzSpeed - speed) < 0.001) return;
        DerezzSpeed = speed;
        Save();
        Changed?.Invoke();
    }

    public static void SetMode(AuraColorMode mode)
    {
        if (Mode == mode)
        {
            return;
        }

        Mode = mode;
        Save();
        Changed?.Invoke();
    }

    public static void SetEffect(AuraEffect effect)
    {
        if (Effect == effect)
        {
            return;
        }

        Effect = effect;
        Save();
        Changed?.Invoke();
    }

    /// <summary>Shows an effect, and the sleep switched on, in a settings still without saving them (SettingsPreview).</summary>
    internal static void PreviewEffect(AuraEffect effect)
    {
        Effect = effect;
        Derezz = true;
    }

    public static void SetSpectralIntensity(double intensity)
    {
        intensity = Math.Clamp(intensity, 0.5, 2.5);
        if (Math.Abs(SpectralIntensity - intensity) < 0.01)
        {
            return;
        }

        SpectralIntensity = intensity;
        Save();
        Changed?.Invoke();
    }

    public static void SetPalette(int index)
    {
        index = Math.Clamp(index, 0, Palettes.Count - 1);
        if (PaletteIndex == index)
        {
            return;
        }

        PaletteIndex = index;
        Save();
        Changed?.Invoke();
    }

    public static Color[] GetColors(DockItemViewModel item)
    {
        if (GlassSettings.Cyber) return new[] { CyberLook.Current.Accent, CyberLook.Current.Strip, CyberLook.Current.Accent };

        if (Mode == AuraColorMode.Icon && item.Icon is not null)
        {
            var key = AppLauncher.ResolveTarget(item.App);
            if (!IconCache.TryGetValue(key, out var colors))
            {
                colors = IconService.GetIconColors(item.Icon, 3);
                IconCache[key] = colors;
            }

            return colors;
        }

        return Palettes[Math.Clamp(PaletteIndex, 0, Palettes.Count - 1)].Colors;
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            Floe.Core.Services.AtomicFile.WriteAllText(ConfigPath, JsonSerializer.Serialize(new Model
            {
                ClickEffect = ClickEffect,
                ClickSound = ClickSound,
                ClickScreen = ClickScreen,
                RestGlass = RestGlass,
                ClickPaint = ClickPaint,
                ClickCubes = ClickCubes,
                ClickTone = ClickTone.ToString(),
                CyberClick = CyberClick.ToString(),
                GlassCyberClick = GlassCyberClick,
                CyberActive = CyberActive.ToString(),
                ClickPalette = ClickPalette.ToString(),
                ClickSpeed = ClickSpeed,
                Derezz = Derezz,
                DerezzSpeed = DerezzSpeed,
                DerezzCell = DerezzCell,
                DerezzParticles = Sleep == SleepStyle.Particles,
                Sleep = Sleep.ToString(),
                WraithSmoke = WraithSmoke.ToString(),
                EdgeSmoke = EdgeSmoke?.ToString(),
                Mode = Mode.ToString(),
                Effect = Effect.ToString(),
                SpectralIntensity = SpectralIntensity,
                PaletteIndex = PaletteIndex,
            }));
        }
        catch
        {
            // settings persistence is best-effort
        }
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private sealed class Model
    {
        public bool ClickEffect { get; set; } = true;

        public bool ClickSound { get; set; } = true;

        public bool ClickScreen { get; set; }

        public bool RestGlass { get; set; } = true;

        public bool ClickPaint { get; set; }

        public bool ClickCubes { get; set; }

        public string ClickTone { get; set; } = nameof(global::Floe.App.Services.ClickTone.Dark);

        public string? CyberClick { get; set; }

        public bool GlassCyberClick { get; set; }

        public string? CyberActive { get; set; }

        public string ClickPalette { get; set; } = nameof(global::Floe.App.Services.ClickPalette.Clear);

        public double ClickSpeed { get; set; } = 1.0;

        public bool Derezz { get; set; } = true;

        public double DerezzSpeed { get; set; } = 1.0;

        public double DerezzCell { get; set; } = 6;

        public bool DerezzParticles { get; set; }

        public string? Sleep { get; set; }

        public string? WraithSmoke { get; set; }

        public string? EdgeSmoke { get; set; }

        public string Mode { get; set; } = nameof(AuraColorMode.Palette);

        public string Effect { get; set; } = nameof(AuraEffect.Glow);

        public double SpectralIntensity { get; set; } = 1.5;

        public int PaletteIndex { get; set; }
    }
}
