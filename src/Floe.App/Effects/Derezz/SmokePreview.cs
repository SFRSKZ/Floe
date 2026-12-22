using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.App.Effects.ActiveIcon;
using Floe.App.Effects.MetalRim;
using Floe.App.Services;

namespace Floe.App.Effects.Derezz;

/// <summary>
/// --render-smoke=dock.png;outdir[;scale[;style]] writes the smoke sleep frame by frame (30 fps) from a picture of the
/// capsule, over a backdrop: the dock's own shader and pictures, run on D3D11 WARP. Style is Wind, Ring or Eye.
/// </summary>
internal static class SmokePreview
{
    public static bool TryRender(string[] args)
    {
        const string prefix = "--render-smoke=";
        var arg = Array.Find(args, a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (arg is null) return false;
        var parts = arg[prefix.Length..].Split(';');
        var folder = Path.GetFullPath(parts.Length > 1 ? parts[1] : "smoke");
        Directory.CreateDirectory(folder);
        try
        {
            double scale = parts.Length > 2 ? double.Parse(parts[2], CultureInfo.InvariantCulture) : 1.5;
            var style = parts.Length > 3 ? Enum.Parse<SmokeStyle>(parts[3], true) : SmokeStyle.Wind;
            var sample = new PngBitmapDecoder(new Uri(Path.GetFullPath(parts[0])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var snapshot = new FormatConvertedBitmap(sample, PixelFormats.Pbgra32, null, 0);
            snapshot.Freeze();

            // the capsule where SmokeLayer has it
            var capsule = new Rect(130, SmokeLayer.Above, snapshot.PixelWidth / scale, snapshot.PixelHeight / scale);
            double width = capsule.Width + 390, height = capsule.Height + SmokeLayer.Above + 10;
            int pixelWidth = (int)(width * scale), pixelHeight = (int)(height * scale);
            var field = new SmokeDissolve(snapshot, capsule, style);
            var sheet = new WriteableBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32, null);
            static BitmapSource Picture(ImageBrush brush) => (BitmapSource)brush.ImageSource;
            using var renderer = new ClickGlassRenderer(sheet, Picture(field.Dock), Compile(style), Picture(field.Soft), Picture(field.Haze), SmokeNoise.Texture);

            int n = 0;
            for (double t = 0; t <= field.Length; t += 1 / 30.0, n++)
            {
                var frame = renderer.Render(new[]
                {
                    (float)t, 0, 0, 0, (float)width, (float)height, 0, 0,
                    (float)capsule.X, (float)capsule.Y, (float)capsule.Width, (float)capsule.Height,
                });
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    var rect = new Rect(0, 0, pixelWidth, pixelHeight);
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x23, 0x5F, 0x9C), Color.FromRgb(0x98, 0x48, 0x5C), 0), null, rect);
                    dc.DrawImage(frame, rect);
                }

                var target = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
                target.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(target));
                using var stream = File.Create(Path.Combine(folder, $"f{n:D3}.png"));
                encoder.Save(stream);
            }

            File.WriteAllText(Path.Combine(folder, "info.txt"), $"{style} frames={n} size={pixelWidth}x{pixelHeight}");
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(folder, "render-error.txt"), ex.ToString());
            Environment.ExitCode = 1;
        }

        return true;
    }

    // the dock's ps_3_0 source with only its bindings changed
    private static byte[] Compile(SmokeStyle style)
    {
        var source = Regex.Replace(SmokeEffect.Source(style), @"sampler2D (\w+) : register\(s(\d)\);", "Texture2D $1 : register(t$2);");
        source = Regex.Replace(source, @"tex2Dlod\((\w+), float4\((.+?), 0, 0\)\)", "$1.SampleLevel(Smp, $2, 0)");
        const string constant = @"(float\d? \w+) : register\(c(\d)\);";
        var constants = string.Concat(Regex.Matches(source, constant).Select(m => $"{m.Groups[1].Value} : packoffset(c{m.Groups[2].Value}); "));
        source = "SamplerState Smp : register(s0);\ncbuffer Parameters : register(b0) { " + constants + "};\n" + Regex.Replace(source, constant, "")
            .Replace("main(float2 uv : TEXCOORD0) : COLOR0", "main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target");
        return ShaderCompiler.CompileBytes(Encoding.UTF8.GetBytes(source), "ps_4_0");
    }
}
