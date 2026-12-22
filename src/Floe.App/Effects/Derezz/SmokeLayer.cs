using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.MetalRim;
using Floe.App.Services;

namespace Floe.App.Effects.Derezz;

/// <summary>Smoke.hlsl in one of its three styles, over the whole of the layer it is on.</summary>
internal sealed class SmokeEffect : ShaderEffect
{
    private static readonly Dictionary<SmokeStyle, PixelShader?> Shaders = new();

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(SmokeEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    public static readonly DependencyProperty DockProperty = RegisterPixelShaderSamplerProperty(nameof(Dock), typeof(SmokeEffect), 1, SamplingMode.Bilinear);
    public Brush Dock { get => (Brush)GetValue(DockProperty); set => SetValue(DockProperty, value); }

    public static readonly DependencyProperty SoftProperty = RegisterPixelShaderSamplerProperty(nameof(Soft), typeof(SmokeEffect), 2, SamplingMode.Bilinear);
    public Brush Soft { get => (Brush)GetValue(SoftProperty); set => SetValue(SoftProperty, value); }

    public static readonly DependencyProperty HazeProperty = RegisterPixelShaderSamplerProperty(nameof(Haze), typeof(SmokeEffect), 3, SamplingMode.Bilinear);
    public Brush Haze { get => (Brush)GetValue(HazeProperty); set => SetValue(HazeProperty, value); }

    public static readonly DependencyProperty NoiseProperty = RegisterPixelShaderSamplerProperty(nameof(Noise), typeof(SmokeEffect), 4, SamplingMode.Bilinear);
    public Brush Noise { get => (Brush)GetValue(NoiseProperty); set => SetValue(NoiseProperty, value); }

    public static readonly DependencyProperty TimeProperty = Register(nameof(Time), 0.0, 0);
    public double Time { get => (double)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }

    public static readonly DependencyProperty RegionProperty = Register(nameof(Region), new Point(1, 1), 1);
    public Point Region { get => (Point)GetValue(RegionProperty); set => SetValue(RegionProperty, value); }

    public static readonly DependencyProperty CapsuleProperty = Register(nameof(Capsule), new Point4D(0, 0, 1, 1), 2);
    public Point4D Capsule { get => (Point4D)GetValue(CapsuleProperty); set => SetValue(CapsuleProperty, value); }

    public SmokeEffect(SmokeStyle style)
    {
        PixelShader = Shader(style);
        foreach (var property in new[] { InputProperty, DockProperty, SoftProperty, HazeProperty, NoiseProperty, TimeProperty, RegionProperty, CapsuleProperty })
        {
            UpdateShaderValue(property);
        }
    }

    public static bool IsAvailable(SmokeStyle style) => Shader(style) is not null;

    // the source as tools/compile-shaders.py builds it, so it is read from the prebuilt cache
    internal static string Source(SmokeStyle style)
    {
        using var stream = typeof(SmokeEffect).Assembly.GetManifestResourceStream("Floe.Smoke.hlsl")
            ?? throw new InvalidOperationException("Embedded Smoke.hlsl was not found.");
        using var reader = new StreamReader(stream);
        return $"#define SMOKE_STYLE {(int)style}\n" + reader.ReadToEnd();
    }

    private static PixelShader? Shader(SmokeStyle style)
    {
        if (Shaders.TryGetValue(style, out var made)) return made;
        try
        {
            var shader = new PixelShader();
            using var stream = new MemoryStream(ShaderCompiler.CompileBytes(Encoding.UTF8.GetBytes(Source(style)), "ps_3_0"), writable: false);
            shader.SetStreamSource(stream);
            shader.Freeze();
            return Shaders[style] = shader;
        }
        catch (Exception ex)
        {
            ShaderCompiler.Log($"Smoke sleep {style} disabled: {ex.Message}");
            return Shaders[style] = null;
        }
    }

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(SmokeEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}

/// <summary>Shows a running <see cref="SmokeDissolve"/>: an empty sheet the size the smoke can reach, drawn by the shader.</summary>
internal sealed class SmokeLayer : FrameworkElement
{
    // how far the smoke gets from the capsule, in dock units
    private const double Left = 130, Right = 260, Below = 10;

    /// <summary>Room the smoke wants over the capsule.</summary>
    public const double Above = 170;

    /// <summary>Where the layer's own corner lies for a capsule there.</summary>
    public static double LeftOf(Rect capsule) => capsule.X - Left;

    public static double TopOf(Rect capsule) => capsule.Y - Above;

    private SmokeDissolve? _field;
    private SmokeEffect? _effect;

    public SmokeLayer()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    public void Draw(SmokeDissolve field, double time)
    {
        if (!ReferenceEquals(field, _field))
        {
            _field = field;
            var capsule = field.Capsule;
            Width = capsule.Width + Left + Right;
            Height = capsule.Height + Above + Below;
            Margin = new Thickness(LeftOf(capsule), TopOf(capsule), -10000, -10000);
            _effect = new SmokeEffect(field.Style)
            {
                Dock = field.Dock,
                Soft = field.Soft,
                Haze = field.Haze,
                Noise = SmokeNoise.Brush,
                Region = new Point(Width, Height),
                Capsule = new Point4D(Left, Above, capsule.Width, capsule.Height),
            };
            Effect = _effect;
            InvalidateVisual();
        }

        _effect!.Time = time;
    }

    public void Clear()
    {
        if (_field is null) return;
        _field = null;
        _effect = null;
        Effect = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_field is not null) dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    }
}
