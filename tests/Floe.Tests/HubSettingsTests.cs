using Floe.App.Services;

namespace Floe.Tests;

public class HubSettingsTests
{
    [Theory]
    [InlineData("yağmur", "Yağmur Işık ve hava", true)]
    [InlineData("ışığı", "Dock içi ışık", true)]
    [InlineData("rengi", "Kenar rengi", true)]
    [InlineData("dock'u gizle", "Dock'u otomatik gizle", true)]
    [InlineData("YAGMUR aç", "Yağmur", true)]
    [InlineData("görünümü", "Görünüm", true)]
    [InlineData("yağmur çöl", "Yağmur", false)]
    [InlineData("quadra", "Görselleştirici stili", false)]
    public void SearchFindsTurkishWords(string asked, string words, bool expected) =>
        Assert.Equal(expected, HubSearch.Matches(HubSearch.Query(asked), HubSearch.Words(words)));

    [Fact]
    public void AVerbAloneIsStillAWord() => Assert.Equal(["kapat"], HubSearch.Query("kapat"));

    [Fact]
    public void NothingTypedIsNoSearch() => Assert.Empty(HubSearch.Query("  "));

    [Fact]
    public void ScenesSurviveTheFile()
    {
        var state = new HubSettings { Small = true, Current = 0, Pins = { "RainSlider" } };
        state.Scenes.Add(new HubScene { Name = "Gece", Values = { ["RainSlider"] = "0.5" } });
        var back = HubSettings.Parse(state.ToJson())!;
        Assert.True(back.Small);
        Assert.Equal(["RainSlider"], back.Pins);
        Assert.Equal("0.5", back.Scenes[0].Values["RainSlider"]);
        Assert.Equal(0, back.Current);
    }

    [Fact]
    public void ASceneWithARemovedLookGetsStardust()
    {
        var state = HubSettings.Parse("""{"Scenes":[{"Name":"Gece","Note":"Ateşböcekleri, kor, yağmur","Values":{"VisualizerLook":"VisualizerLookFireflies"}}]}""")!;
        Assert.Equal("VisualizerLookStardust", state.Scenes[0].Values["VisualizerLook"]);
        Assert.Equal("Yıldız tozu, kor, yağmur", state.Scenes[0].Note);
    }

    [Fact]
    public void ABrokenFileIsRepaired()
    {
        var state = HubSettings.Parse("""{"Pins":null,"Scenes":[null,{"Name":"x","Values":null}],"Current":7}""")!;
        Assert.Empty(state.Pins);
        Assert.Empty(state.Scenes);
        Assert.Equal(-1, state.Current);
    }

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(2, 2, -1)]
    [InlineData(2, 0, 0)]
    public void RemovingASceneKeepsTheRightOneCurrent(int removed, int current, int expected)
    {
        var state = new HubSettings { Current = current };
        for (var i = 0; i < 3; i++) state.Scenes.Add(new HubScene { Name = i.ToString() });
        state.RemoveScene(removed);
        Assert.Equal(expected, state.Current);
        Assert.Equal(2, state.Scenes.Count);
    }
}
