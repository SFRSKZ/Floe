using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using System.Windows.Media.Imaging;
using Floe.App.Effects.Visualizer;
using Floe.App.Services;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// Renders a scene offscreen to PNG frames, for previews and diagnostics. No window, no dock state:
/// the frames come back through a staging texture and are composited over the dock's backdrop colour.
/// </summary>
public static partial class GpuOffscreen
{
    // The dock's backdrop, so a transparent strip looks like it does on screen; FLOE_GPU_BACKDROP=RRGGBB
    // swaps it for a lighter wallpaper, where dark effects show.
    private static readonly int Backdrop = int.TryParse(Environment.GetEnvironmentVariable("FLOE_GPU_BACKDROP"),
        System.Globalization.NumberStyles.HexNumber, null, out var backdrop) ? backdrop : 0x0B0E14;
    private static readonly byte BackdropR = (byte)(Backdrop >> 16);
    private static readonly byte BackdropG = (byte)(Backdrop >> 8);
    private static readonly byte BackdropB = (byte)Backdrop;

    private static readonly MediaColor BasePrimary = MediaColor.FromRgb(0x5C, 0xA8, 0xFF);
    private static readonly float[] PaletteR = new float[GpuFrame.PaletteSize];
    private static readonly float[] PaletteG = new float[GpuFrame.PaletteSize];
    private static readonly float[] PaletteB = new float[GpuFrame.PaletteSize];

    /// <summary>
    /// Initialises <paramref name="scene"/>, renders <paramref name="frames"/> frames and writes
    /// f000.png … to <paramref name="dir"/>. <paramref name="prepare"/> may fill Audio or flip Wave.
    /// </summary>
    public static void RenderFrames(IGpuScene scene, int width, int height, float pixelsPerDip, int frames, Action<GpuFrame, int>? prepare, string dir, int edge = 0)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        // the scene draws the bottom strip; on another edge (1 top, 2 left, 3 right) the picture is turned onto it
        // through the same pass the live strip uses
        int sceneWidth = width, sceneHeight = height;
        if (edge >= 2) (width, height) = (height, width);
        frames = Math.Max(0, frames);
        Directory.CreateDirectory(dir);

        var device = GpuDevice.Create();
        try
        {
            var context = device.ImmediateContext;
            var frame = new GpuFrame();

            using var targetTexture = device.CreateTexture2D(new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)width,
                (uint)height,
                1,
                1,
                BindFlags.RenderTarget,
                ResourceUsage.Default,
                CpuAccessFlags.None,
                1,
                0,
                ResourceOptionFlags.None));
            using var target = device.CreateRenderTargetView(targetTexture, null);
            using var staging = device.CreateTexture2D(new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)width,
                (uint)height,
                1,
                1,
                BindFlags.None,
                ResourceUsage.Staging,
                CpuAccessFlags.Read,
                1,
                0,
                ResourceOptionFlags.None));

            scene.Initialize(device);
            scene.Resize(sceneWidth, sceneHeight);
            using var turn = edge != 0 ? new EdgeTurnPass() : null;
            // --clear=a,b,...: the spans the taskbar keeps clear, cut as the live layer cuts them
            using var feather = edge == 0 && _lookClear is { Length: >= 2 } ? new ClearFeatherPass() : null;
            feather?.Initialize(device);
            turn?.Initialize(device);
            turn?.Resize(sceneWidth, sceneHeight);
            using var shrink = _lookShrink < 1 && edge == 0 ? new ShrinkPass() : null;
            shrink?.Initialize(device);
            shrink?.Resize(sceneWidth, sceneHeight);
            float laidOut = 1;

            for (int index = 0; index < frames; index++)
            {
                float time = index / 30f;
                frame.Dt = 1f / 30f;
                frame.Time = time;
                frame.Fade = 1;
                frame.Width = sceneWidth;
                frame.Height = sceneHeight;
                frame.PixelsPerDip = pixelsPerDip;
                frame.Performance = Performance.Level;
                frame.Wave = false;
                // the spans the live layer would clear, so a scene sees the strip as it would on the taskbar
                frame.Clear = feather is not null ? _lookClear! : Array.Empty<float>();

                VisualizerPalette.Fill(PaletteR, PaletteG, PaletteB, time, BasePrimary);
                for (int i = 0; i < GpuFrame.PaletteSize; i++)
                {
                    frame.Palette[i] = new System.Numerics.Vector3(PaletteR[i], PaletteG[i], PaletteB[i]);
                }

                prepare?.Invoke(frame, index);

                context.ClearRenderTargetView(target, new Color4(0, 0, 0, 0));
                if (shrink is not null)
                {
                    // as the live layer does it, under a dock that shrinks after a second and grows after another
                    float down = Math.Clamp((index - 30) / 9f, 0, 1), up = Math.Clamp((index - 60) / 9f, 0, 1), small = down - up;
                    bool resting = down >= 1 && up <= 0;
                    float share = 1 - ((1 - _lookShrink) * small), laid = resting ? _lookShrink : 1;
                    if (laid != laidOut)
                    {
                        shrink.Keep();
                        laidOut = laid;
                        sceneHeight = laid >= 1 ? height : (int)MathF.Round(height * laid);
                        scene.Resize(sceneWidth, sceneHeight);
                        shrink.Resize(sceneWidth, sceneHeight);
                    }

                    frame.Height = sceneHeight;
                    context.ClearRenderTargetView(shrink.SceneTarget!, new Color4(0, 0, 0, 0));
                    scene.Render(context, shrink.SceneTarget!, frame);
                    shrink.Apply(context, target, width, height, resting ? sceneHeight : share * height, frame.Dt);
                }
                else if (turn?.SceneTarget is { } strip)
                {
                    context.ClearRenderTargetView(strip, new Color4(0, 0, 0, 0));
                    scene.Render(context, strip, frame);
                    turn.Apply(context, target, width, height, edge);
                }
                else
                {
                    scene.Render(context, target, frame);
                    if (feather is not null) feather.Apply(context, target, width, height, _lookClear!, (float)(40 * pixelsPerDip), _lookClearTop * height, 4 * pixelsPerDip);
                }

                context.CopyResource(staging, targetTexture);

                var pixels = ReadPixels(context, staging, width, height);
                if (!_raw) Composite(pixels);
                Save(pixels, width, height, Path.Combine(dir, $"f{index:D3}.png"));
            }
        }
        finally
        {
            scene.ReleaseDevice();
            device.Dispose();
        }
    }

    /// <summary>Handles <c>--render-gpu-test=&lt;dir&gt;</c>: 30 frames of the diagnostics scene at 2x.</summary>
    public static bool TryRenderTest(string[] args)
    {
        const string option = "--render-gpu-test=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;

        string folder = Path.GetFullPath(argument[option.Length..]);
        try
        {
            using var scene = new GpuTestScene();
            RenderFrames(scene, 1920, 152, 2, 30, null, folder);
            File.WriteAllText(
                Path.Combine(folder, "render-info.txt"),
                "GpuTestScene: D3D11 + BGRA render target and staging readback; 1920x152 at 2 px/dip, 30 frames at 30 fps, "
                + "composited over #0B0E14.\n");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Floe.Gpu] preview failed: {ex}");
            try { File.WriteAllText(Path.Combine(folder, "render-error.txt"), ex.ToString()); } catch { }
            Environment.ExitCode = 1;
        }

        return true;
    }

    /// <summary>
    /// Handles <c>--render-gpu-look=Look;dir;frames;start</c>: renders one catalog visualizer look
    /// offscreen (3840×126 at 1.5 px/dip) against the synthetic 16 s mock track, so a scene can be
    /// judged without the dock. <paramref name="dir"/> is optional, as are the frame count and the
    /// start time in seconds (default 30 frames from t=8, the drop).
    /// </summary>
    // --edge=top|left|right with --render-gpu-look: the strip turned onto that edge, as the live layer does
    private static int LookEdge(string[] args)
        => args.FirstOrDefault(a => a.StartsWith("--edge=", StringComparison.OrdinalIgnoreCase)) is { } arg
            && Enum.TryParse<Floe.Core.Models.DockEdge>(arg["--edge=".Length..], true, out var edge) ? (int)edge : 0;

    private static float[]? _lookClear;
    private static bool _raw;
    private static float _lookClearTop;
    // --shrink=.58 with --render-gpu-look: the strip under a dock that shrinks to that share of it and grows again
    private static float _lookShrink = 1;

    /// <summary>
    /// Handles <c>--render-desktop=Scene;dir;frames;start;width;height</c>: renders a desktop wallpaper scene
    /// offscreen (3840x2160 by default) against the mock track, a frame every 1/30 s from <c>start</c>.
    /// </summary>
    public static bool TryRenderDesktop(string[] args)
    {
        const string option = "--render-desktop=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;

        var parts = argument[option.Length..].Split(';');
        string name = parts[0].Trim();
        string folder = parts.Length > 1 && parts[1].Length > 0 ? Path.GetFullPath(parts[1]) : Path.Combine(Path.GetTempPath(), "floe-desktop-" + name);
        static float Part(string[] p, int i, float fallback) => p.Length > i
            && float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
        int frames = Math.Max(1, (int)Part(parts, 2, 30));
        float start = Part(parts, 3, 8f);
        int width = (int)Part(parts, 4, 3840), height = (int)Part(parts, 5, 2160);
        try
        {
            using var scene = Desktop.DesktopScenes.Create(name);
            if (scene is null)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "render-error.txt"), $"unknown desktop scene: {name}");
                Environment.ExitCode = 2;
                return true;
            }

            RenderFrames(scene, width, height, height / 1440f * 1.5f, frames, (frame, index) => MockFrame(frame, start + (index / 30f)), folder);
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "render-error.txt"), ex.ToString());
            Environment.ExitCode = 1;
        }

        return true;
    }

    /// <summary>
    /// Handles <c>--bench-desktop=Scene;frames;width;height</c>: times a desktop wallpaper scene on the GPU as the
    /// wallpaper runs it (1 px per dip, no readback), waiting for each frame to finish, and writes the average and
    /// the 95th percentile milliseconds to <c>%TEMP%loe-bench-desktop.txt</c>.
    /// </summary>
    public static bool TryBenchDesktop(string[] args)
    {
        const string option = "--bench-desktop=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;

        var parts = argument[option.Length..].Split(';');
        string name = parts[0].Trim();
        static int Part(string[] p, int i, int fallback) => p.Length > i && int.TryParse(p[i], out var v) ? v : fallback;
        int frames = Math.Max(10, Part(parts, 1, 300));
        int width = Part(parts, 2, 3840), height = Part(parts, 3, 2160);
        string output = Path.Combine(Path.GetTempPath(), "floe-bench-desktop.txt");
        try
        {
            using var scene = Desktop.DesktopScenes.Create(name) ?? throw new ArgumentException("unknown desktop scene: " + name);
            var device = GpuDevice.Create();
            try
            {
                var context = device.ImmediateContext;
                using var texture = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1,
                    BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
                using var target = device.CreateRenderTargetView(texture, null);
                using var done = device.CreateQuery(new QueryDescription(QueryType.Event));
                using var disjoint = device.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
                using var t0 = device.CreateQuery(new QueryDescription(QueryType.Timestamp));
                using var t1 = device.CreateQuery(new QueryDescription(QueryType.Timestamp));
                var gpu = new double[frames];
                scene.Initialize(device);
                scene.Resize(width, height);
                var frame = new GpuFrame();
                var times = new double[frames];
                for (int index = -30; index < frames; index++)
                {
                    float time = 8f + (Math.Max(0, index) / 60f);
                    frame.Dt = 1f / 60f;
                    frame.Time = time;
                    frame.Fade = 1;
                    frame.Width = width;
                    frame.Height = height;
                    frame.PixelsPerDip = 1;
                    MockFrame(frame, time);
                    long begin = System.Diagnostics.Stopwatch.GetTimestamp();
                    context.Begin(disjoint);
                    context.End(t0);
                    context.ClearRenderTargetView(target, new Color4(0, 0, 0, 1));
                    scene.Render(context, target, frame);
                    context.End(t1);
                    context.End(disjoint);
                    context.End(done);
                    while (!context.IsDataAvailable(done)) System.Threading.Thread.SpinWait(50);
                    if (index >= 0)
                    {
                        times[index] = (System.Diagnostics.Stopwatch.GetTimestamp() - begin) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        while (!context.IsDataAvailable(disjoint)) System.Threading.Thread.SpinWait(50);
                        var dj = context.GetData<QueryDataTimestampDisjoint>(disjoint, AsyncGetDataFlags.None);
                        ulong a = context.GetData<ulong>(t0, AsyncGetDataFlags.None), b = context.GetData<ulong>(t1, AsyncGetDataFlags.None);
                        gpu[index] = dj.Disjoint ? double.NaN : (b - a) * 1000.0 / dj.Frequency;
                    }
                }

                scene.ReleaseDevice();
                Array.Sort(times);
                var clean = gpu.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToArray();
                string g = clean.Length == 0 ? "gpu=?" : $"gpu avg={clean.Average():F2}ms p95={clean[(int)(clean.Length * .95)]:F2}ms";
                File.AppendAllText(output, $"{name} {width}x{height} wall avg={times.Average():F2}ms p95={times[(int)(frames * .95)]:F2}ms {g}{Environment.NewLine}");
            }
            finally
            {
                device.ImmediateContext.ClearState();
                device.Dispose();
            }
        }
        catch (Exception ex)
        {
            File.AppendAllText(output, $"{name} error {ex.Message}{Environment.NewLine}");
            Environment.ExitCode = 1;
        }

        return true;
    }

    public static bool TryRenderLook(string[] args)
    {
        // --clear-top=f: the spans start that far down the strip (0..1), as over the taskbar
        if (args.FirstOrDefault(a => a.StartsWith("--clear-top=", StringComparison.OrdinalIgnoreCase)) is { } topArg
            && float.TryParse(topArg["--clear-top=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var clearTop))
            _lookClearTop = Math.Clamp(clearTop, 0, 1);
        if (args.FirstOrDefault(a => a.StartsWith("--clear=", StringComparison.OrdinalIgnoreCase)) is { } clearArg)
        {
            _lookClear = clearArg["--clear=".Length..].Split(',')
                .Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }

        if (args.FirstOrDefault(a => a.StartsWith("--shrink=", StringComparison.OrdinalIgnoreCase)) is { } shrinkArg
            && float.TryParse(shrinkArg["--shrink=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var small))
            _lookShrink = Math.Clamp(small, .1f, 1);

        const string option = "--render-gpu-look=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;
        // --milk: the BR looks render in MilkDrop mode (the settings are not loaded on this path)
        BladeRunner.BrScene.MilkMode = args.Contains("--milk", StringComparer.OrdinalIgnoreCase);
        // --themed: in the colours of the profile (--profile=...), which only its settings know
        if (args.Contains("--themed", StringComparer.OrdinalIgnoreCase)) GlassSettings.Load();

        var parts = argument[option.Length..].Split(';');
        string lookName = parts[0].Trim();
        string folder = parts.Length > 1 && parts[1].Length > 0
            ? Path.GetFullPath(parts[1])
            : Path.Combine(Path.GetTempPath(), "floe-look-" + lookName);
        int frames = parts.Length > 2 && int.TryParse(parts[2], out var count) ? Math.Max(1, count) : 30;
        float start = parts.Length > 3
            && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at)
                ? at
                : 8f;

        try
        {
            // DockLight:Kind is a light of the glass dock, drawn at the dock's size (give width;height;pixelsPerDip)
            DockLight light = default;
            Enum.TryParse(args.FirstOrDefault(x => x.StartsWith("--neontint=", StringComparison.OrdinalIgnoreCase))?["--neontint=".Length..], true, out NeonTint tint);
            VisualizerStyle look = default;
            bool dockLight = lookName.StartsWith("DockLight:", StringComparison.OrdinalIgnoreCase) && Enum.TryParse(lookName[10..], true, out light);
            var liquid = lookName.Equals("DockLiquid", StringComparison.OrdinalIgnoreCase) ? new DockLiquidScene() : null;
            // DockSmoke:Wind is the smoke off the dock's outer line, round a dock with 70 DIP of room (100 above)
            SmokeStyle edge = default;
            var smoke = lookName.StartsWith("DockSmoke:", StringComparison.OrdinalIgnoreCase) && Enum.TryParse(lookName[10..], true, out edge) ? new DockSmokeScene(edge) : null;
            if (liquid is null && smoke is null && !dockLight && (!Enum.TryParse<VisualizerStyle>(lookName, true, out look) || !GpuSceneCatalog.Has(look)))
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "render-error.txt"), $"unknown visualizer look: {lookName}");
                Environment.ExitCode = 2;
                return true;
            }

            string liquidLog = "";
            // --raw: the light with its own alpha, not laid over the backdrop
            _raw = args.Contains("--raw", StringComparer.OrdinalIgnoreCase);
            // DockLiquid is the dock's liquid under a made-up hand: rest, a stroke to the right, back, then a shake
            using IGpuScene scene = liquid is not null ? liquid : smoke is not null ? smoke : dockLight && light == DockLight.Ribbon ? new DockRibbonScene() : dockLight ? new DockLightScene(light) { Tint = tint, Start = 61.5f } : GpuSceneCatalog.Create(look);
            try
            {
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                foreach (var field in new[] { "_showSource", "_feedbackSource" })
                {
                    if (typeof(FeedbackGpuScene).GetField(field, flags)?.GetValue(scene) is string source)
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(Path.Combine(folder, field.TrimStart('_') + ".hlsl"), source);                    }
                }
            }
            catch
            {
                // diagnostics only
            }

            // optional strip size and dock gap, so a look can be judged at the taskbar's 48 DIP:
            // ;width;height;pixelsPerDip;dockLeft;dockRight
            static float Part(string[] p, int i, float fallback) => p.Length > i
                && float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
            int width = (int)Part(parts, 4, 3840), height = (int)Part(parts, 5, 126);
            float ppd = Part(parts, 6, 1.5f), dockLeft = Part(parts, 7, .37f), dockRight = Part(parts, 8, .63f);
            // --wav=file: a 48 kHz mono 16-bit recording through the live analyser instead of the mock track
            var wavArg = args.FirstOrDefault(x => x.StartsWith("--wav=", StringComparison.OrdinalIgnoreCase));
            var samples = wavArg is null ? null : MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(wavArg["--wav=".Length..]).AsSpan(44)).ToArray();
            using var listener = samples is null ? null : new Floe.Core.Interop.AudioSpectrum(false) { Dreams = false };
            // --calm: the mock track through AudioCalm, as the live layer hands the music to its scene
            var calm = args.Any(x => x.Equals("--calm", StringComparison.OrdinalIgnoreCase)) ? new Floe.Core.Interop.AudioCalm() : null;
            RenderFrames(scene, width, height, ppd, frames, (frame, index) =>
            {
                if (listener is null)
                {
                    MockFrame(frame, start + (index / 30f));
                }
                else
                {
                    var chunk = new float[1600];
                    int from = (int)(start * 48000) + (index * chunk.Length);
                    for (int s = 0; s < chunk.Length && from + s < samples!.Length; s++) chunk[s] = samples[from + s] / 32768f;
                    listener.Feed(chunk, 48000);
                    listener.Read(frame.Audio, 1 / 30.0);
                }

                calm?.Apply(frame.Audio, 1f / 30f);
                if (liquid is not null)
                {
                    float across = DockLiquidScene.PreviewHand(index / 30f);
                    liquid.Pointer = across * width / ppd;
                    liquidLog += FormattableString.Invariant($"{index},{across:0.0000},{liquid.Spilled:0.000},{liquid.SurfaceAt(0, width / ppd):0.0},{liquid.SurfaceAt(width / ppd, width / ppd):0.0}\n");
                }
                // --swell=26: the dock's light with the top edge raised that much in the middle, as under the pointer
                if (scene is IDockLight inDock && float.TryParse(args.FirstOrDefault(x => x.StartsWith("--swell=", StringComparison.OrdinalIgnoreCase))?["--swell=".Length..],
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float swell))
                {
                    inDock.Dock = new DockOutline(0, 34, width / ppd, (height / ppd) - 34, 22, swell, width / ppd / 2);
                }

                if (smoke is not null)
                {
                    smoke.Dock = new DockOutline(70, 100, (width / ppd) - 140, 42, 13.6f);
                    // --storm=.4: the pointer on the dock that far along it, from the first second on
                    if (index >= 30 && float.TryParse(args.FirstOrDefault(x => x.StartsWith("--storm=", StringComparison.OrdinalIgnoreCase))?["--storm=".Length..],
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float storm))
                    {
                        smoke.Storm = 1;
                        smoke.Dock = smoke.Dock with { Swell = 9, Middle = 70 + (storm * smoke.Dock.Width) };
                    }

                    float[][] icons = [[1, .8f, .2f], [.3f, .6f, 1], [1, 1, 1], [1, .5f, .35f], [1, 1, 1], [.15f, .9f, .4f], [.2f, .65f, 1], [1, 1, 1]];
                    smoke.Colours = Enumerable.Range(0, DockSmokeScene.Tones).SelectMany(i => new[] { icons[i / 3][0], icons[i / 3][1], icons[i / 3][2], 1f }).ToArray();
                }

                frame.DockLeft = dockLeft;
                frame.DockRight = dockRight;
            }, folder, LookEdge(args));
            File.WriteAllText(
                Path.Combine(folder, "render-info.txt"),
                liquidLog + $"{look}: {width}x{height} at {ppd} px/dip, dock {dockLeft}..{dockRight}, {frames} frames from t={start:0.00}s of the 16 s mock track, "
                + "composited over #0B0E14.\n");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Floe.Gpu] look preview failed: {ex}");
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "render-error.txt"), ex.ToString());
            }
            catch
            {
                // nothing else to report with
            }

            Environment.ExitCode = 1;
        }

        return true;
    }

    // The design harness's mock track, in C#: a 16 s loop at 120 BPM with intro/build/drop/breakdown,
    // 24 log bands and the three onsets, so the offscreen frames move like a song does.
    private static void MockFrame(GpuFrame frame, float tRaw)
    {
        const float beat = 0.5f;
        const float bar = 4 * beat;
        float t = ((tRaw % 16f) + 16f) % 16f;
        frame.Time = tRaw;
        frame.Dt = 1f / 30f;
        frame.Fade = 1f - SmoothStep(15.25f, 15.95f, t);
        // a new song at 10.5 s of every loop, so a look that answers a track change can be seen doing it
        frame.CoverVersion = ((int)MathF.Floor(tRaw / 16f) * 2) + (t >= 10.5f ? 1 : 0);

        bool intro = t < 4f, build = t >= 4f && t < 8f, drop = t >= 8f && t < 12f;
        float inBeat = (t % beat) / beat;
        int beatInBar = (int)((t % bar) / beat);
        float kick = drop
            ? MathF.Exp(-inBeat * 9f)
            : build && beatInBar % 2 == 0
                ? 0.85f * MathF.Exp(-inBeat * 9f)
                : intro && beatInBar == 0
                    ? 0.55f * MathF.Exp(-inBeat * 9f)
                    : t >= 12f && beatInBar % 2 == 0
                        ? MathF.Exp(-inBeat * 9f) * Math.Clamp(1f - (t - 12f) / 4f, 0f, 1f)
                        : 0f;

        float posInBar = t % bar;
        float snareAge = posInBar >= beat && posInBar < 2 * beat ? posInBar - beat
            : posInBar >= 3 * beat ? posInBar - 3 * beat
            : 10f;
        float snare = build || drop ? MathF.Exp(-snareAge / beat * 11f) : 0f;
        float eighth = (t % (beat / 2f)) / (beat / 2f);
        float hat = build || drop ? MathF.Exp(-eighth * 20f) : 0f;
        bool silent = t > 15.2f;

        float baseLevel = intro ? 0.30f
            : build ? 0.30f + 0.55f * SmoothStep(4f, 8f, t)
            : drop ? 0.92f
            : 0.92f * (1f - SmoothStep(12f, 15.2f, t)) + 0.03f;

        var audio = frame.Audio;
        audio.Level = silent ? 0f : Math.Clamp(baseLevel * (0.86f + 0.14f * kick), 0f, 1f);
        audio.Bass = silent ? 0f : Math.Clamp(0.06f + 0.78f * kick + 0.10f * (0.5f + 0.5f * MathF.Sin(t * 1.1f)), 0f, 1f);
        audio.Mid = silent ? 0f : Math.Clamp(0.10f + 0.34f * (0.5f + 0.5f * MathF.Sin((t * 2.3f) + 1.2f)) + 0.30f * audio.Level, 0f, 1f);
        audio.Treble = silent ? 0f : Math.Clamp(0.06f + 0.66f * hat + 0.12f * (0.5f + 0.5f * MathF.Sin(t * 3.7f)), 0f, 1f);
        audio.Balance = 0.40f * MathF.Sin(2f * MathF.PI * t / 16f);
        audio.Kick = kick;
        audio.Snare = snare;
        audio.Hat = hat;

        for (int i = 0; i < audio.Bands.Length; i++)
        {
            float u = i / (float)Math.Max(1, audio.Bands.Length - 1);
            float low = MathF.Exp(-u * 6.5f);
            float mid = MathF.Exp(-MathF.Pow((u - 0.42f) / 0.27f, 2f));
            float high = MathF.Exp(-MathF.Pow((u - 0.86f) / 0.18f, 2f));
            float wobble = 0.5f + 0.5f * MathF.Sin((t * (0.8f + (i * 0.13f))) + (i * 1.7f));
            float value = 0.02f
                + (0.58f * low * (0.30f + (0.78f * kick)))
                + (0.46f * mid * (0.22f + (0.62f * audio.Mid)) * (0.55f + (0.45f * wobble)))
                + (0.55f * high * (0.16f + (0.84f * hat)));
            value *= silent ? 0f : 0.92f + (0.08f * MathF.Sin((i * 3.1f) + (t * 0.9f)));
            audio.Bands[i] = Math.Clamp(value, 0f, 1f);
        }
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static byte[] ReadPixels(ID3D11DeviceContext context, ID3D11Texture2D staging, int width, int height)
    {
        int stride = width * 4;
        var pixels = new byte[stride * height];
        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(mapped.DataPointer, y * (int)mapped.RowPitch), pixels, y * stride, stride);
            }
        }
        finally
        {
            context.Unmap(staging, 0);
        }

        return pixels;
    }

    // The scene writes premultiplied BGRA; the PNG is the same light over the dock's dark backdrop.
    private static void Composite(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int alpha = pixels[i + 3];
            int inverse = 255 - alpha;
            pixels[i] = (byte)Math.Min(255, pixels[i] + (((BackdropB * inverse) + 127) / 255));
            pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + (((BackdropG * inverse) + 127) / 255));
            pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + (((BackdropR * inverse) + 127) / 255));
            pixels[i + 3] = 255;
        }
    }

    private static void Save(byte[] pixels, int width, int height, string path)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
