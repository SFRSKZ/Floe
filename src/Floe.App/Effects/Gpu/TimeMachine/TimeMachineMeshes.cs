using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Floe.App.Effects.Gpu.TimeMachine;

/// <summary>
/// The machine's parts and surfaces as they ship in the app: the meshes modelled in Blender (tools/time-machine/parts.py),
/// the prefiltered room they reflect (Poly Haven, CC0), the brass sheet (ambientCG Metal007, CC0) and the drum marks.
/// </summary>
internal sealed class TimeMachineMeshes : IDisposable
{
    public const int VertexFloats = 8;

    public readonly record struct Part(int IndexStart, int IndexCount, int VertexStart);

    private readonly List<IDisposable> _owned = new();

    public Dictionary<string, int> Names { get; } = new();
    public List<Part> Parts { get; } = new();
    public ID3D11Buffer Vertices { get; }
    public ID3D11Buffer Indices { get; }
    public ID3D11ShaderResourceView Brass { get; }
    public ID3D11ShaderResourceView Room { get; }
    public ID3D11ShaderResourceView Marks { get; }

    public TimeMachineMeshes(ID3D11Device device)
    {
        var data = Unzip("parts.bin.gz");
        int at = 4, count = BitConverter.ToInt32(data, 0), vertices = 0, indices = 0;
        var sizes = new (int V, int I)[count];
        for (int i = 0; i < count; i++, at += 24)
        {
            Names[Encoding.ASCII.GetString(data, at, 16).TrimEnd('\0')] = i;
            sizes[i] = (BitConverter.ToInt32(data, at + 16), BitConverter.ToInt32(data, at + 20));
        }

        var vertexBytes = new byte[sizes.Sum(s => s.V) * VertexFloats * 4];
        var indexBytes = new byte[sizes.Sum(s => s.I) * 4];
        foreach (var (v, n) in sizes)
        {
            Buffer.BlockCopy(data, at, vertexBytes, vertices * VertexFloats * 4, v * VertexFloats * 4);
            at += v * VertexFloats * 4;
            Buffer.BlockCopy(data, at, indexBytes, indices * 4, n * 4);
            at += n * 4;
            Parts.Add(new Part(indices, n, vertices));
            vertices += v;
            indices += n;
        }

        Vertices = Own(Fixed(device, vertexBytes, BindFlags.VertexBuffer));
        Indices = Own(Fixed(device, indexBytes, BindFlags.IndexBuffer));
        Brass = LoadBrass(device);
        Room = LoadRoom(device);
        Marks = Mipped(device, Pixels("marks.png", PixelFormats.Bgra32, out int w, out int h), w, h, Format.B8G8R8A8_UNorm);
    }

    public void Dispose()
    {
        for (int i = _owned.Count - 1; i >= 0; i--) _owned[i].Dispose();
        _owned.Clear();
    }

    private T Own<T>(T item) where T : IDisposable
    {
        _owned.Add(item);
        return item;
    }

    private static Stream Open(string name) =>
        typeof(TimeMachineMeshes).Assembly.GetManifestResourceStream("Floe.TimeMachine." + name) ?? throw new FileNotFoundException(name);

    public static string Text(string name)
    {
        using var reader = new StreamReader(Open(name));
        return reader.ReadToEnd();
    }

    private static byte[] Unzip(string name)
    {
        using var zip = new GZipStream(Open(name), CompressionMode.Decompress);
        using var memory = new MemoryStream();
        zip.CopyTo(memory);
        return memory.ToArray();
    }

    private static ID3D11Buffer Fixed(ID3D11Device device, byte[] bytes, BindFlags bind)
    {
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            return device.CreateBuffer(new BufferDescription((uint)bytes.Length, bind, ResourceUsage.Immutable, CpuAccessFlags.None, ResourceOptionFlags.None, 0),
                new SubresourceData(pin.AddrOfPinnedObject()));
        }
        finally
        {
            pin.Free();
        }
    }

    private static byte[] Pixels(string name, PixelFormat format, out int width, out int height)
    {
        using var stream = Open(name);
        var picture = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var converted = new FormatConvertedBitmap(picture, format, null, 0);
        width = converted.PixelWidth;
        height = converted.PixelHeight;
        int stride = width * format.BitsPerPixel / 8;
        var pixels = new byte[stride * height];
        converted.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    // the sheet's colour with its roughness in the alpha, which the sRGB format leaves alone
    private ID3D11ShaderResourceView LoadBrass(ID3D11Device device)
    {
        var colour = Pixels("brass.jpg", PixelFormats.Bgra32, out int width, out int height);
        var rough = Pixels("brass-rough.jpg", PixelFormats.Gray8, out _, out _);
        for (int i = 0; i < rough.Length; i++) colour[(i * 4) + 3] = rough[i];
        return Mipped(device, colour, width, height, Format.B8G8R8A8_UNorm_SRgb);
    }

    private ID3D11ShaderResourceView Mipped(ID3D11Device device, byte[] pixels, int width, int height, Format format)
    {
        var texture = Own(device.CreateTexture2D(new Texture2DDescription(format, (uint)width, (uint)height, 1, 0,
            BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)));
        var view = Own(device.CreateShaderResourceView(texture));
        device.ImmediateContext.UpdateSubresource(pixels, texture, 0, (uint)(width * 4));
        device.ImmediateContext.GenerateMips(view);
        return view;
    }

    private ID3D11ShaderResourceView LoadRoom(ID3D11Device device)
    {
        var data = Unzip("env.bin.gz");
        int width = BitConverter.ToInt32(data, 0), height = BitConverter.ToInt32(data, 4), mips = BitConverter.ToInt32(data, 8);
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var levels = new SubresourceData[mips];
            var at = pin.AddrOfPinnedObject() + 12;
            for (int i = 0; i < mips; i++)
            {
                int w = width >> i, h = height >> i;
                levels[i] = new SubresourceData(at, (uint)(w * 8));
                at += w * h * 8;
            }

            var texture = Own(device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, (uint)width, (uint)height, 1, (uint)mips,
                BindFlags.ShaderResource, ResourceUsage.Immutable), levels));
            return Own(device.CreateShaderResourceView(texture));
        }
        finally
        {
            pin.Free();
        }
    }
}
