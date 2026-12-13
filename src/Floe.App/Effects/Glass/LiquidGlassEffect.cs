using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.MetalRim;

namespace Floe.App.Effects.Glass;

/// <summary>
/// The vibrancy pass plus Liquid Glass UI's clear glass (github.com/bilalgursen/liquid-glass, MIT): a bevel that bends
/// the scene inwards at the rim with a slight colour split, inner shading, a thin rim light, a top reflection, the
/// surroundings mirrored on the rim and a warm caustic along the bottom edge.
/// </summary>
internal sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly Lazy<PixelShader?> Shader = new(() => ShaderCompiler.LoadShader("Floe.LiquidGlass.hlsl"));
    internal static bool IsAvailable => Shader.Value is not null;

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(LiquidGlassEffect), 0, SamplingMode.Bilinear);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), new Point(1280, 160), 0);
    public Point Size { get => (Point)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly DependencyProperty CapsuleProperty = Register(nameof(Capsule), new Point4D(0, 0, 640, 68), 1);
    public Point4D Capsule { get => (Point4D)GetValue(CapsuleProperty); set => SetValue(CapsuleProperty, value); }
    public static readonly DependencyProperty RadiusProperty = Register(nameof(Radius), 22.0, 2);
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public static readonly DependencyProperty HoverProperty = Register(nameof(Hover), 0.0, 3);
    public double Hover { get => (double)GetValue(HoverProperty); set => SetValue(HoverProperty, value); }
    public static readonly DependencyProperty BulgeProperty = Register(nameof(Bulge), 0.0, 4);
    public double Bulge { get => (double)GetValue(BulgeProperty); set => SetValue(BulgeProperty, value); }
    public static readonly DependencyProperty PlateauProperty = Register(nameof(Plateau), 0.0, 5);
    public double Plateau { get => (double)GetValue(PlateauProperty); set => SetValue(PlateauProperty, value); }
    public static readonly DependencyProperty SigmaProperty = Register(nameof(Sigma), 60.0, 6);
    public double Sigma { get => (double)GetValue(SigmaProperty); set => SetValue(SigmaProperty, value); }
    public static readonly DependencyProperty RefractionProperty = Register(nameof(Refraction), 1.0, 7);
    public double Refraction { get => (double)GetValue(RefractionProperty); set => SetValue(RefractionProperty, value); }
    public static readonly DependencyProperty DispersionProperty = Register(nameof(Dispersion), 0.12, 8);
    public double Dispersion { get => (double)GetValue(DispersionProperty); set => SetValue(DispersionProperty, value); }
    public static readonly DependencyProperty BevelProperty = Register(nameof(Bevel), 1.0, 9);
    public double Bevel { get => (double)GetValue(BevelProperty); set => SetValue(BevelProperty, value); }
    /// <summary>How much the rim mirrors what lies around the dock.</summary>
    public static readonly DependencyProperty MirrorProperty = Register(nameof(Mirror), 1.0, 10);
    public double Mirror { get => (double)GetValue(MirrorProperty); set => SetValue(MirrorProperty, value); }
    /// <summary>The light's strength: rim light, inner shading, top reflection and caustic.</summary>
    public static readonly DependencyProperty LightProperty = Register(nameof(Light), 1.0, 11);
    public double Light { get => (double)GetValue(LightProperty); set => SetValue(LightProperty, value); }
    /// <summary>The dock colour the glass is stained with (x, y, z: red, green, blue 0..1) and how much (w; 0: clear).</summary>
    public static readonly DependencyProperty TintProperty = Register(nameof(Tint), new Point4D(0, 0, 0, 0), 12);
    public Point4D Tint { get => (Point4D)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    /// <summary>How far the left and right sides reach out at the top, as the drawn outline does on hover.</summary>
    public static readonly DependencyProperty StretchProperty = Register(nameof(Stretch), new Point(0, 0), 13);
    public Point Stretch { get => (Point)GetValue(StretchProperty); set => SetValue(StretchProperty, value); }

    internal LiquidGlassEffect()
    {
        PixelShader = Shader.Value;
        foreach (var property in new[] { InputProperty, SizeProperty, CapsuleProperty, RadiusProperty, HoverProperty, BulgeProperty,
                     PlateauProperty, SigmaProperty, RefractionProperty, DispersionProperty, BevelProperty, MirrorProperty, LightProperty, TintProperty, StretchProperty })
            UpdateShaderValue(property);
    }

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(LiquidGlassEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
