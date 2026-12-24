using Floe.Core.Services;

namespace Floe.Tests;

/// <summary>
/// The dock reads its pixel shaders precompiled; one edited without rerunning tools/compile-shaders.py would be
/// compiled on the UI thread again, which froze the dock for seconds at every start.
/// </summary>
public sealed class ShaderCacheTests
{
    [Theory]
    [InlineData("ActiveIcon/ActiveIcon.hlsl", "ps_3_0")]
    [InlineData("ActiveIcon/ClickGlass.hlsl", "ps_3_0")]
    [InlineData("ActiveIcon/ClickPaint.hlsl", "ps_3_0")]
    [InlineData("Chromatic/Chromatic.hlsl", "ps_2_0")]
    [InlineData("Glass/DozeGhost.hlsl", "ps_3_0")]
    [InlineData("Glass/DropLens.hlsl", "ps_3_0")]
    [InlineData("Glass/LiquidGlass.hlsl", "ps_3_0")]
    [InlineData("MetalRim/MetalRim.hlsl", "ps_3_0")]
    [InlineData("Visualizer/LedScreen.hlsl", "ps_3_0")]
    [InlineData("Visualizer/LedScreen.hlsl", "ps_2_0")]
    public void Shader_is_prebuilt_for_its_current_source(string file, string target)
    {
        var effects = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects");
        var key = ShaderKey.For(File.ReadAllBytes(Path.Combine(effects, file)), target);
        Assert.True(File.Exists(Path.Combine(effects, "ShaderCache", key + ".cso")),
            $"{file} {target} changed: run python tools/compile-shaders.py");
    }

    [Fact]
    public void Every_icon_study_is_prebuilt()
    {
        // IconLab.Source: Lab.Head + the study + Lab.Foot, run as ps_3_0. A missing one is compiled on the UI thread
        // the first time a theme picks it (Rohan's Dawn froze the dock for up to 24 s).
        var lab = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects", "ActiveIcon", "Lab");
        var cache = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects", "ShaderCache");
        var head = File.ReadAllText(Path.Combine(lab, "Lab.Head.hlsl"));
        var foot = File.ReadAllText(Path.Combine(lab, "Lab.Foot.hlsl"));
        var studies = Directory.GetFiles(lab, "*.hlsl").Where(f => !Path.GetFileName(f).StartsWith("Lab.")).ToList();
        Assert.NotEmpty(studies);
        foreach (var study in studies)
        {
            foreach (var text in Styled(head + "\n" + File.ReadAllText(study) + "\n" + foot))
            {
                Assert.True(File.Exists(Path.Combine(cache, ShaderKey.For(System.Text.Encoding.UTF8.GetBytes(text), "ps_3_0") + ".cso")),
                    $"{Path.GetFileName(study)} changed: run python tools/compile-shaders.py");
            }
        }
    }

    [Fact]
    public void Every_smoke_is_prebuilt()
    {
        var effects = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects");
        var styles = Styled(File.ReadAllText(Path.Combine(effects, "Derezz", "Smoke.hlsl"))).ToList();
        Assert.Equal(3, styles.Count);
        foreach (var text in styles)
        {
            Assert.True(File.Exists(Path.Combine(effects, "ShaderCache", ShaderKey.For(System.Text.Encoding.UTF8.GetBytes(text), "ps_3_0") + ".cso")),
                "Smoke.hlsl changed: run python tools/compile-shaders.py");
        }
    }

    [Fact]
    public void Every_part_of_the_cover_is_prebuilt()
    {
        var effects = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects");
        var source = File.ReadAllText(Path.Combine(effects, "Cover", "Cover.hlsl"));
        foreach (int part in Enumerable.Range(1, 4))
        {
            var key = ShaderKey.For(System.Text.Encoding.UTF8.GetBytes($"#define COVER_PART {part}\n" + source), "ps_3_0");
            Assert.True(File.Exists(Path.Combine(effects, "ShaderCache", key + ".cso")), "Cover.hlsl changed: run python tools/compile-shaders.py");
        }
    }

    [Fact]
    public void Every_song_intro_is_prebuilt()
    {
        var effects = Path.Combine(RepoRoot(), "src", "Floe.App", "Effects");
        var source = File.ReadAllText(Path.Combine(effects, "SongIntro", "SongIntro.hlsl"));
        foreach (int part in Enumerable.Range(1, 4))
        {
            var key = ShaderKey.For(System.Text.Encoding.UTF8.GetBytes($"#define INTRO_PART {part}\n" + source), "ps_3_0");
            Assert.True(File.Exists(Path.Combine(effects, "ShaderCache", key + ".cso")), "SongIntro.hlsl changed: run python tools/compile-shaders.py");
        }
    }

    // a shader with a SMOKE_STYLE is built once per style, the define in front
    private static IEnumerable<string> Styled(string source) =>
        source.Contains("SMOKE_STYLE") ? Enumerable.Range(1, 3).Select(n => $"#define SMOKE_STYLE {n}\n" + source) : [source];

    [Fact]
    public void Key_ignores_line_endings()
    {
        Assert.Equal(ShaderKey.For("a\r\nb"u8.ToArray(), "ps_3_0"), ShaderKey.For("a\nb"u8.ToArray(), "ps_3_0"));
        Assert.NotEqual(ShaderKey.For("a\nb"u8.ToArray(), "ps_3_0"), ShaderKey.For("a\nb"u8.ToArray(), "ps_2_0"));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Floe.App"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }
}
