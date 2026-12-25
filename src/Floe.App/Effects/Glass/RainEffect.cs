using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Floe.App.Effects.MetalRim;

namespace Floe.App.Effects.Glass;

/// <summary>Rain on the dock's glass (Rain.hlsl): drops that bead up and dry and a few that run down with a wet streak.</summary>
internal sealed class RainEffect : ShaderEffect
{
    private static readonly Lazy<PixelShader?> Shader = new(() => ShaderCompiler.LoadShader("Floe.Rain.hlsl"));
    internal static bool IsAvailable => Shader.Value is not null;

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(RainEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public static readonly DependencyProperty RectProperty = Register(nameof(Rect), new Point4D(0, 0, 640, 68), 0);
    public Point4D Rect { get => (Point4D)GetValue(RectProperty); set => SetValue(RectProperty, value); }
    public static readonly DependencyProperty BoxProperty = Register(nameof(Box), new Point(640, 100), 1);
    public Point Box { get => (Point)GetValue(BoxProperty); set => SetValue(BoxProperty, value); }
    public static readonly DependencyProperty AmountProperty = Register(nameof(Amount), 0.5, 2);
    public double Amount { get => (double)GetValue(AmountProperty); set => SetValue(AmountProperty, value); }
    public static readonly DependencyProperty TimeProperty = Register(nameof(Time), 0.0, 3);
    public double Time { get => (double)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }

    internal RainEffect()
    {
        PixelShader = Shader.Value;
        foreach (var property in new[] { InputProperty, RectProperty, BoxProperty, AmountProperty, TimeProperty }) UpdateShaderValue(property);
    }

    /// <summary>Lets the rain run: the clock counts up a long way at 30 frames a second, which is plenty for slow water.</summary>
    internal void Run(bool on, double from = 0)
    {
        if (!on)
        {
            _running = false;
            Visualizer.DecorBeat.End(this, TimeProperty);
            return;
        }

        if (_running) return;
        _running = true;
        // held still, it shows glass the rain has already wetted
        if (from <= 0 && !Services.Performance.AmbientMotion) from = 40;
        Visualizer.DecorBeat.Loop(this, TimeProperty, new DoubleAnimation(from, from + 7200, TimeSpan.FromSeconds(7200)));
    }

    private bool _running;

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(RainEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
