using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.MetalRim;

namespace Floe.App.Effects.Cover;

/// <summary>The parts of Cover.hlsl; the values are its COVER_PART.</summary>
internal enum CoverPart
{
    Light = 1,
    Block = 2,
    Grooves = 3,
    Label = 4,
}

/// <summary>One part of the song card's cover (Cover.hlsl); all parts share the same inputs.</summary>
internal sealed class CoverEffect : ShaderEffect
{
    private static readonly Dictionary<CoverPart, PixelShader?> Shaders = new();

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(CoverEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public static readonly DependencyProperty SoftAProperty = Picture(nameof(SoftA), 1);
    public Brush SoftA { get => (Brush)GetValue(SoftAProperty); set => SetValue(SoftAProperty, value); }
    public static readonly DependencyProperty SoftBProperty = Picture(nameof(SoftB), 2);
    public Brush SoftB { get => (Brush)GetValue(SoftBProperty); set => SetValue(SoftBProperty, value); }
    public static readonly DependencyProperty NoiseProperty = Picture(nameof(Noise), 3);
    public Brush Noise { get => (Brush)GetValue(NoiseProperty); set => SetValue(NoiseProperty, value); }
    public static readonly DependencyProperty SharpAProperty = Picture(nameof(SharpA), 4);
    public Brush SharpA { get => (Brush)GetValue(SharpAProperty); set => SetValue(SharpAProperty, value); }
    public static readonly DependencyProperty SharpBProperty = Picture(nameof(SharpB), 5);
    public Brush SharpB { get => (Brush)GetValue(SharpBProperty); set => SetValue(SharpBProperty, value); }

    /// <summary>Width and height (DIP), where the buttons start, and the kick.</summary>
    public static readonly DependencyProperty FrameProperty = Register(nameof(Frame), new Point4D(296, 56, 200, 0), 0);
    public Point4D Frame { get => (Point4D)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    /// <summary>The music's clock, the change (1: settled), the opening and the record's angle.</summary>
    public static readonly DependencyProperty StateProperty = Register(nameof(State), new Point4D(0, 1, 1, 0), 1);
    public Point4D State { get => (Point4D)GetValue(StateProperty); set => SetValue(StateProperty, value); }
    public static readonly DependencyProperty MeanAProperty = Register(nameof(MeanA), Colors.Gray, 2);
    public Color MeanA { get => (Color)GetValue(MeanAProperty); set => SetValue(MeanAProperty, value); }
    public static readonly DependencyProperty MeanBProperty = Register(nameof(MeanB), Colors.Gray, 3);
    public Color MeanB { get => (Color)GetValue(MeanBProperty); set => SetValue(MeanBProperty, value); }

    /// <summary>Four bands of the music, low to high.</summary>
    public static readonly DependencyProperty BeatProperty = Register(nameof(Beat), new Point4D(.1, .1, .1, .1), 4);
    public Point4D Beat { get => (Point4D)GetValue(BeatProperty); set => SetValue(BeatProperty, value); }

    internal CoverEffect(CoverPart part)
    {
        PixelShader = Shader(part);
        Noise = CoverArt.Noise;
        foreach (var property in new[]
        {
            InputProperty, SoftAProperty, SoftBProperty, NoiseProperty, SharpAProperty, SharpBProperty,
            FrameProperty, StateProperty, MeanAProperty, MeanBProperty, BeatProperty,
        }) UpdateShaderValue(property);
    }

    internal static bool IsAvailable =>
        Shader(CoverPart.Light) is not null && Shader(CoverPart.Block) is not null && Shader(CoverPart.Grooves) is not null && Shader(CoverPart.Label) is not null;

    private static PixelShader? Shader(CoverPart part)
    {
        if (Shaders.TryGetValue(part, out var made)) return made;
        PixelShader? shader = null;
        try
        {
            using var resource = typeof(CoverEffect).Assembly.GetManifestResourceStream("Floe.Cover.hlsl")
                ?? throw new InvalidOperationException("Embedded Cover.hlsl was not found.");
            using var reader = new StreamReader(resource);
            var source = $"#define COVER_PART {(int)part}\n" + reader.ReadToEnd();
            shader = new PixelShader();
            using var stream = new MemoryStream(ShaderCompiler.CompileBytes(Encoding.UTF8.GetBytes(source), "ps_3_0"), writable: false);
            shader.SetStreamSource(stream);
            shader.Freeze();
        }
        catch (Exception ex)
        {
            shader = null;
            ShaderCompiler.Log($"Cover {part} disabled: {ex.Message}");
        }

        return Shaders[part] = shader;
    }

    private static DependencyProperty Picture(string name, int register) =>
        RegisterPixelShaderSamplerProperty(name, typeof(CoverEffect), register, SamplingMode.Bilinear);

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(CoverEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
