using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.MetalRim;

namespace Floe.App.Effects.Glass;

/// <summary>The 1982 dock as a Trinitron picture (Crt.hlsl): phosphor stripes, crawling scanlines, gun misregister, halation.</summary>
internal sealed class CrtEffect : ShaderEffect
{
    private static readonly Lazy<PixelShader?> Shader = new(() => ShaderCompiler.LoadShader("Floe.Crt.hlsl"));
    internal static bool IsAvailable => Shader.Value is not null;

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(CrtEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public static readonly DependencyProperty TimeProperty = Register(nameof(Time), 0.0, 0);
    public double Time { get => (double)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }
    public static readonly DependencyProperty BoxProperty = Register(nameof(Box), new Point(1000, 100), 1);
    public Point Box { get => (Point)GetValue(BoxProperty); set => SetValue(BoxProperty, value); }
    public static readonly DependencyProperty AmountProperty = Register(nameof(Amount), 1.0, 2);
    public double Amount { get => (double)GetValue(AmountProperty); set => SetValue(AmountProperty, value); }

    public static readonly DependencyProperty PulseProperty = Register(nameof(Pulse), 0.0, 3);
    public double Pulse { get => (double)GetValue(PulseProperty); set => SetValue(PulseProperty, value); }

    /// <summary>A click: the picture degausses, then settles in a third of a second.</summary>
    internal void Degauss()
    {
        var settle = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Timeline.SetDesiredFrameRate(settle, 60);
        BeginAnimation(PulseProperty, settle);
    }

    internal CrtEffect()
    {
        PixelShader = Shader.Value;
        foreach (var property in new[] { InputProperty, TimeProperty, BoxProperty, AmountProperty, PulseProperty }) UpdateShaderValue(property);
    }

    internal void Size(double width, double height) => Box = new Point(Math.Max(1, width), Math.Max(1, height));

    private bool _running;

    internal void Run(bool on)
    {
        if (!on) { Visualizer.DecorBeat.End(this, TimeProperty); _running = false; return; }
        if (_running) return;
        _running = true;
        // on the shared beat: a clock of its own drew the whole dock once more for every step, and never slowed down
        Visualizer.DecorBeat.Loop(this, TimeProperty, new DoubleAnimation(0, 3600, TimeSpan.FromSeconds(3600)));
    }

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(CrtEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
