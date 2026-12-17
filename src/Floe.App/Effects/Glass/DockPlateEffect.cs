using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Floe.App.Effects.Glass;

/// <summary>The Hi-Fi / Foil dock plate (DockPlate.hlsl): the dock hands it the light and where every icon stands each frame.</summary>
public sealed class DockPlateEffect : ShaderEffect
{
    /// <summary>How many icons the shader's constants hold (two to a register).</summary>
    public const int MaxIcons = 32;

    private static readonly Lazy<PixelShader> Shader = new(() => MetalRim.ShaderCompiler.LoadShader("Floe.DockPlate.hlsl") ?? throw new InvalidOperationException("DockPlate shader unavailable"));

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(DockPlateEffect), 0);
    public static readonly DependencyProperty GrainProperty = RegisterPixelShaderSamplerProperty("Grain", typeof(DockPlateEffect), 1);
    public static readonly DependencyProperty FlowProperty = RegisterPixelShaderSamplerProperty("Flow", typeof(DockPlateEffect), 2);

    public static readonly DependencyProperty RectProperty = Constant("Rect", 0);
    public static readonly DependencyProperty DimProperty = Constant("Dim", 1);
    public static readonly DependencyProperty LightProperty = Constant("Light", 2);
    public static readonly DependencyProperty MiscProperty = Constant("Misc", 3);
    public static readonly DependencyProperty DialProperty = Constant("Dial", 20);

    private static readonly DependencyProperty[] SlotProperties = Enumerable.Range(0, MaxIcons / 2).Select(i => Constant("Slot" + i, 4 + i)).ToArray();

    private static DependencyProperty Constant(string name, int register) => DependencyProperty.Register(
        name, typeof(Point4D), typeof(DockPlateEffect), new UIPropertyMetadata(default(Point4D), PixelShaderConstantCallback(register)));

    // the scan, tiled 1:1 at its own size over the element, so the shader reads it at the pixel's uv
    private static ImageBrush TiledScan(string resource)
    {
        var image = new BitmapImage();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        var brush = new ImageBrush(image)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 1024, 1024),
            Stretch = Stretch.Fill,
        };
        brush.Freeze();
        return brush;
    }

    public DockPlateEffect()
    {
        PixelShader = Shader.Value;
        SetValue(GrainProperty, TiledScan("Floe.PlateBrush.jpg"));
        SetValue(FlowProperty, TiledScan("Floe.PlateGrain.jpg"));
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(GrainProperty);
        UpdateShaderValue(FlowProperty);
    }

    public static bool IsAvailable => System.Windows.Media.RenderCapability.IsPixelShaderVersionSupported(3, 0);

    public void SetPlate(double left, double right, double top, double bottom, double layerWidth, double layerHeight, double iconBottom, double iconBox)
    {
        SetValue(RectProperty, new Point4D(left, right, top, bottom));
        SetValue(DimProperty, new Point4D(layerWidth, layerHeight, iconBottom, iconBox));
    }

    /// <summary>Hi-Fi's amber clock window in layer pixels; a window with right &lt;= left is off.</summary>
    public void SetDial(double left, double top, double right, double bottom) => SetValue(DialProperty, new Point4D(left, top, right, bottom));

    public void SetLight(double x, double y, double height) => SetValue(LightProperty, new Point4D(x, y, height, 0));

    /// <param name="foil">false for Hi-Fi's brushed aluminium, true for the iridescent foil.</param>
    /// <param name="active">Index of the active icon, or -1.</param>
    public void SetMode(bool foil, int active, double originX = 0) => SetValue(MiscProperty, new Point4D(foil ? 1 : 0, 0, active, originX));

    public void SetIcon(int index, double centreX, double scale)
    {
        if (index < 0 || index >= MaxIcons) return;
        var property = SlotProperties[index / 2];
        var current = (Point4D)GetValue(property);
        var next = index % 2 == 0 ? new Point4D(centreX, scale, current.Z, current.W) : new Point4D(current.X, current.Y, centreX, scale);
        if (next != current) SetValue(property, next);
    }
}
