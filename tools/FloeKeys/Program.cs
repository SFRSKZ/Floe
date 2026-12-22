using System.Diagnostics;
using Floe.Core.Interop;
using Floe.Core.Keys;
using Floe.Keys;

// Floe Keys: Floe's visualizer on an RGB keyboard, through OpenRGB's SDK server.
//   mirror (default): the keys copy what Floe's visualizer draws; while it is hidden they fall back to spectrum.
//   spectrum: spectrum columns from Floe's own music analysis, in the dock's colours.
//   pixel: 8-bit pictures (critter, fireworks, sunset, rain, clock) in turn, or one with --anim <name>.
//   In mirror and spectrum, while no music plays and no visualizer shows, the pixel pictures fill the board.
//   Floe's settings window chooses all of this (keys.json, read again when it changes); --mode and --anim win over it.
//   FloeKeys [--mode mirror|spectrum|pixel] [--anim <name>] [--match "part of the name"] [--fps 60] [--list]
//   any per-key RGB keyboard OpenRGB knows works; without --match the first keyboard with a key grid is used

// started from a terminal: print there; started by Windows at sign-in: no window at all
AttachConsole(-1);
// one at a time: a second copy (the sign-in one and a hand-started one) would fight over the keys
using var single = new Mutex(true, @"Local\FloeKeys", out bool first);
if (!first)
{
    Console.WriteLine("Floe Keys is already running");
    return;
}

string? match = Arg("--match");
int fps = int.TryParse(Arg("--fps"), out var f) ? Math.Clamp(f, 10, 120) : 60;
string? argMode = Arg("--mode")?.ToLowerInvariant(), argAnim = Arg("--anim");
var settings = KeysSettings.Load();
DateTime settingsStamp = Stamp();
// window sizes and the capture in real pixels, not the 100 % ones Windows would otherwise hand a plain console app
SetProcessDpiAwarenessContext(-4);
bool stop = false;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop = true; };

using var spectrum = new AudioSpectrum { Dreams = false };
var colours = new FloeColours();
string? usbSeen = null;     // the USB devices while no keyboard turns up: a change there may be the keyboard back

while (!stop)
{
    OpenRgbClient? rgb = null;
    DongleLights? dongle = null;
    try
    {
        // the cable first, through OpenRGB; without OpenRGB running the dongle can still go on its own
        try
        {
            rgb = new OpenRgbClient();
        }
        catch (System.Net.Sockets.SocketException) when (!args.Contains("--list") && DongleLights.Present())
        {
        }

        if (rgb is not null && args.Contains("--list"))
        {
            foreach (var grid in rgb.Grids()) Console.WriteLine($"{grid.Name}: {(grid.IsKeyboard ? "keyboard" : "other")}, {grid.Leds.Length} LEDs, {grid.Rows}x{grid.Columns} grid");
            Console.WriteLine($"AULA F75 2.4G dongle: {(DongleLights.Present() ? "plugged in" : "not plugged in")}");
            return;
        }

        var keyboard = rgb?.Find(match);
        // OpenRGB keeps a keyboard that was pulled off its cable: it only counts while its USB device is there
        if (keyboard is not null && UsbDevices.VidPid(keyboard.Location) is { Length: > 0 } wired && !UsbDevices.Present().Contains(wired)) keyboard = null;
        if (keyboard is null && rgb is not null)
        {
            // OpenRGB only looks for devices when it starts or is asked: ask once, then again whenever USB changes
            string usb = UsbDevices.Present();
            if (usbSeen != usb)
            {
                usbSeen = usb;
                rgb.Rescan();
            }
        }

        IKeyLights lights;
        if (keyboard is not null)
        {
            lights = rgb!;
        }
        else if (!args.Contains("--no-dongle") && DongleLights.Open() is { } found)
        {
            // off its cable: the 2.4G dongle, which OpenRGB does not know, straight over HID
            dongle = found;
            if (double.TryParse(Arg("--gap"), System.Globalization.CultureInfo.InvariantCulture, out var gap)) dongle.Gap = Math.Clamp(gap, 1, 50) / 1000;
            if (int.TryParse(Arg("--packets"), out var packets)) dongle.MaxPackets = Math.Clamp(packets, 1, 30);
            keyboard = dongle.Keyboard;
            lights = dongle;
        }
        else
        {
            Console.WriteLine(rgb is null
                ? "OpenRGB not reachable and no 2.4G dongle; is OpenRGB's SDK server on? retrying"
                : $"OpenRGB has no {(match is null ? "keyboard with a key grid" : $"'{match}'")} yet and there is no 2.4G dongle, retrying");
            Thread.Sleep(3000);
            continue;
        }

        Console.WriteLine($"{keyboard.Name}: {keyboard.Leds.Length} LEDs, {keyboard.Rows}x{keyboard.Columns} grid");
        usbSeen = null;
        // pulled out and plugged back in, OpenRGB keeps the gone keyboard; watch for it coming back.
        // On the dongle, watch for the cable instead: plugged in, the keyboard listens to the cable and OpenRGB takes over
        string vidPid = dongle is null ? UsbDevices.VidPid(keyboard.Location) : DongleLights.WiredVidPid;
        Console.WriteLine($"watching USB {(vidPid.Length > 0 ? vidPid : $"nothing (location '{keyboard.Location}')")} for a {(dongle is null ? "replug" : "cable")}");
        bool plugged = vidPid.Length > 0 && UsbDevices.Present().Contains(vidPid);
        bool switchOver = false;
        lights.Direct(keyboard);
        var keys = new SpectrumKeys(keyboard);
        var pixels = new PixelKeys(keyboard);
        bool drawing = true;
        double quiet = 0;
        using var mirror = new MirrorKeys(keyboard);
        if (float.TryParse(Arg("--slice"), System.Globalization.CultureInfo.InvariantCulture, out var slice)) mirror.Slice = Math.Clamp(slice, .05f, 1);
        float motion = 0;
        var frame = new SpectrumFrame(keyboard.Columns);
        var clock = Stopwatch.StartNew();
        double last = 0, report = 0, refresh = 0, unseen = 0, captureTime = 0;
        int frames = 0, mirrored = 0;
        float loudest = 0;
        colours.Refresh();
        Console.WriteLine($"colours from profile '{colours.Profile}': accent {colours.Accent}, strip {colours.Strip}");

        while (!stop)
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(.1, now - last);
            last = now;
            spectrum.Read(frame, dt);
            if (now - refresh > 1)
            {
                refresh = now;
                if (colours.Refresh()) Console.WriteLine($"colours from profile '{colours.Profile}': accent {colours.Accent}, strip {colours.Strip}");
                if (vidPid.Length > 0)
                {
                    bool here = UsbDevices.Present().Contains(vidPid);
                    if (here && !plugged)
                    {
                        Console.WriteLine(dongle is null ? "the keyboard is back: OpenRGB looks again" : "the cable is in: over to OpenRGB");
                        Thread.Sleep(1500);    // Windows sets it up first
                        rgb?.Rescan();         // the device-list change that follows starts over with a fresh look
                        if (dongle is not null)
                        {
                            Thread.Sleep(1500);
                            switchOver = true;
                        }
                    }
                    else if (!here && plugged)
                    {
                        Console.WriteLine("the keyboard is gone");
                        // off the cable onto 2.4G: start over, the dongle takes it
                        if (dongle is null && DongleLights.Present()) switchOver = true;
                    }

                    plugged = here;
                }

                if (Stamp() is var stamp && stamp != settingsStamp)
                {
                    settingsStamp = stamp;
                    settings = KeysSettings.Load();
                    Console.WriteLine($"settings: {settings}");
                }
            }

            if (switchOver) break;
            string mode = argMode ?? settings.Mode;
            bool mirrorMode = mode == KeysSettings.Mirror, pixelMode = mode == KeysSettings.Pixel;
            pixels.Pictures.Only = PixelPictures.IndexOf(argAnim ?? settings.Anim);
            // switched off in Floe: the board rests in the accent glow and nothing more is sent until it is back on
            if (!settings.On && argMode is null)
            {
                if (drawing) Rest();
                drawing = false;
                Thread.Sleep(250);
                continue;
            }

            if (!drawing) lights.Direct(keyboard);
            drawing = true;

            keys.Step(frame.Bands, frame.Kick, dt, colours.Accent, colours.Strip);
            bool useMirror = false;
            if (mirrorMode)
            {
                double before = clock.Elapsed.TotalSeconds;
                bool seen = mirror.Capture();
                captureTime += clock.Elapsed.TotalSeconds - before;
                // hidden (a full-screen game) or blank for a while: the keys keep dancing on the spectrum instead
                unseen = seen && mirror.Light > .0005f ? 0 : unseen + dt;
                useMirror = seen && unseen < 3;
            }

            // no music for a few seconds: the pixel pictures instead of a board gone dark
            quiet = frame.Level > .02f ? 0 : quiet + dt;
            bool usePixels = pixelMode || (settings.IdlePixels && !useMirror && quiet > 3);
            if (usePixels) pixels.Step(dt, frame.Kick, frame.Level, colours.Strip);
            lights.Show(keyboard, usePixels ? pixels.Rgb : useMirror ? mirror.Rgb : keys.Rgb);
            if (Arg("--dump-pixels") is { } pixelDump)
            {
                // a check: every frame of the pictures as one line of key colours, row by row, for a few seconds
                var line = new List<string>();
                for (int r = 0; r < keyboard.Rows; r++)
                {
                    for (int c = 0; c < keyboard.Columns; c++)
                    {
                        int led = keyboard.At(r, c);
                        line.Add(led < 0 ? "-" : $"{pixels.Rgb[led * 3]},{pixels.Rgb[(led * 3) + 1]},{pixels.Rgb[(led * 3) + 2]}");
                    }
                }

                File.AppendAllText(pixelDump, string.Join(" ", line) + "\n");
                if (now > 4) stop = true;
            }
            if (Arg("--dump") is { } dump && useMirror && now > 2)
            {
                // a check: the strip as captured, and what each grid cell sent to the keys
                mirror.DumpStrip(Path.Combine(dump, "strip.bgra"));
                var cells = new List<string>();
                for (int r = 0; r < keyboard.Rows; r++)
                {
                    for (int c = 0; c < keyboard.Columns; c++)
                    {
                        int led = keyboard.At(r, c);
                        cells.Add(led < 0 ? "-" : $"{mirror.Rgb[led * 3]},{mirror.Rgb[(led * 3) + 1]},{mirror.Rgb[(led * 3) + 2]}");
                    }
                }

                File.WriteAllText(Path.Combine(dump, "keys.txt"), $"{keyboard.Rows} {keyboard.Columns}\n" + string.Join(" ", cells));
                stop = true;
            }
            frames++;
            if (useMirror) mirrored++;
            motion += mirror.Motion;
            loudest = Math.Max(loudest, frame.Level);
            if (now - report >= 5)
            {
                string source = !mirrorMode ? "spectrum" : $"mirror {mirrored * 100 / Math.Max(1, frames)}% (drawn {mirror.Drawn.Left}..{mirror.Drawn.Right}, capture {captureTime * 1000 / Math.Max(1, frames):F1} ms, light {mirror.Light:F3}, motion {motion / Math.Max(1, frames):F2})";
                motion = 0;
                Console.WriteLine($"{frames / (now - report):F1} fps, level peak {loudest:F2}, {source}");
                report = now;
                frames = mirrored = 0;
                captureTime = 0;
                loudest = 0;
            }

            double wait = (1.0 / fps) - (clock.Elapsed.TotalSeconds - now);
            if (wait > .001) Thread.Sleep(TimeSpan.FromSeconds(wait));
        }

        if (!switchOver) Rest();

        // a calm accent glow rather than a frozen frame
        void Rest()
        {
            keys.Step(new float[keyboard.Columns], 0, 10, colours.Accent, colours.Strip);
            lights.Show(keyboard, keys.Rgb);
        }
    }
    catch (IOException e) when (e.Message.Contains("device list changed"))
    {
        // a keyboard came or went (or we asked OpenRGB to look again): a fresh look at once
        Console.WriteLine("OpenRGB's device list changed, looking again");
        Thread.Sleep(500);
    }
    catch (Exception e) when (dongle is not null && e is IOException)
    {
        // the dongle pulled out, or the keyboard's radio gone: look again
        Console.WriteLine($"2.4G dongle: {e.Message}; looking again");
        Thread.Sleep(2000);
    }
    catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException)
    {
        Console.WriteLine($"OpenRGB not reachable ({e.Message}); is its SDK server on? retrying");
        Thread.Sleep(3000);
    }
    catch (Exception e)
    {
        // started with Windows there is no window to show this: note it next to the exe and carry on
        Console.WriteLine($"Floe Keys: {e}");
        try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "FloeKeys.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n"); } catch { }
        Thread.Sleep(3000);
    }
    finally
    {
        rgb?.Dispose();
        dongle?.Dispose();
    }
}

[System.Runtime.InteropServices.DllImport("user32.dll")]
static extern bool SetProcessDpiAwarenessContext(nint context);

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern bool AttachConsole(int processId);

static DateTime Stamp() => File.Exists(KeysSettings.FilePath) ? File.GetLastWriteTimeUtc(KeysSettings.FilePath) : default;

string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
