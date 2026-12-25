using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.Cover;
using Floe.App.Effects.MetalRim;

namespace Floe.App.Effects.SongIntro;

/// <summary>The parts of SongIntro.hlsl; the values are its INTRO_PART.</summary>
internal enum SongIntroPart
{
    Beam = 1,
    Edge = 2,
    Record = 3,

    /// <summary>The cover the others lay down, on its way to where the card shows it.</summary>
    Cover = 4,
}

/// <summary>One way the song card arrives in the dock (SongIntro.hlsl).</summary>
internal sealed class SongIntroEffect : ShaderEffect
{
    private static readonly Dictionary<SongIntroPart, PixelShader?> Shaders = new();

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(SongIntroEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public static readonly DependencyProperty SoftArtProperty = Picture(nameof(SoftArt), 1);
    public Brush SoftArt { get => (Brush)GetValue(SoftArtProperty); set => SetValue(SoftArtProperty, value); }
    public static readonly DependencyProperty SharpArtProperty = Picture(nameof(SharpArt), 2);
    public Brush SharpArt { get => (Brush)GetValue(SharpArtProperty); set => SetValue(SharpArtProperty, value); }
    public static readonly DependencyProperty NoiseProperty = Picture(nameof(Noise), 3);
    public Brush Noise { get => (Brush)GetValue(NoiseProperty); set => SetValue(NoiseProperty, value); }

    /// <summary>The layer's size and the slot's middle on it (DIP).</summary>
    public static readonly DependencyProperty FrameProperty = Register(nameof(Frame), new Point4D(400, 400, 200, 354), 0);
    public Point4D Frame { get => (Point4D)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    /// <summary>Seconds, how wide the slot is open, how large the dock is drawn, -1 for a dock along the top.</summary>
    public static readonly DependencyProperty StateProperty = Register(nameof(State), new Point4D(0, 0, 1, 1), 1);
    public Point4D State { get => (Point4D)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    /// <summary>The dock's ends measured from the slot's middle, its height, and the slot's full width.</summary>
    public static readonly DependencyProperty DockProperty = Register(nameof(Dock), new Point4D(-600, 480, 68, 296), 2);
    public Point4D Dock { get => (Point4D)GetValue(DockProperty); set => SetValue(DockProperty, value); }
    public static readonly DependencyProperty MeanProperty = Register(nameof(Mean), Colors.Gray, 3);
    public Color Mean { get => (Color)GetValue(MeanProperty); set => SetValue(MeanProperty, value); }


    /// <summary>The intro, the card's cover look, that cover's middle from the slot's, and when the picture goes there (seconds).</summary>
    public static readonly DependencyProperty CastProperty = Register(nameof(Cast), new Point4D(1, 0, -119, 1.9), 4);
    public Point4D Cast { get => (Point4D)GetValue(CastProperty); set => SetValue(CastProperty, value); }

    internal SongIntroEffect(SongIntroPart part)
    {
        PixelShader = Shader(part);
        Noise = CoverArt.Noise;
        foreach (var property in new[] { InputProperty, SoftArtProperty, SharpArtProperty, NoiseProperty, FrameProperty, StateProperty, DockProperty, MeanProperty, CastProperty })
            UpdateShaderValue(property);
    }

    internal static bool IsAvailable(SongIntroPart part) => Shader(part) is not null && Shader(SongIntroPart.Cover) is not null;

    private static PixelShader? Shader(SongIntroPart part)
    {
        if (Shaders.TryGetValue(part, out var made)) return made;
        PixelShader? shader = null;
        try
        {
            using var resource = typeof(SongIntroEffect).Assembly.GetManifestResourceStream("Floe.SongIntro.hlsl")
                ?? throw new InvalidOperationException("Embedded SongIntro.hlsl was not found.");
            using var reader = new StreamReader(resource);
            var source = $"#define INTRO_PART {(int)part}\n" + reader.ReadToEnd();
            shader = new PixelShader();
            using var stream = new MemoryStream(ShaderCompiler.CompileBytes(Encoding.UTF8.GetBytes(source), "ps_3_0"), writable: false);
            shader.SetStreamSource(stream);
            shader.Freeze();
        }
        catch (Exception ex)
        {
            shader = null;
            ShaderCompiler.Log($"Song intro {part} disabled: {ex.Message}");
        }

        return Shaders[part] = shader;
    }

    private static DependencyProperty Picture(string name, int register) =>
        RegisterPixelShaderSamplerProperty(name, typeof(SongIntroEffect), register, SamplingMode.Bilinear);

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(SongIntroEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
