using Floe.App.Services;
using Floe.App.Services.Voice;

namespace Floe.Tests;

public class VoiceTests
{
    // the glass profile with its defaults: classic glass, dock on the bottom edge
    private static readonly IReadOnlyList<VoiceSetting> Settings =
        [.. VoiceCatalog.Build(), new VoiceSetting("Geri", "geri al") { Run = () => { } }, new VoiceSetting("Ayarlar", "ayarları aç") { Run = () => { } }];

    [Theory]
    [InlineData("Görselleştiriciyi kapat.", "Görselleştirici: Kapalı")]
    [InlineData("görselleştiriciyi gizle", "Görselleştirici: Kapalı")]
    [InlineData("Görselleştiriciyi Hologram yap.", "Görselleştirici: Hologram")]
    [InlineData("Yıldıztozu'nu aç", "Görselleştirici: Yıldız tozu")]
    [InlineData("Black Wall yap", "Görselleştirici: Blackwall")]
    [InlineData("Masaüstünü Blackwall yap", "Masaüstü sahnesi: Blackwall")]
    [InlineData("Sıradaki görsele geç", "Sıradaki görsel")]
    [InlineData("Dock'u sola al.", "Dock kenarı: Sol")]
    [InlineData("doku alta al", "Dock kenarı: Alt")]
    [InlineData("Dock'u otomatik gizle", "Dock'u otomatik gizle: Açık")]
    [InlineData("otomatik gizlemeyi kapat", "Dock'u otomatik gizle: Kapalı")]
    [InlineData("Windows görev çubuğunu göster", "Windows görev çubuğunu gizle: Kapalı")]
    [InlineData("Kenarı altın yap", "Kenar stili: Altın")]
    [InlineData("Dock ışığını prizma yap", "Dock içi ışık: Prizma")]
    [InlineData("Dock ışığını kapat", "Dock içi ışık: Kapalı")]
    [InlineData("Klavye ışıklarını kapat", "Klavye ışıkları: Kapalı")]
    [InlineData("Yüzeyi açık buz yap", "Yüzey: Açık buz")]
    [InlineData("Rengi mor yap", "Efekt rengi: Mor")]
    [InlineData("Dock rengini kırmızı yap", "Dock rengi: Kırmızı")]
    [InlineData("Dock rengini mor yap.", "Dock rengi: Mor")]
    [InlineData("Dock'un rengini mavi yap", "Dock rengi: Mavi")]
    [InlineData("Dock rengini sarı yap", "Dock rengi: Sarı")]
    [InlineData("Dock rengini gri yap", "Dock rengi: Gri")]
    [InlineData("Dock rengini sıfırla", "Dock rengi: Temanın rengi")]
    [InlineData("Toz rengini tek renk yap", "Toz rengi: Tek renk")]
    [InlineData("Efekt rengini altın yap", "Efekt rengi: Altın")]
    [InlineData("Dock ışığını kenar tüpü yap", "Dock içi ışık: Kenar tüpü")]
    [InlineData("Dock ışığını kenar ışığı yap", "Dock içi ışık: Kenar ışığı")]
    [InlineData("Dock kenarını gümüş yap", "Kenar stili: Gümüş")]
    [InlineData("Klavye ışıklarını spektrum yap", "Klavye modu: Spektrum")]
    [InlineData("Görev çubuğu modunu kapat", "Görev çubuğu modu: Dock")]
    [InlineData("Görev çubuğu modunu cam şerit yap", "Görev çubuğu modu: Cam şerit")]
    [InlineData("Görev çubuğunu kapat", "Windows görev çubuğunu gizle: Açık")]
    [InlineData("Görev çubuğunu aç", "Windows görev çubuğunu gizle: Kapalı")]
    [InlineData("Görev çubuğunu gizle", "Windows görev çubuğunu gizle: Açık")]
    [InlineData("Görev çubuğunu gizlemeyi kapat", "Windows görev çubuğunu gizle: Kapalı")]
    [InlineData("Tam ekranda gizlemeyi kapat", "Tam ekranda gizle: Kapalı")]
    [InlineData("Temayı Blade Runner yap", "Tema: Blade Runner")]
    [InlineData("Müzik yokken gizle", "Müzik yokken: Gizle")]
    [InlineData("İkon efektini neon yap", "İkon efekti: Neon")]
    [InlineData("Geri al", "Geri")]
    [InlineData("Ayarları aç", "Ayarlar")]
    public void FindsTheSetting(string said, string expected) => Assert.Equal(expected, VoiceGrammar.Find(said, Settings)?.Text);

    [Theory]
    [InlineData("Altyazı M.K.")]
    [InlineData("Bugün hava nasıl olacak?")]
    [InlineData("İzlediğiniz için teşekkür ederim.")]
    [InlineData("Yağmuru kapatma")]
    [InlineData("Dock")]
    [InlineData("Dock rengi")]
    // colours the dock does not offer: no other setting may take them
    [InlineData("Dock rengini altın yap")]
    [InlineData("Dock rengini neon yap")]
    [InlineData("Dock'un rengini kahverengi yap")]
    [InlineData("Dock rengini yüzde elli yap")]
    [InlineData("Görev çubuğu modunu aç")]
    [InlineData("")]
    public void LeavesEverythingElseAlone(string said) => Assert.Null(VoiceGrammar.Find(said, Settings));

    [Fact]
    public void AsksWhenTwoSettingsShareTheName()
    {
        var match = VoiceGrammar.Find("neon yap", Settings);
        Assert.NotNull(match);
        Assert.Null(match.Apply);
        Assert.Equal("İkon efekti / Toz rengi", match.Text);
    }

    [Theory]
    [InlineData("Yağmuru aç", 50)]
    [InlineData("Yağmur uaç.", 50)]
    [InlineData("Yağmuru kapat", 0)]
    [InlineData("Yağmuru %80 yap", 80)]
    [InlineData("yağmuru yüzde yirmi beş yap", 25)]
    [InlineData("Yağmuru biraz artır", 60)]
    [InlineData("Yağmuru yüzde 10 azalt", 30)]
    [InlineData("Yağmuru %80'e artır", 80)]
    [InlineData("yağmuru sonuna kadar aç", 100)]
    [InlineData("yağmuru yarıya indir", 50)]
    public void SetsALevel(string said, double expected)
    {
        double level = 40;
        var rain = new VoiceSetting("Yağmur", "yağmur") { Level = () => level, SetLevel = to => level = to, OnLevel = 50 };
        VoiceGrammar.Find(said, [rain])!.Apply!();
        Assert.Equal(expected, level);
    }

    [Theory]
    [InlineData("Ctrl+Alt+K", 3u, 0x4Bu)]
    [InlineData("win + shift + 7", 12u, 0x37u)]
    public void ReadsAShortcut(string text, uint modifiers, uint key)
    {
        Assert.True(VoiceSettings.TryParseHotkey(text, out var m, out var k));
        Assert.Equal((modifiers, key), (m, k));
    }

    [Theory]
    [InlineData("K")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Nope")]
    public void RefusesABrokenShortcut(string text) => Assert.False(VoiceSettings.TryParseHotkey(text, out _, out _));

    // seconds of (level) one after another; the answer is when the gate closed and whether it heard a voice
    private static (double At, bool Heard) Run(params (double Seconds, double Level)[] parts)
    {
        var gate = new SpeechGate();
        int chunk = 0;
        foreach (var (seconds, level) in parts)
        {
            for (int i = 0; i < seconds / SpeechGate.ChunkSeconds; i++)
            {
                chunk++;
                if (gate.Add(level * (1 + (.2 * (i % 3))))) return (chunk * SpeechGate.ChunkSeconds, gate.Heard);
            }
        }

        return (-1, gate.Heard);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.004)]
    [InlineData(.015)]
    public void StopsAfterThePauseThatFollowsTheVoice(double noise)
    {
        var (at, heard) = Run((.6, noise), (1.5, .1), (5, noise));
        Assert.True(heard);
        Assert.InRange(at, 2.9, 3.2);
    }

    [Fact]
    public void WaitsForAVoiceThatStartsAtOnce() => Assert.InRange(Run((1.2, .1), (5, .003)).At, 2, 2.4);

    [Fact]
    public void AKeyClickIsNoVoice()
    {
        var (at, heard) = Run((.2, .002), (.1, .2), (9, .002));
        Assert.False(heard);
        Assert.InRange(at, 4.9, 5.1);
    }
}
