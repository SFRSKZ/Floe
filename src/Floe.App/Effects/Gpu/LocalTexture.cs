using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// A grey texture a look may take from the user's own folder (%APPDATA%\FloeOne\textures, or FLOE_TEXTURES).
/// Nothing ships with the app: without the file the look is drawn as it always was.
/// </summary>
internal sealed class LocalTexture : IDisposable
{
    private const int Side = 1024;
    private ID3D11Texture2D? _texture;

    public ID3D11ShaderResourceView? View { get; private set; }

    public void Load(ID3D11Device device, string name)
    {
        Dispose();
        try
        {
            string folder = Environment.GetEnvironmentVariable("FLOE_TEXTURES")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FloeOne", "textures");
            var path = new[] { ".jpg", ".png" }.Select(ext => Path.Combine(folder, name + ext)).FirstOrDefault(File.Exists);
            if (path is null) return;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = Side;
            image.DecodePixelHeight = Side;
            image.EndInit();
            var grey = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
            var pixels = new byte[Side * Side];
            grey.CopyPixels(pixels, Side, 0);

            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                var desc = new Texture2DDescription(Format.R8_UNorm, Side, Side, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable);
                _texture = device.CreateTexture2D(desc, new[] { new SubresourceData(handle.AddrOfPinnedObject(), Side) });
                View = device.CreateShaderResourceView(_texture);
            }
            finally
            {
                handle.Free();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Floe.Gpu] local texture {name} failed: {ex.Message}");
            Dispose();
        }
    }

    public void Dispose()
    {
        View?.Dispose();
        View = null;
        _texture?.Dispose();
        _texture = null;
    }
}
