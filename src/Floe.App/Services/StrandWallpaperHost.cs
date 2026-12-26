using System;
using System.Threading.Tasks;
using Floe.App.Effects.Gpu;

namespace Floe.App.Services;

/// <summary>
/// Keeps the strand curtain on the desktop while its setting is on: started and stopped off the UI thread,
/// since joining the shell's wallpaper layer and building a device can take a moment.
/// </summary>
internal static class StrandWallpaperHost
{
    // how often a wallpaper that should be up is looked at, and how long one has to hold to count as well again
    private const int CheckMs = 5000, SteadyMs = 60000;

    private static readonly object Gate = new();
    private static readonly System.Threading.Timer Watch = new(_ => Check());
    private static DesktopWallpaper? _wallpaper;
    private static bool _attached, _stopped, _working;
    // the scene the wallpaper plays
    private static string _scene = "";
    private static long _startedAt;
    // starts in a row that did not hold
    private static int _failures;

    public static void Start()
    {
        lock (Gate) _stopped = false;
        if (!_attached)
        {
            _attached = true;
            GlassSettings.Changed += Apply;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
        }

        Apply();
    }

    /// <summary>Takes the curtain off and waits for the desktop to get its picture back.</summary>
    public static void Stop()
    {
        DesktopWallpaper? old;
        lock (Gate)
        {
            _stopped = true;
            old = _wallpaper;
            _wallpaper = null;
        }

        old?.Dispose();
    }

    private static void Apply()
    {
        lock (Gate)
        {
            // the one at work looks at the settings again before it rests
            if (_working || Settled()) return;
            _working = true;
        }

        Task.Run(Work);
    }

    private static bool Settled() => _stopped
        || (GlassSettings.StrandWallpaper ? _wallpaper is not null && _scene == GlassSettings.DesktopScene : _wallpaper is null);

    // one at a time, and the old wallpaper is gone before the next one starts: two at once fight over the desktop and the
    // window class, and the loser would count as on without ever drawing
    private static void Work()
    {
        while (true)
        {
            DesktopWallpaper? old;
            bool want;
            string scene;
            lock (Gate)
            {
                if (Settled())
                {
                    _working = false;
                    if (_wallpaper is not null) Watch.Change(CheckMs, System.Threading.Timeout.Infinite);
                    return;
                }

                old = _wallpaper;
                _wallpaper = null;
                want = GlassSettings.StrandWallpaper;
                scene = GlassSettings.DesktopScene;
                if (!want) _failures = 0;
            }

            old?.Dispose();
            if (!want) continue;

            var made = new DesktopWallpaper(() => Effects.Gpu.Desktop.DesktopScenes.Create(scene) ?? new StrandCurtainGpuScene(desktop: true));
            bool keep;
            lock (Gate)
            {
                keep = !_stopped;
                if (keep) (_wallpaper, _scene, _startedAt) = (made, scene, Environment.TickCount64);
            }

            if (!keep) made.Dispose();
        }
    }

    /// <summary>
    /// A wallpaper can end by itself: no shell layer yet at sign-in, Explorer restarted, the GPU taken away. It is started
    /// again; each start that does not hold doubles the wait for the next one, from 5 seconds up to about 5 minutes.
    /// </summary>
    private static void Check()
    {
        DesktopWallpaper? dead = null;
        lock (Gate)
        {
            // the one at work sets the watch again
            if (_working || _wallpaper is null) return;
            long age = Environment.TickCount64 - _startedAt;
            if (_wallpaper.Running)
            {
                if (age >= SteadyMs) _failures = 0;
            }
            else if (age >= (long)CheckMs << Math.Min(_failures, 6))
            {
                _failures++;
                dead = _wallpaper;
                _wallpaper = null;
            }

            if (dead is null) Watch.Change(CheckMs, System.Threading.Timeout.Infinite);
        }

        if (dead is null) return;
        dead.Dispose();
        Apply();
    }
}
