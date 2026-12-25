using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>--render-settings=&lt;png&gt; draws the settings panel offscreen, over a dark backdrop, at 2x.</summary>
public static class SettingsPreview
{
    private static DispatcherTimer? _cycleTimer;

    /// <summary>
    /// --show-settings opens the settings panel on its own, without the dock, so it can be looked at
    /// while it runs; --settings-cycle=&lt;seconds&gt; walks through its tabs, for checking the transitions.
    /// </summary>
    public static bool TryShow(string[] args)
    {
        if (!args.Contains("--show-settings", StringComparer.OrdinalIgnoreCase)) return false;
        GlassSettings.Load();
        var window = new SettingsWindow();
        SelectTab(window, args);
        window.Show();

        var cycle = args.FirstOrDefault(a => a.StartsWith("--settings-cycle=", StringComparison.OrdinalIgnoreCase))?["--settings-cycle=".Length..];
        if (cycle is not null && double.TryParse(cycle, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
            && seconds > 0.2)
        {
            var tabs = new[] { window.TabHome, window.TabLook, window.TabLight, window.TabIcons, window.TabClick, window.TabVisualizer, window.TabKeys, window.TabDesktop, window.TabDock, window.TabGeneral };
            var index = Math.Max(0, Array.FindIndex(tabs, t => t.IsChecked == true));
            // kept in a static field: the dispatcher holds its timers weakly, a local one is collected
            _cycleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _cycleTimer.Tick += (_, _) =>
            {
                index = (index + 1) % tabs.Length;
                tabs[index].IsChecked = true;
            };
            _cycleTimer.Start();
        }

        return true;
    }

    public static bool TryRender(string[] args)
    {
        const string option = "--render-settings=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;
        try
        {
            GlassSettings.Load();
            // --settings-effect=Wraith: the rows that only show with that effect picked (nothing is saved)
            if (Value(args, "--settings-effect=") is { } effect) AuraSettings.PreviewEffect(Enum.Parse<AuraEffect>(effect, true));
            var window = new SettingsWindow();
            if (window.Content is not FrameworkElement content) return true;
            window.Content = null;
            var stage = new System.Windows.Controls.Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x20, 0x2A)), Child = content };
            // the theme's colours live on the window (FloeAccent and friends); out of it the buttons' faces drew empty
            foreach (var key in window.Resources.Keys) stage.Resources[key] = window.Resources[key];
            stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            stage.Arrange(new Rect(stage.DesiredSize));
            stage.UpdateLayout();

            // --settings-glass opens the Cam tab, --settings-visualizer the visualizer one; picked once the
            // stage is live, because a fade started on a never-drawn tree never gets a clock
            SelectTab(window, args);
            // the tab switch plays a 190 ms fade from opacity 0: pump the dispatcher with the stage laid out
            // for a while, or the page is captured at its empty first frame
            var settle = System.Diagnostics.Stopwatch.StartNew();
            while (settle.Elapsed.TotalMilliseconds < 450)
            {
                Pump();
                stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                stage.Arrange(new Rect(stage.DesiredSize));
                stage.UpdateLayout();
                Thread.Sleep(30);
            }

            stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            stage.Arrange(new Rect(stage.DesiredSize));
            stage.UpdateLayout();

            var target = new RenderTargetBitmap((int)(stage.ActualWidth * 2), (int)(stage.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            target.Render(stage);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var stream = File.Create(Path.GetFullPath(argument[option.Length..]));
            encoder.Save(stream);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }

        return true;
    }

    private static void SelectTab(SettingsWindow window, string[] args)
    {
        if (args.Contains("--settings-glass", StringComparer.OrdinalIgnoreCase)) window.TabLook.IsChecked = true;
        if (args.Contains("--settings-icons", StringComparer.OrdinalIgnoreCase)) window.TabIcons.IsChecked = true;
        if (args.Contains("--settings-dock", StringComparer.OrdinalIgnoreCase)) window.TabDock.IsChecked = true;
        if (args.Contains("--settings-general", StringComparer.OrdinalIgnoreCase)) window.TabGeneral.IsChecked = true;
        if (args.Contains("--settings-visualizer", StringComparer.OrdinalIgnoreCase)) window.TabVisualizer.IsChecked = true;
        if (args.Contains("--settings-desktop", StringComparer.OrdinalIgnoreCase)) window.TabDesktop.IsChecked = true;
        window.PreviewHub(args);
        if (Value(args, "--hub-check=") is { } check) File.WriteAllText(check, window.CheckHub());
        if (Value(args, "--hub-list=") is { } list) File.WriteAllText(list, window.ListHub());
    }

    private static string? Value(string[] args, string name) =>
        args.FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..];

    // runs the dispatcher until its queue is empty, so the animation clocks tick between frames
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>
    /// <c>--render-settings-seq=folder</c> [<c>--settings-icons</c>] [<c>--seq-switch-to=icons</c>] [<c>--seq-check=Name</c>]
    /// [<c>--seq-lab=controls</c>] [<c>--seq-at=300</c>] [<c>--seq-ms=420</c>] [<c>--seq-step=40</c>]: renders frame after
    /// frame of the settings panel while one change (a tab switch or a control turning checked) plays, so the
    /// transitions can be checked image by image. <c>--seq-at</c> delays the change so it plays on a settled page;
    /// <c>--seq-lab=controls</c> swaps the panel for a small stage holding just a glass toggle and slider.
    /// </summary>
    public static bool TryRenderSequence(string[] args)
    {
        const string option = "--render-settings-seq=";
        var argument = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.OrdinalIgnoreCase));
        if (argument is null) return false;
        try
        {
            GlassSettings.Load();
            var folder = Path.GetFullPath(argument[option.Length..]);
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.GetFiles(folder, "*.png")) File.Delete(old);
            var total = double.Parse(Value(args, "--seq-ms=") ?? "420", System.Globalization.CultureInfo.InvariantCulture);
            var step = int.Parse(Value(args, "--seq-step=") ?? "40", System.Globalization.CultureInfo.InvariantCulture);
            var at = double.Parse(Value(args, "--seq-at=") ?? "0", System.Globalization.CultureInfo.InvariantCulture);

            var window = new SettingsWindow();
            FrameworkElement content;
            System.Windows.Controls.Primitives.ToggleButton? watched;
            CheckBox? labToggle = null;
            if (Value(args, "--seq-lab=") is "controls")
            {
                // a tiny stage with just the glass controls, so their own animations play without page side effects
                labToggle = new CheckBox { Style = (Style)window.Resources["GlassToggle"], Content = "Cam plaka" };
                var chipOn = new RadioButton { GroupName = "Lab", Style = (Style)window.Resources["ModeToggle"], Content = "Cam" };
                var chipOff = new RadioButton { GroupName = "Lab", Style = (Style)window.Resources["ModeToggle"], Content = "Grafit", IsChecked = true };
                var chips = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
                chips.Children.Add(chipOn);
                chips.Children.Add(chipOff);
                var slider = new Slider
                {
                    Style = (Style)window.Resources["GlassSlider"],
                    Minimum = 0, Maximum = 1, Value = 0.35,
                    Margin = new Thickness(0, 14, 0, 0),
                };
                var panel = new StackPanel { Width = 240 };
                panel.Children.Add(labToggle);
                panel.Children.Add(chips);
                panel.Children.Add(slider);
                content = new Border { Padding = new Thickness(16), Child = panel };
                watched = chipOn;
            }
            else
            {
                SelectTab(window, args);
                if (window.Content is not FrameworkElement page) return true;
                content = page;
                // resolve the control to watch before the content is detached from the window: window.FindName
                // stops finding page elements once they are no longer in its tree
                watched = Value(args, "--seq-check=") is { } checkName
                    ? window.FindName(checkName) as System.Windows.Controls.Primitives.ToggleButton
                    : null;
            }

            window.Content = null;
            var stage = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x20, 0x2A)), Child = content };
            foreach (var key in window.Resources.Keys) stage.Resources[key] = window.Resources[key];
            stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            stage.Arrange(new Rect(stage.DesiredSize));
            stage.UpdateLayout();

            // the one change to watch, applied once the clock reaches --seq-at so it can play on a settled page
            Action? change = null;
            if (Value(args, "--seq-switch-to=") is { } switchTo) change = () => SelectTabByName(window, switchTo);
            else if (watched is not null && labToggle is not null) change = () => { labToggle.IsChecked = true; watched.IsChecked = true; };
            else if (watched is not null) change = () => watched.IsChecked = true;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var frame = 0;
            while (clock.Elapsed.TotalMilliseconds <= total)
            {
                Pump();
                if (change is not null && clock.Elapsed.TotalMilliseconds >= at)
                {
                    change();
                    change = null;
                }

                stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                stage.Arrange(new Rect(stage.DesiredSize));
                stage.UpdateLayout();
                var target = new RenderTargetBitmap((int)stage.ActualWidth, (int)stage.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                target.Render(stage);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(target));
                using (var stream = File.Create(Path.Combine(folder, FormattableString.Invariant($"seq-{frame:000}_{(int)clock.Elapsed.TotalMilliseconds:0000}.png"))))
                {
                    encoder.Save(stream);
                }

                frame++;
                Thread.Sleep(step);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }

        return true;
    }

    private static void SelectTabByName(SettingsWindow window, string name)
    {
        var tab = name.ToLowerInvariant() switch
        {
            "look" or "glass" => window.TabLook,
            "icons" => window.TabIcons,
            "music" or "visualizer" => window.TabVisualizer,
            "desktop" => window.TabDesktop,
            "dock" => window.TabDock,
            "general" => window.TabGeneral,
            _ => null,
        };
        if (tab is not null) tab.IsChecked = true;
    }
}
