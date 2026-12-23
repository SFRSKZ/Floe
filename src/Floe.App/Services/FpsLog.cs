using System.Collections.Concurrent;
using System.Diagnostics;

namespace Floe.App.Services;

/// <summary>Diagnostics (--fps-log): how many frames a second each part of the dock really draws, every five seconds in the log.</summary>
public static class FpsLog
{
    private static readonly bool On = Environment.GetCommandLineArgs().Contains("--fps-log");
    private static readonly ConcurrentDictionary<string, (long Since, int Count)> Counts = new();

    public static void Tick(string part)
    {
        if (!On) return;
        long now = Stopwatch.GetTimestamp();
        var (since, count) = Counts.GetOrAdd(part, (now, 0));
        double seconds = Stopwatch.GetElapsedTime(since, now).TotalSeconds;
        if (seconds < 5)
        {
            Counts[part] = (since, count + 1);
            return;
        }

        Counts[part] = (now, 0);
        Floe.Core.Services.FloeLog.Write($"fps {part} {(count + 1) / seconds:F1}");
    }
}
