using Floe.App.Effects.Gpu;
using Floe.App.Services;
using Floe.Core.Services;

namespace Floe.Tests;

/// <summary>
/// A profile saved with a look that has since been taken out still loads: every other setting is kept, and the
/// look falls back the way it always has (stardust on the glass profile, Blackwall on the CP77 one).
/// </summary>
[Collection("SettingsProfile")]
public sealed class GlassSettingsTests : IDisposable
{
    private readonly string _appData = Path.Combine(Path.GetTempPath(), "floe-settings-tests-" + Guid.NewGuid().ToString("N"));

    public GlassSettingsTests() => Directory.CreateDirectory(_appData);

    public void Dispose()
    {
        Profiles.UseRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Product.Folder), Profiles.Cam);
        try { Directory.Delete(_appData, true); } catch { /* temp */ }
    }

    private void Save(string profile, string json)
    {
        Profiles.UseRoot(_appData, profile);
        var path = Profiles.File("glass.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    [Theory]
    [InlineData("Chladni")]
    [InlineData("TimeMachine")]
    [InlineData("Fireflies")]
    [InlineData("Ferrofluid")]
    [InlineData("Oled")]
    [InlineData("Led")]
    public void RemovedGlassLookFallsBackAndKeepsOtherSettings(string saved)
    {
        Save(Profiles.Cam, $$"""{"Visualizer":false,"VisualizerLook":"{{saved}}","Frost":12,"AutoCycleSeconds":120,"DockTint":0.4}""");

        GlassSettings.Load();

        Assert.Equal(VisualizerStyle.Stardust, GlassSettings.VisualizerLook);
        // the rest of the profile is untouched
        Assert.False(GlassSettings.Visualizer);
        Assert.Equal(12, GlassSettings.Frost);
        Assert.Equal(120, GlassSettings.AutoCycleSeconds);
        Assert.Equal(0.4, GlassSettings.DockTint);
    }

    [Theory]
    [InlineData("CyberCircuit")]
    [InlineData("CyberCollar")]
    [InlineData("CyberPulse")]
    [InlineData("CyberBlackwallCinder")]
    [InlineData("CyberBraindanceSuite")]
    [InlineData("CyberNeonGlass")]
    [InlineData("CyberRibbonGlass")]
    public void RemovedCyberLookFallsBackToBlackwallAndKeepsOtherSettings(string saved)
    {
        Save(Profiles.Cyber, $$"""{"Visualizer":false,"VisualizerLook":"{{saved}}","Frost":12,"AutoCycleSeconds":120,"DockTint":0.4}""");

        GlassSettings.Load();

        Assert.Equal(VisualizerStyle.CyberBlackwall, GlassSettings.VisualizerLook);
        Assert.False(GlassSettings.Visualizer);
        Assert.Equal(12, GlassSettings.Frost);
        Assert.Equal(120, GlassSettings.AutoCycleSeconds);
        Assert.Equal(0.4, GlassSettings.DockTint);
    }

    [Fact]
    public void RemovedLooksAreNotOfferedOrCycled()
    {
        // the names stay for old profiles, but nothing may advertise them: no catalog entry, no cyber list,
        // and the automatic round skips them
        var glass = new[] { VisualizerStyle.Chladni, VisualizerStyle.Oled, VisualizerStyle.Led, VisualizerStyle.TimeMachine, VisualizerStyle.Fireflies, VisualizerStyle.Ferrofluid };
        var cyber = new[]
        {
            VisualizerStyle.CyberCircuit, VisualizerStyle.CyberCollar, VisualizerStyle.CyberPulse,
            VisualizerStyle.CyberBlackwallCinder, VisualizerStyle.CyberBraindanceSuite,
            VisualizerStyle.CyberNeonGlass, VisualizerStyle.CyberRibbonGlass,
        };
        var round = GpuSceneCatalog.Round(cyber: false, _ => true);
        var cyberRound = GpuSceneCatalog.Round(cyber: true, _ => true);

        foreach (var look in glass)
        {
            Assert.False(GpuSceneCatalog.Has(look));
            Assert.True(GlassSettings.IsRetiredLook(look));
            Assert.DoesNotContain(look, round);
        }

        foreach (var look in cyber)
        {
            Assert.False(GpuSceneCatalog.Has(look));
            Assert.False(GlassSettings.IsCyberLook(look));
            Assert.True(GlassSettings.IsDroppedCyberLook(look));
            Assert.DoesNotContain(look, round);
            Assert.DoesNotContain(look, cyberRound);
        }

        // the looks that stay are still offered
        Assert.True(GpuSceneCatalog.Has(VisualizerStyle.CyberBlackwall));
        Assert.True(GpuSceneCatalog.Has(VisualizerStyle.CyberSamurai));
        Assert.True(GpuSceneCatalog.Has(VisualizerStyle.CyberQuadra));
        Assert.True(GpuSceneCatalog.Has(VisualizerStyle.CyberPhosphor));
        Assert.True(GpuSceneCatalog.Has(VisualizerStyle.CyberBrLances));
        Assert.Contains(VisualizerStyle.CyberBlackwall, cyberRound);
    }
}
