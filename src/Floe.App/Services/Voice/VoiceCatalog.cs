using System.Windows.Media;
using Floe.App.Effects.Gpu;
using Floe.App.Windows;
using Floe.Core.Keys;
using Floe.Core.Models;
using Floe.Core.Services;

namespace Floe.App.Services.Voice;

/// <summary>
/// The settings that can be spoken of, under the names the settings window gives them. Only what the running profile and
/// layout offer is listed, so a voice command never sets something the window would not.
/// </summary>
public static class VoiceCatalog
{
    private static readonly (VisualizerStyle Look, string Label, string[] Names)[] Looks =
    [
        (VisualizerStyle.Hologram, "Hologram", ["Hologram"]),
        (VisualizerStyle.Stardust, "Yıldız tozu", ["Yıldız tozu"]),
        (VisualizerStyle.DustWave, "Toz dalgası", ["Toz dalgası"]),
        (VisualizerStyle.DustMilk, "Toz girdabı", ["Toz girdabı"]),
        (VisualizerStyle.Clouds, "Bulutlar", ["Bulutlar", "bulut"]),
        (VisualizerStyle.IonStorm, "İyon fırtınası", ["İyon fırtınası"]),
        (VisualizerStyle.Spectrogram, "Spektrogram", ["Spektrogram"]),
        (VisualizerStyle.CyberSignal, "Sinyal kaybı", ["Sinyal kaybı"]),
        (VisualizerStyle.CyberGlyph, "Harf taraması", ["Harf taraması"]),
        (VisualizerStyle.CyberRain, "Veri yağmuru", ["Veri yağmuru"]),
        (VisualizerStyle.CyberSamurai, "Samurai", ["Samurai", "samuray"]),
        (VisualizerStyle.CyberBlackwall, "Blackwall", ["Blackwall", "blekvol", "blakvol"]),
        (VisualizerStyle.CyberSandevistan, "Sandevistan", ["Sandevistan"]),
        (VisualizerStyle.CyberRedline, "Kızıl hat", ["Kızıl hat"]),
        (VisualizerStyle.CyberCantoDaemon, "Canto Daemon", ["Canto Daemon", "kanto"]),
        (VisualizerStyle.CyberStrands, "Tel Perde", ["Tel Perde"]),
        (VisualizerStyle.CyberQuadra, "Quadra", ["Quadra", "kuadra"]),
        (VisualizerStyle.CyberPhosphor, "Fosfor", ["Fosfor"]),
        (VisualizerStyle.CyberAirlock, "Hava kilidi", ["Hava kilidi"]),
        (VisualizerStyle.CyberBrHorizon, "BR Cam şişeler", ["cam şişe"]),
        (VisualizerStyle.CyberBrLightBands, "BR Işık bantları", ["ışık bant"]),
        (VisualizerStyle.CyberBrWarmColumns, "BR Sıcak sütunlar", ["sıcak sütun"]),
        (VisualizerStyle.CyberBrFrostPanels, "BR Buzlu panel", ["buzlu panel"]),
        (VisualizerStyle.CyberBrLedColumns, "BR LED sütunlar", ["led sütun"]),
        (VisualizerStyle.CyberBrBarcode, "BR Barkod", ["barkod"]),
        (VisualizerStyle.CyberBrLances, "BR Mızraklar", ["mızrak"]),
        (VisualizerStyle.CyberBrGreenOrbs, "BR Yeşil küreler", ["yeşil küre"]),
        (VisualizerStyle.CyberBrSmokeColumns, "BR Duman sütunları", ["duman sütun"]),
        (VisualizerStyle.CyberBrScanColumns, "BR Tarama sütunları", ["tarama sütun"]),
        (VisualizerStyle.CyberBrSolarFlare, "BR Güneş parlaması", ["güneş parla"]),
    ];

    private static readonly (string Label, string Hex, string[] Names)[] DockColours =
    [
        ("Kırmızı", "#D92B2B", ["kırmızı"]), ("Turuncu", "#F07A1E", ["turuncu"]), ("Sarı", "#F2C81E", ["sarı"]), ("Yeşil", "#2FAE5B", ["yeşil"]),
        ("Turkuaz", "#22B8C4", ["turkuaz"]), ("Mavi", "#2F6FE0", ["mavi"]), ("Lacivert", "#1B2A6B", ["lacivert"]), ("Mor", "#7A3FD0", ["mor"]),
        ("Pembe", "#E8569A", ["pembe"]), ("Beyaz", "#F2F2F2", ["beyaz"]), ("Siyah", "#101012", ["siyah"]), ("Gri", "#7C7F87", ["gri"]),
    ];

    public static IReadOnlyList<VoiceSetting> Build()
    {
        bool cyber = GlassSettings.Cyber;
        var list = new List<VoiceSetting>
        {
            Toggle("Görselleştirici", () => GlassSettings.Visualizer, GlassSettings.SetVisualizer, "görselleştirici", "görsel", "müzik efekti"),
            Pick("Görselleştirici", () => GlassSettings.VisualizerLook, PickLook, Offered(), "görselleştirici", "görsel"),
            new("Sıradaki görsel", "sıradaki görsel", "sonraki görsel", "başka görsel", "görseli değiştir", "görselleştiriciyi değiştir")
            {
                Run = NextLook, Snapshot = Back(() => GlassSettings.VisualizerLook, GlassSettings.SetVisualizerLook),
            },
            Toggle("Otomatik geçiş", () => GlassSettings.AutoCycle, GlassSettings.SetAutoCycle, "otomatik geçiş"),
            Pick("Müzik yokken", () => GlassSettings.IdleShow, GlassSettings.SetIdleShow,
                [(IdleShow.Animation, "Ekran koruyucu", ["ekran koruyucu", "animasyon"]), (IdleShow.Off, "Gizle", ["gizle", "kapat"])],
                "müzik yokken", "müzik çalmazken", "boşta") with { NeedsName = true },
            Toggle("Masaüstü sahnesi", () => GlassSettings.StrandWallpaper, GlassSettings.SetStrandWallpaper, "masaüstü sahnesi", "masaüstü"),
            Pick("Masaüstü sahnesi", () => GlassSettings.DesktopScene, GlassSettings.SetDesktopScene,
                [("Strands", "Tel perde", ["tel perde"]), ("Blackwall", "Blackwall", ["blackwall", "blekvol"]), ("Relic", "Relic", ["relic", "relik"])],
                "masaüstü sahnesi", "masaüstü") with { NeedsName = true },
            Pick("Dock kenarı", () => DockSettings.Edge, DockSettings.SetEdge,
                [(DockEdge.Bottom, "Alt", ["alt", "aşağı"]), (DockEdge.Top, "Üst", ["üst", "yukarı"]), (DockEdge.Left, "Sol", ["sol"]), (DockEdge.Right, "Sağ", ["sağ"])],
                "dock", "dock kenarı") with { NeedsName = true },
            Range("Dock boyutu", () => DockSettings.Scale * 100, percent => DockSettings.SetScale(percent / 100), null, "dock boyutu", "dock"),
            Toggle("İmleç uzaktayken küçül", () => GlassSettings.Shrink, GlassSettings.SetShrink, "imleç uzaktayken küçül", "küçülme"),
            Toggle("Dock'u otomatik gizle", () => DockSettings.AutoHide, DockSettings.SetAutoHide, "otomatik gizle") with { Hides = true },
            Toggle("Tam ekranda gizle", () => DockSettings.HideOnFullscreen, DockSettings.SetHideOnFullscreen, "tam ekran") with { Hides = true },
            Toggle("Windows görev çubuğunu gizle", () => DockSettings.HideWindowsTaskbar, DockSettings.SetHideWindowsTaskbar, "görev çubuğu", "windows görev çubuğu") with { Hides = true, NamesTheHidden = true },
            Toggle("AI mesajları", () => DockSettings.AiMessages, DockSettings.SetAiMessages, "ai mesajları", "yapay zeka mesajları", "mesajlar"),
            Toggle("Uyku efekti", () => AuraSettings.Derezz, AuraSettings.SetDerezz, "uyku efekti", "uyku", "uyuma"),
            Toggle("Tıklama efekti", () => AuraSettings.ClickEffect, AuraSettings.SetClickEffect, "tıklama efekti", "tıklama"),
            Toggle("Klavye ışıkları", () => KeysSettings.Load().On, on => (KeysSettings.Load() with { On = on }).Save(), "klavye ışıkları", "klavye"),
            Pick("Klavye modu", () => KeysSettings.Load().Mode, mode => (KeysSettings.Load() with { Mode = mode }).Save(),
                [(KeysSettings.Mirror, "Ayna", ["ayna"]), (KeysSettings.Spectrum, "Spektrum", ["spektrum"]), (KeysSettings.Pixel, "Piksel", ["piksel"])],
                "klavye", "klavye modu") with { NeedsName = true },
            Pick("Performans", () => Performance.Mode, Performance.SetMode,
                [(PerformanceMode.Auto, "Otomatik", ["otomatik"]), (PerformanceMode.Quality, "Kalite", ["kalite"]), (PerformanceMode.Smooth, "Akıcılık", ["akıcı"])],
                "performans") with { NeedsName = true },
            Pick("Dil", () => GlassSettings.Language, GlassSettings.SetLanguage,
                [(AppLanguage.Turkish, "Türkçe", ["türkçe"]), (AppLanguage.English, "English", ["ingilizce"]), (AppLanguage.Auto, "Otomatik", ["otomatik"])],
                "dil", "dili") with { NeedsName = true },
            new("Tema", "tema")
            {
                Choices =
                [
                    Theme("Cam", Profiles.Cam, "cam tema", "normal tema", "temayı cam"),
                    Theme("CP77", Profiles.Cyber, "cyberpunk", "siberpunk", "cp77", "saybırpank"),
                    Theme("Blade Runner", Profiles.Br, "blade runner", "bleyd ranır"),
                ],
            },
        };

        if (DockSettings.Edge == DockEdge.Bottom)
        {
            list.Add(Pick("Görev çubuğu modu", () => DockSettings.Taskbar, DockSettings.SetTaskbar,
                [(TaskbarLayout.Off, "Dock", ["dock"]), (TaskbarLayout.Strip, "Cam şerit", ["cam şerit", "şerit"]), (TaskbarLayout.Crown, "Taç", ["taç"])],
                "görev çubuğu modu", "görev çubuğu") with { NeedsName = true, OwnsName = true });
        }

        if (cyber)
        {
            list.Add(Toggle("Tıklama sesi", () => AuraSettings.ClickSound, AuraSettings.SetClickSound, "tıklama sesi"));
            list.Add(Toggle("Film greni", () => GlassSettings.FilmGrain, GlassSettings.SetFilmGrain, "film greni", "gren"));
            return list;
        }

        list.Add(Range("Yağmur", () => GlassSettings.Rain * 100, percent => GlassSettings.SetRain(percent / 100), 50, "yağmur"));
        if (GlassSettings.Surface == DockSurface.Classic)
        {
            list.Add(Range("Cam buzu", () => GlassSettings.Frost / 30 * 100, percent => GlassSettings.SetFrost(percent * 30 / 100), 15, "cam buzu", "buzlanma", "bulanıklık", "buğu"));
        }

        list.Add(Pick("Dock içi ışık", () => GlassSettings.DockLight, GlassSettings.SetDockLight,
            [
                (DockLight.Off, "Kapalı", ["kapalı"]), (DockLight.Liquid, "Sıvı", ["sıvı"]), (DockLight.Masses, "Sıcak kütleler", ["sıcak kütle"]),
                (DockLight.Fluted, "Yivli cam", ["yivli cam", "yivli"]), (DockLight.Prism, "Prizma", ["prizma"]),
                (DockLight.Bounce, "Seken ışın", ["seken ışın"]), (DockLight.Crystal, "Kristal yüzler", ["kristal yüzler", "kristal"]), (DockLight.Caustic, "Su yansıması", ["su yansıması"]),
                (DockLight.Film, "Sabun zarı", ["sabun zarı", "sabun"]), (DockLight.Columns, "Tayf sütunları", ["tayf sütunları", "tayf"]), (DockLight.Drops, "Damla halkaları", ["damla halkaları"]),
                (DockLight.Embers, "Kor", ["kor"]),
                (DockLight.Blinds, "Panjur", ["panjur"]), (DockLight.Rim, "Kenar ışığı", ["kenar ışığı"]),
                (DockLight.PillarsEdge, "Kenarlı sütunlar", ["kenarlı sütunlar"]), (DockLight.Ribbon, "Işık şeridi", ["ışık şeridi"]),
                (DockLight.Neon, "Neon tüp", ["neon tüp"]), (DockLight.Tube, "Kenar tüpü", ["kenar tüpü"]), (DockLight.Dunes, "Çöl", ["çöl"]), (DockLight.Room, "Işık odası", ["ışık odası"]),
                (DockLight.Wires, "Akkor teller", ["akkor teller", "akkor"]), (DockLight.Shadows, "Renkli gölgeler", ["renkli gölgeler"]),
                (DockLight.Layers, "Işık katmanları", ["ışık katmanları"]),
            ],
            "dock içi ışık", "dock ışığı", "iç ışık", "ışık"));
        list.Add(Pick("Dock kenarı dumanı", () => AuraSettings.EdgeSmoke ?? 0, smoke => AuraSettings.SetEdgeSmoke(smoke == 0 ? null : smoke),
            [((SmokeStyle)0, "Kapalı", ["kapalı"]), (SmokeStyle.Wind, "Rüzgâr", ["rüzgar"]), (SmokeStyle.Ring, "Yüzük", ["yüzük"]), (SmokeStyle.Eye, "Göz", ["göz"])],
            "dock kenarı dumanı", "kenar dumanı", "dock dumanı") with { NeedsName = true });
        if (GlassSettings.DockLight == DockLight.Tube)
        {
            list.Add(Pick("Tüpün rengi", () => GlassSettings.NeonTint, GlassSettings.SetNeonTint,
                [
                    (NeonTint.Flow, "Geçişli", ["geçişli"]), (NeonTint.Pink, "Pembe", ["pembe"]), (NeonTint.Red, "Kırmızı", ["kırmızı"]),
                    (NeonTint.Amber, "Kehribar", ["kehribar", "turuncu"]), (NeonTint.Green, "Yeşil", ["yeşil"]), (NeonTint.Cyan, "Turkuaz", ["turkuaz"]),
                    (NeonTint.Blue, "Mavi", ["mavi"]), (NeonTint.Violet, "Mor", ["mor"]), (NeonTint.White, "Beyaz", ["beyaz"]),
                ],
                "tüp rengi", "tüpün rengi", "neon rengi") with { NeedsName = true });
        }

        list.Add(Pick("Yüzey", () => GlassSettings.Surface, GlassSettings.SetSurface,
            [
                (DockSurface.Classic, "Klasik cam", ["klasik cam", "klasik"]), (DockSurface.Mica, "Mat cam", ["mat cam", "mat"]), (DockSurface.Frost, "Açık buz", ["açık buz"]),
                (DockSurface.Graphite, "Grafit", ["grafit"]), (DockSurface.Floating, "Tabansız", ["tabansız"]),
            ],
            "yüzey"));
        list.Add(Pick("Kenar stili", () => GlassSettings.Rim, GlassSettings.SetRim,
            [(RimStyle.Plain, "Sade", ["sade"]), (RimStyle.MetalSilver, "Gümüş", ["gümüş"]), (RimStyle.MetalGold, "Altın", ["altın"]), (RimStyle.MetalChromatic, "Renkli", ["renkli"])],
            "kenar stili", "kenar") with { NeedsName = true });
        list.Add(Pick("İkon çıkıntısı", () => GlassSettings.Bulge, GlassSettings.SetBulge,
            [(BulgeStyle.Soft, "Yumuşak", ["yumuşak"]), (BulgeStyle.Pedestal, "Kaide", ["kaide"]), (BulgeStyle.Flat, "Düz", ["düz"])],
            "ikon çıkıntısı", "çıkıntı") with { NeedsName = true });
        list.Add(Pick("İkon efekti", () => AuraSettings.Effect, AuraSettings.SetEffect,
            [
                (AuraEffect.Glow, "Işıltı", ["ışıltı"]), (AuraEffect.Burst, "Hayalet", ["hayalet"]), (AuraEffect.Neon, "Neon", ["neon"]), (AuraEffect.Glass, "Sıvı cam", ["sıvı cam"]),
                (AuraEffect.Aurora, "Aurora", ["aurora"]), (AuraEffect.Rain, "Yağmurda neon", ["yağmurda neon"]), (AuraEffect.LightCycle, "Işık motoru", ["ışık motoru"]),
                (AuraEffect.Wraith, "Gölge dünya", ["gölge dünya"]), (AuraEffect.Esper, "Esper", ["esper"]), (AuraEffect.Multiverse, "Çoklu evren", ["çoklu evren"]),
                (AuraEffect.WarmMass, "Sıcak kütle", ["ikon sıcak kütle"]), (AuraEffect.LightLayers, "Işık katmanları", ["ikon ışık katmanları"]),
            ],
            "ikon efekti", "aktif ikon", "ikon"));
        list.Add(Pick("Gölge dünya dumanı", () => AuraSettings.WraithSmoke, AuraSettings.SetWraithSmoke,
            [(SmokeStyle.Wind, "Rüzgâr", ["rüzgar"]), (SmokeStyle.Ring, "Yüzük", ["yüzük"]), (SmokeStyle.Eye, "Göz", ["göz"])],
            "gölge dünya dumanı", "ikon dumanı") with { NeedsName = true });
        list.Add(Pick("Uyku stili", () => AuraSettings.Sleep, AuraSettings.SetSleep,
            [
                (SleepStyle.Cubes, "Küpler", ["küpler", "küp"]), (SleepStyle.Particles, "Parçacık", ["parçacık"]), (SleepStyle.SmokeWind, "Duman: Rüzgâr", ["rüzgar"]),
                (SleepStyle.SmokeRing, "Duman: Yüzük", ["yüzük"]), (SleepStyle.SmokeEye, "Duman: Göz", ["göz"]),
            ],
            "uyku stili") with { NeedsName = true });
        list.Add(Pick("Efekt rengi", () => GlassSettings.HologramTint, GlassSettings.SetHologramTint,
            [
                (HologramColor.Blue, "Mavi", ["mavi"]), (HologramColor.Cyan, "Turkuaz", ["turkuaz"]), (HologramColor.Violet, "Mor", ["mor"]), (HologramColor.Pink, "Pembe", ["pembe"]),
                (HologramColor.Gold, "Altın", ["altın"]), (HologramColor.Green, "Yeşil", ["yeşil"]), (HologramColor.White, "Beyaz", ["beyaz"]),
            ],
            "efekt rengi", "görselleştirici rengi", "görsel rengi", "renk"));
        list.Add(Pick("Toz rengi", () => GlassSettings.DustColors, GlassSettings.SetDustColors,
            [
                (DustPalette.Tint, "Tek renk", ["tek renk"]), (DustPalette.Sunset, "Gün batımı", ["gün batımı"]), (DustPalette.Aurora, "Kuzey ışıkları", ["kuzey ışıkları"]),
                (DustPalette.Ocean, "Okyanus", ["okyanus"]), (DustPalette.Neon, "Neon", ["neon"]), (DustPalette.Rainbow, "Gökkuşağı", ["gökkuşağı"]), (DustPalette.Silk, "İpek", ["ipek"]),
            ],
            "toz rengi", "renk paleti", "renk"));
        if (!GlassSettings.Cyber)
        {
            list.Add(Pick("Albüm kapağı", () => GlassSettings.Cover, GlassSettings.SetCover,
                [
                    (Effects.Cover.CoverStyle.Classic, "Klasik", ["klasik"]), (Effects.Cover.CoverStyle.Crystal, "Kristal blok", ["kristal blok", "kristal"]),
                    (Effects.Cover.CoverStyle.Record, "Işık plağı", ["ışık plağı", "plak"]),
                ],
                "albüm kapağı", "kapak") with { NeedsName = true });
        }

        list.Add(Pick("Şarkı girişi", () => GlassSettings.Intro, GlassSettings.SetIntro,
            [(NowPlayingIntro.Drop, "Damla", ["damla"]), (NowPlayingIntro.Cubes, "Küpler", ["küp"]), (NowPlayingIntro.Dust, "Toz", ["toz"]),
                (NowPlayingIntro.Beam, "Işık huzmesi", ["ışık huzmesi", "huzme"]), (NowPlayingIntro.Edge, "Kenar akımı", ["kenar akımı", "akım"]),
                (NowPlayingIntro.Record, "Yuvarlanan plak", ["yuvarlanan plak", "plak"])],
            "şarkı girişi", "şarkı") with { NeedsName = true });
        list.Add(new VoiceSetting("Dock rengi", "dock rengi")
        {
            NeedsName = true,
            OwnsName = true,
            Snapshot = Back(() => GlassSettings.DockColor, GlassSettings.SetDockColor),
            Choices =
            [
                new VoiceChoice("Temanın rengi", () => GlassSettings.SetDockColor(null), "sıfırla", "kendi", "varsayılan") { IsOff = true },
                .. DockColours.Select(colour => new VoiceChoice(colour.Label,
                    () => GlassSettings.SetDockColor((Color)ColorConverter.ConvertFromString(colour.Hex)), colour.Names)),
            ],
        });
        return list;
    }

    private static (VisualizerStyle, string, string[])[] Offered() => Looks.Where(entry =>
        (!GlassSettings.Cyber || GlassSettings.IsCyberLook(entry.Look))
        && !GlassSettings.IsDroppedCyberLook(entry.Look) && !GlassSettings.IsRetiredLook(entry.Look)
        && (!DockSettings.TaskbarOn || VisualizerWindow.FitsTaskbar(entry.Look))).ToArray();

    // a look asked for by name is meant to be seen: it brings the visualizer on if it was off
    private static void PickLook(VisualizerStyle look)
    {
        GlassSettings.SetVisualizerLook(look);
        GlassSettings.SetVisualizer(true);
    }

    private static void NextLook()
    {
        var looks = Offered();
        if (looks.Length == 0) return;
        int now = Array.FindIndex(looks, entry => entry.Item1 == GlassSettings.VisualizerLook);
        PickLook(looks[(now + 1) % looks.Length].Item1);
    }

    // the profiles are separate runs of the dock: the card gets a moment to say so before the restart
    private static VoiceChoice Theme(string label, string profile, params string[] names) => new(label, async () =>
    {
        if (Profiles.Active == profile) return;
        await Task.Delay(1100);
        App.SwitchProfile(profile, profile == Profiles.Cam ? nameof(DockTheme.None) : null);
    }, names);

    private static VoiceSetting Toggle(string label, Func<bool> get, Action<bool> set, params string[] names)
        => new(label, names) { Switch = set, Snapshot = Back(get, set) };

    private static VoiceSetting Range(string label, Func<double> get, Action<double> set, double? usual, params string[] names)
        => new(label, names) { Level = get, SetLevel = set, OnLevel = usual, Snapshot = Back(get, set) };

    private static VoiceSetting Pick<T>(string label, Func<T> get, Action<T> set, (T Value, string Label, string[] Names)[] choices, params string[] names)
        => new(label, names)
        {
            Snapshot = Back(get, set),
            Choices = choices.Select(choice => new VoiceChoice(choice.Label, () => set(choice.Value), choice.Names)
            {
                // the taskbar mode's off is the plain dock
                IsOff = choice.Label is "Kapalı" or "Gizle" || choice.Value is TaskbarLayout.Off,
            }).ToList(),
        };

    private static Func<Action> Back<T>(Func<T> get, Action<T> set) => () =>
    {
        var before = get();
        return () => set(before);
    };
}
