using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

// kept to C# 5 and plain WPF, so the mark can be compiled and rendered on its own to be looked at
namespace Floe.App.Windows
{
    /// <summary>
    /// The notification mark: a drop of glass on the icon's top right corner that bends the icon under it, with a
    /// soft green light drifting round on top of it until the app comes forward or closes (Effects/Glass/AttentionBead.hlsl).
    /// </summary>
    public sealed class AttentionGlass : ShaderEffect
    {
        /// <summary>Across the drop (DIP).</summary>
        public const double Size = 20;
        // room around it for the light it spills
        private const double Room = 8;
        // how far in from the icon's corner its centre sits
        private const double Inset = 5;

        public static readonly DependencyProperty InputProperty =
            RegisterPixelShaderSamplerProperty("Input", typeof(AttentionGlass), 0);

        public static readonly DependencyProperty TurnProperty = DependencyProperty.Register(
            "Turn", typeof(double), typeof(AttentionGlass), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));

        public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
            "Radius", typeof(double), typeof(AttentionGlass), new UIPropertyMetadata(0.3, PixelShaderConstantCallback(1)));

        private AttentionGlass(PixelShader shader)
        {
            PixelShader = shader;
            SetValue(RadiusProperty, Size / 2 / (Size + (2 * Room)));
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(TurnProperty);
            UpdateShaderValue(RadiusProperty);
        }

        /// <summary>The mark for an icon laid out in a square of <paramref name="iconSize"/>, to go over it.</summary>
        public static FrameworkElement Create(ImageSource icon, double iconSize, PixelShader shader, bool moving)
        {
            var side = Size + (2 * Room);
            var overhang = (side / 2) - Inset;
            // what the element draws is the icon exactly as it lies beneath it, which the shader then bends
            var under = new ImageBrush(icon)
            {
                Stretch = Stretch.Uniform,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(side - overhang - iconSize, overhang, iconSize, iconSize),
            };
            var drop = new Rectangle
            {
                Width = side,
                Height = side,
                Fill = under,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -overhang, -overhang, 0),
                IsHitTestVisible = false,
            };
            var glass = new AttentionGlass(shader);
            drop.Effect = glass;
            if (!moving) return drop;

            // once round every 2.8 s, slow enough to read as a shade and not a spinner, redrawn 30 times a second
            var orbit = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(2800)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(orbit, 30);
            glass.BeginAnimation(TurnProperty, orbit);
            return drop;
        }

        /// <summary>Holds the light at one point of its round (the preview's stills).</summary>
        public static void Hold(FrameworkElement mark, double turn)
        {
            var glass = (AttentionGlass)mark.Effect;
            glass.BeginAnimation(TurnProperty, null);
            glass.SetValue(TurnProperty, turn);
        }
    }
}
