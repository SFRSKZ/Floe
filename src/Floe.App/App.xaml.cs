using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floe.App.Windows;
using Floe.Core.Interop;
using Floe.Core.Services;

namespace Floe.App;

public partial class App : Application
{
    private bool _hideTaskbar;
    private bool _dockRunning;
    // held for the dock's whole life so a second start can tell it is running
    private System.Threading.Mutex? _singleInstance;

    // the exe name (FloeOne): the note of what Windows had is kept under it
    private static string ProductName => System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "Floe");
    private DispatcherTimer? _taskbarTimer;
    private string[] _startupArgs = Array.Empty<string>();

    /// <summary>
    /// Saves the other profile as the next one and starts Floe One again: the glass themes and CP77 keep
    /// separate settings, and every part of the dock reads its settings once at start.
    /// </summary>
    public static void SwitchProfile(string profile, string? glassTheme)
    {
        Floe.Core.Services.Profiles.Switch(profile, glassTheme);
        Log($"profile: switching to {profile}{(glassTheme is null ? "" : " theme=" + glassTheme)}, restarting");
        try
        {
            if (Environment.ProcessPath is { } exe)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, $"--wait-pid={Environment.ProcessId}") { UseShellExecute = false });
            }
        }
        catch (Exception ex)
        {
            Log($"profile: restart failed: {ex.Message}");
        }

        Current.Shutdown();
    }

    // a restart for a profile switch waits for the old dock to let go of its settings and its single-instance lock
    private static void WaitForPreviousDock(string[] args)
    {
        var arg = args.FirstOrDefault(a => a.StartsWith("--wait-pid=", StringComparison.OrdinalIgnoreCase));
        if (arg is null || !int.TryParse(arg["--wait-pid=".Length..], out var pid)) return;
        try
        {
            using var previous = System.Diagnostics.Process.GetProcessById(pid);
            if (!previous.WaitForExit(10000)) Log($"profile: previous dock {pid} still running after 10 s");
        }
        catch
        {
            // already gone
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        WaitForPreviousDock(e.Args);
        // Before anything reads settings: bring them over from the MacDock days, then from the two old docks,
        // and pick the profile (glass or CP77) this run uses.
        Floe.Core.Services.LegacyMigration.Run(Environment.ProcessPath);
        Floe.Core.Services.Profiles.Initialize(e.Args);
        Log($"profile: {Floe.Core.Services.Profiles.Active} ({Floe.Core.Services.Profiles.Root})");
        Services.DockSettings.Load();
        _startupArgs = e.Args;

        // FLOE_WEAK stands in for a low-end PC: two cores, and with FLOE_WEAK=gpu no GPU either.
        if (Environment.GetEnvironmentVariable("FLOE_WEAK") is { } weak)
        {
            if (weak.Equals("gpu", StringComparison.OrdinalIgnoreCase))
            {
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            }
            System.Diagnostics.Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)0x3;
        }
        Services.Performance.Load();

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                Floe.Core.Services.FloeLog.Write($"CRASH: {args.Exception}");
            }
            catch
            {
                // logging must never throw
            }

            // Once the dock is up, log and keep it running after an exception. Startup failures and render
            // runs still crash so the process does not linger invisibly.
            args.Handled = _dockRunning;
        };

        // Fatal exceptions on background threads cannot be handled; at least bring the
        // taskbar back before the process goes away.
        AppDomain.CurrentDomain.UnhandledException += (_, _) => GiveTaskbarBack();

        if (TryRunDiagnostic(e.Args))
        {
            Shutdown();
            return;
        }

        var gpuBackdropTest = e.Args
            .FirstOrDefault(a => a.StartsWith("--gpu-backdrop-test=", StringComparison.OrdinalIgnoreCase))?["--gpu-backdrop-test=".Length..];
        if (gpuBackdropTest is not null)
        {
            RunGpuBackdropTest(gpuBackdropTest.Trim('"'));
            return;
        }

        // the benchmarks run their own windows and quit when done
        if (Services.PerfBench.TryStart(e.Args)) return;
        if (Floe.App.Windows.SettingsPreview.TryShow(e.Args)) return;
        if (Floe.App.Windows.ButtonGlyphPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Floe.App.Windows.DesktopGlyphPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.ActiveIcon.ClickGlassPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.LedScreenPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Chromatic.ChromaticPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Glass.LiquidGlassPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Glass.DropLensPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.MetalRim.MetalRimPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.VisualizerPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.HologramPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.SculptedPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.CubePreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.StardustPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.StardustGpuPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.MeltGpuPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.LedPassPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.HologramGpuPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.CubeGpuPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.SilkContourPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Floe.App.Windows.SettingsPreview.TryRenderSequence(e.Args)) { Shutdown(); return; }
        if (Floe.App.Windows.SettingsPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.DozeDissolvePreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Visualizer.CubesIntroPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Derezz.DerezzPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Derezz.ParticlePreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Derezz.SmokePreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Services.DotMatrixIconsPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Services.ThemeGlyphsPreview.TryRender(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryRenderTest(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryRenderLook(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryRenderMove(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryBenchLook(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryRenderDesktop(e.Args)) { Shutdown(); return; }
        if (Effects.Gpu.GpuOffscreen.TryBenchDesktop(e.Args)) { Shutdown(); return; }
        if (e.Args.FirstOrDefault(a => a.StartsWith("--diag-jumplist=", StringComparison.OrdinalIgnoreCase)) is { } jumpArg)
        {
            // the Jump List of a dock target (exe, .lnk or shell:AppsFolder), written next to the log
            var text = Services.JumpLists.Describe(IntPtr.Zero, jumpArg["--diag-jumplist=".Length..]);
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "floe-jumplist.txt"), text + Environment.NewLine);
            Shutdown();
            return;
        }

        if (TryRenderSettings(e.Args))
        {
            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--dumpmatch", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var lines = new System.Text.StringBuilder();
                var windows = Floe.Core.Interop.AppWindows.Enumerate(System.Diagnostics.Process.GetCurrentProcess().Id);
                var pinned = Floe.Core.Services.PinnedAppsProvider.Load()
                    .Select(a => new Floe.App.ViewModels.DockItemViewModel(a))
                    .ToList();

                lines.AppendLine("WINDOWS:");
                foreach (var window in windows)
                {
                    var match = pinned.FirstOrDefault(vm => Floe.App.Services.AppMatcher.Matches(vm, window));
                    lines.AppendLine($"  {window.ProcessName} | {window.Title} | {window.ProcessPath} | {window.AppId} => {(match is null ? "(none)" : match.Name)}");
                }

                lines.AppendLine("PINNED:");
                foreach (var vm in pinned)
                {
                    lines.AppendLine($"  {vm.Name} proc='{vm.ProcessName}' target='{vm.App.Target}'");
                }

                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "floe-match.log"), lines.ToString());
            }
            catch
            {
                // diagnostics must never crash
            }

            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--dumpcolors", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var lines = new System.Text.StringBuilder();
                foreach (var app in Floe.Core.Services.PinnedAppsProvider.Load())
                {
                    var icon = Floe.App.Services.IconService.GetIcon(app);
                    var colors = Floe.App.Services.IconService.GetIconColors(icon, 3);
                    lines.AppendLine($"{app.Name}: {colors[0]} {colors[1]} {colors[2]}");
                }

                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "floe-colors.log"), lines.ToString());
            }
            catch
            {
                // diagnostics must never crash
            }

            Shutdown();
            return;
        }

        if (e.Args.FirstOrDefault(a => a.StartsWith("--clicksound", StringComparison.OrdinalIgnoreCase)) is { } soundArg)
        {
            // Writes the click voices to a WAV so they can be heard without the dock.
            var target = soundArg.Contains('=') ? soundArg[(soundArg.IndexOf('=') + 1)..] : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "floe-click.wav");
            Floe.App.Services.ClickSound.Export(target);
            Shutdown();
            return;
        }

        var autoHide = e.Args.Any(a => a.Equals("--autohide", StringComparison.OrdinalIgnoreCase));

        var blurArg = e.Args
            .FirstOrDefault(a => a.StartsWith("--blur=", StringComparison.OrdinalIgnoreCase))?["--blur=".Length..];
        if (blurArg is not null && double.TryParse(blurArg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var blurRadius) && blurRadius > 0)
        {
            Floe.App.Services.BlurSettings.Radius = blurRadius;
        }

        var renderPath = e.Args
            .FirstOrDefault(a => a.StartsWith("--render=", StringComparison.OrdinalIgnoreCase))?["--render=".Length..];

        // one dock per product: a second start (a shortcut clicked while the dock runs) leaves at once
        if (renderPath is null)
        {
            _singleInstance = new System.Threading.Mutex(true, $@"Local\Floe.Dock.{System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "Floe")}", out var first);
            if (!first)
            {
                Log("another dock is already running; this one leaves");
                Shutdown();
                return;
            }
        }

        // A dock that starts (an update, a restart) while a full-screen game is in front would raise its windows,
        // take the app bar and hide the taskbar over the game in the middle of a frame: Battlefield 6 died on
        // Present with DXGI_ERROR_INVALID_CALL that way. It waits until the game has left the front.
        if (renderPath is null && Services.DockSettings.HideOnFullscreen && Floe.Core.Interop.ScreenInput.IsForegroundFullscreen())
        {
            WaitOutFullscreen(() => StartDock(e, renderPath, autoHide));
            return;
        }

        StartDock(e, renderPath, autoHide);
    }

    /// <summary>
    /// Holds the start until no full-screen window is in front, checked once a second. Two clear checks in a row,
    /// and a real foreground window: a game switching modes has no foreground window for a moment.
    /// </summary>
    private void WaitOutFullscreen(Action start)
    {
        Log("a full-screen app is in front: the dock starts once it leaves");
        var clear = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            var inFront = Floe.Core.Interop.ScreenInput.GetForegroundHandle() == IntPtr.Zero
                || Floe.Core.Interop.ScreenInput.IsForegroundFullscreen();
            clear = inFront ? 0 : clear + 1;
            if (clear < 2) return;
            timer.Stop();
            Log("the full-screen app left: the dock starts");
            start();
        };
        timer.Start();
    }

    private void StartDock(StartupEventArgs e, string? renderPath, bool autoHide)
    {
        if (renderPath is null)
        {
            // older docks turned the taskbar left; Floe One moves the Start menu instead and gives that setting back
            if (TaskbarAlignment.RestoreOnce(Product.Legacy, Product.Exe) is { } restored) Log($"taskbar alignment: {restored}");
            ConfigureTaskbarPreference(restoreWhenVisible: true);
            Services.DockSettings.Changed += OnDockSettingsChanged;
            Exit += (_, _) =>
            {
                _taskbarTimer?.Stop();
                Services.DockSettings.Changed -= OnDockSettingsChanged;
                GiveTaskbarBack();
            };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => GiveTaskbarBack();
        }

        if (renderPath is null
            && !e.Args.Any(a => a.Equals("--no-autostart", StringComparison.OrdinalIgnoreCase))
            && Environment.ProcessPath is { } exePath)
        {
            AutoStart.EnsureDefault(exePath);
        }

        var blur = renderPath is null
            && !e.Args.Any(a => a.Equals("--no-blur", StringComparison.OrdinalIgnoreCase));

        // --taskbar=strip|crown: the dock as a taskbar for this run, live or rendered, without touching the saved choice
        if (e.Args.FirstOrDefault(a => a.StartsWith("--taskbar=", StringComparison.OrdinalIgnoreCase)) is { } taskbarArg
            && Enum.TryParse<Services.TaskbarLayout>(taskbarArg["--taskbar=".Length..], true, out var taskbarLayout))
        {
            Services.DockSettings.PreviewTaskbar(taskbarLayout);
        }

        // --edge=top|left|right renders the dock on another screen edge without touching the saved choice
        if (renderPath is not null
            && e.Args.FirstOrDefault(a => a.StartsWith("--edge=", StringComparison.OrdinalIgnoreCase)) is { } edgeArg
            && Enum.TryParse<Floe.Core.Models.DockEdge>(edgeArg["--edge=".Length..], true, out var edge))
        {
            Services.DockSettings.PreviewEdge(edge);
        }

        if (renderPath is null) Services.HangWatch.Start(Dispatcher);
        var dock = new DockWindow
        {
            AutoHide = renderPath is null && autoHide,
            BlurBackdrop = blur,
            ReserveScreenSpace = renderPath is null,
        };
        dock.Show();
        _dockRunning = renderPath is null;

        if (renderPath is not null)
        {
            var hoverArg = e.Args.FirstOrDefault(a => a.StartsWith("--hover=", StringComparison.OrdinalIgnoreCase))?["--hover=".Length..];
            dock.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                if (hoverArg is not null && double.TryParse(hoverArg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hoverX))
                {
                    dock.PreviewHover(hoverX);
                }

                var auraArg = e.Args
                    .FirstOrDefault(a => a.StartsWith("--aura=", StringComparison.OrdinalIgnoreCase))?["--aura=".Length..];
                if (auraArg is not null)
                {
                    dock.PreviewAura(auraArg);
                }

                var fxArg = e.Args.FirstOrDefault(a => a.StartsWith("--fx=", StringComparison.OrdinalIgnoreCase))?["--fx=".Length..].Split(':');
                if (fxArg is { Length: 2 }) dock.PreviewCyberFx(fxArg[0], double.Parse(fxArg[1], System.Globalization.CultureInfo.InvariantCulture));

                var backgroundArg = e.Args
                    .FirstOrDefault(a => a.StartsWith("--renderbg=", StringComparison.OrdinalIgnoreCase))?["--renderbg=".Length..];
                RenderDock(dock, renderPath, backgroundArg);
                Shutdown();
            });
        }
    }

    /// <summary>
    /// The taskbar preference in effect: the setting as --keep-taskbar / --hide-taskbar override it. The dock lays
    /// itself out by this, so placement and hiding never disagree.
    /// </summary>
    internal static bool HidesTaskbar { get; private set; }

    private void OnDockSettingsChanged()
        => ConfigureTaskbarPreference(restoreWhenVisible: true);

    private void ConfigureTaskbarPreference(bool restoreWhenVisible)
    {
        _hideTaskbar = Floe.Core.Services.TaskbarPreference.HidesTaskbar(Services.DockSettings.HidesWindowsTaskbar, _startupArgs);
        HidesTaskbar = _hideTaskbar;

        if (_hideTaskbar)
        {
            TaskbarController.Hide();
            _taskbarTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _taskbarTimer.Tick -= EnforceTaskbarPreference;
            _taskbarTimer.Tick += EnforceTaskbarPreference;
            _taskbarTimer.Start();
        }
        else
        {
            _taskbarTimer?.Stop();
            if (restoreWhenVisible) TaskbarController.Show();
        }

        // a dock that slides away reserves nothing: the hidden taskbar must not hold an empty band under the windows
        _yieldTaskbarSpace = _hideTaskbar && (Services.DockSettings.AutoHide || _startupArgs.Contains("--autohide", StringComparer.OrdinalIgnoreCase));
        TaskbarController.YieldSpace(_yieldTaskbarSpace, TaskbarNote);
    }

    private bool _yieldTaskbarSpace;

    private static string TaskbarNote => Profiles.Shared("taskbar-yields.txt");

    private static void GiveTaskbarBack()
    {
        TaskbarController.Show();
        TaskbarController.YieldSpace(false, TaskbarNote);
    }

    private void EnforceTaskbarPreference(object? sender, EventArgs e)
    {
        if (_hideTaskbar && !TaskbarController.IsHidden())
        {
            Log($"the Windows taskbar was showing, hidden again fg='{Floe.Core.Interop.ScreenInput.GetForegroundInfo().ProcessName}'");
            TaskbarController.Hide();
        }

        // Explorer may have restarted, or the setting been changed in Windows
        if (_yieldTaskbarSpace) TaskbarController.YieldSpace(true, TaskbarNote);
    }

    private static bool TryRenderSettings(string[] args)
    {
        var path = args
            .FirstOrDefault(a => a.StartsWith("--rendersettings=", StringComparison.OrdinalIgnoreCase))?["--rendersettings=".Length..];
        if (path is null)
        {
            return false;
        }

        try
        {
            Floe.App.Services.GlassSettings.Load();
            var window = new SettingsWindow();
            window.Show();
            window.UpdateLayout();

            // --settings-icons and friends pick the tab the still shows, like --render-settings
            if (args.Contains("--settings-glass", StringComparer.OrdinalIgnoreCase)) window.TabLook.IsChecked = true;
            if (args.Contains("--settings-icons", StringComparer.OrdinalIgnoreCase)) window.TabIcons.IsChecked = true;
            if (args.Contains("--settings-visualizer", StringComparer.OrdinalIgnoreCase)) window.TabVisualizer.IsChecked = true;
            if (args.Contains("--settings-desktop", StringComparer.OrdinalIgnoreCase)) window.TabDesktop.IsChecked = true;
            if (args.Contains("--settings-dock", StringComparer.OrdinalIgnoreCase)) window.TabDock.IsChecked = true;
            if (args.Contains("--settings-general", StringComparer.OrdinalIgnoreCase)) window.TabGeneral.IsChecked = true;
            // let the tab fade and the ring sizes settle before the still is taken
            var settle = System.Diagnostics.Stopwatch.StartNew();
            while (settle.Elapsed.TotalMilliseconds < 400)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                System.Threading.Thread.Sleep(30);
            }

            window.UpdateLayout();

            var width = (int)Math.Ceiling(window.ActualWidth);
            var height = (int)Math.Ceiling(window.ActualHeight);
            var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            if (window.Content is Visual root)
            {
                target.Render(root);

                // the software rasterizer skips ps_3_0; add the rims from the WARP renderer
                try
                {
                    var visual = new DrawingVisual();
                    using (var context = visual.RenderOpen())
                    {
                        context.DrawImage(target, new Rect(0, 0, width, height));
                        window.DrawMetalRims(context, root);
                    }
                    var composite = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    composite.Render(visual);
                    target = composite;
                }
                catch
                {
                    // keep the plain settings render when the diagnostic overlay fails
                }
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var stream = System.IO.File.Create(path);
            encoder.Save(stream);
        }
        catch
        {
            // diagnostics must never crash
        }

        return true;
    }

    // --gpu-backdrop-test=<png>: runs the live GPU backdrop against a small hidden window, so the
    // capture can be checked without starting the dock. Writes the first half-res, blurred strip.
    private static void RunGpuBackdropTest(string path)
    {
        var area = SystemParameters.WorkArea;
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Opacity = 0.01,
            Width = 800,
            Height = 120,
            Left = area.Left + ((area.Width - 800) / 2),
            Top = area.Bottom - 128,
        };
        window.Show();

        byte[]? pixels = null;
        int width = 0, height = 0, stride = 0;
        var capture = Services.GpuBackdropCapture.TryCreate(window, (data, w, h, s) =>
        {
            pixels = (byte[])data.Clone();
            width = w;
            height = h;
            stride = s;
        }, null, () => 12);

        void Finish(bool ok)
        {
            try
            {
                if (ok && pixels is not null)
                {
                    var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = System.IO.File.Create(path);
                    encoder.Save(stream);
                    Console.WriteLine($"gpu-backdrop: {width}x{height} ok");
                }
                else
                {
                    Console.WriteLine("gpu-backdrop: unsupported/timeout");
                }
            }
            catch (Exception)
            {
                Console.WriteLine("gpu-backdrop: unsupported/timeout");
            }

            Console.Out.Flush();
            capture?.Dispose();
            window.Close();
            Current.Shutdown();
        }

        if (capture is null)
        {
            Finish(false);
            return;
        }

        // presents arrive through the dispatcher, so the wait has to leave it running
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            if (pixels is not null)
            {
                timer.Stop();
                Finish(true);
            }
            else if (clock.Elapsed > TimeSpan.FromSeconds(5))
            {
                timer.Stop();
                Finish(false);
            }
        };
        timer.Start();
    }

    private static void RenderDock(DockWindow dock, string path, string? backgroundPath)
    {
        var width = (int)Math.Ceiling(dock.Width);
        var height = (int)Math.Ceiling(dock.Height);

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            if (backgroundPath is not null && System.IO.File.Exists(backgroundPath))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(backgroundPath);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                var left = dock.Left;
                var top = dock.Top;
                context.DrawImage(bitmap, new Rect(-left, -top, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight));
            }
            else
            {
                var background = new LinearGradientBrush(
                    Color.FromRgb(30, 90, 150),
                    Color.FromRgb(150, 70, 90),
                    45);
                context.DrawRectangle(background, null, new Rect(0, 0, width, height));
            }

            // off the bottom edge the stage is turned onto its edge: the window's own tree carries that turn
            Visual source = Services.DockSettings.Edge == Floe.Core.Models.DockEdge.Bottom || VisualTreeHelper.GetChildrenCount(dock) == 0
                ? dock.Stage
                : (Visual)VisualTreeHelper.GetChild(dock, 0);
            var brush = new VisualBrush(source)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                // the window's own rectangle: a taskbar's capsule reaches past the window before its scale brings it
                // in, and the content's bounds would shift the picture
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, width, height),
            };
            context.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);

        try
        {
            Floe.Core.Services.FloeLog.Write($"render: {dock.DebugInfo} rendered={width}x{height}");
        }
        catch
        {
            // ignore diagnostics failures
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }

    private static bool TryRunDiagnostic(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith("--test-activate=", StringComparison.OrdinalIgnoreCase))
            {
                var processName = arg["--test-activate=".Length..];
                var hwnd = WindowFinder.FindMainWindow(processName);
                var activated = hwnd != IntPtr.Zero && WindowActivator.Activate(hwnd);
                Log($"test-activate '{processName}': hwnd={hwnd} activated={activated}");
                return true;
            }

            if (arg.StartsWith("--test-find=", StringComparison.OrdinalIgnoreCase))
            {
                var processName = arg["--test-find=".Length..];
                var hwnd = WindowFinder.FindMainWindow(processName);
                Log($"test-find '{processName}': hwnd={hwnd}");
                return true;
            }

            if (arg.StartsWith("--test-shellmenu=", StringComparison.OrdinalIgnoreCase))
            {
                var path = arg["--test-shellmenu=".Length..].Trim('"');
                var ok = ShellContextMenu.Show(IntPtr.Zero, path, 0, 0, null, showMenu: false);
                Log($"test-shellmenu '{path}': ok={ok}");
                return true;
            }

            // reads every 16 kHz mono .wav of a folder as a voice command and writes what it would do into voice.txt there
            if (arg.StartsWith("--test-voice=", StringComparison.OrdinalIgnoreCase))
            {
                var folder = arg["--test-voice=".Length..].Trim('"');
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "voice.txt"), Services.Voice.VoiceProbe.Run(folder));
                return true;
            }

            if (arg.Equals("--test-windows", StringComparison.OrdinalIgnoreCase))
            {
                var self = System.Diagnostics.Process.GetCurrentProcess().Id;
                var windows = AppWindows.Enumerate(self);
                foreach (var name in windows.Select(w => w.ProcessName).Distinct().OrderBy(n => n))
                {
                    Log($"test-windows: {name}");
                }

                Log($"test-windows: total={windows.Count} distinct={windows.Select(w => w.ProcessName).Distinct().Count()}");
                return true;
            }
        }

        return false;
    }

    private static void Log(string message)
    {
        try
        {
            Floe.Core.Services.FloeLog.Write(message);
        }
        catch
        {
            // diagnostics must never crash the dock
        }
    }
}
