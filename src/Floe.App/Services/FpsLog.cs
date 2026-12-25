using System.Collections.Concurrent;
using System.Diagnostics;

namespace Floe.App.Services;

/// <summary>Diagnostics (--fps-log): how many frames a second each part of the dock really draws, every five seconds in the log.</summary>
public static class FpsLog
{
    private static readonly bool On = Environment.GetCommandLineArgs().Contains("--fps-log");
    private static readonly ConcurrentDictionary<string, (long Since, int Count)> Counts = new();

    /// <summary>
    /// Logs what the dispatcher ran, by method, every five seconds: the render messages count the times WPF went
    /// through its windows, and the clocks named beside them are the animations that asked for it.
    /// </summary>
    public static void WatchDispatcher(System.Windows.Threading.Dispatcher dispatcher)
    {
        if (!On) return;
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var method = typeof(System.Windows.Threading.DispatcherOperation).GetField("_method", Any);
        var counts = new Dictionary<string, int>();
        long since = Stopwatch.GetTimestamp();
        dispatcher.Hooks.OperationCompleted += (_, e) =>
        {
            var ran = method?.GetValue(e.Operation) as Delegate;
            string name = $"{ran?.Method.DeclaringType?.Name}.{ran?.Method.Name}";
            counts[name] = counts.GetValueOrDefault(name) + 1;
            double seconds = Stopwatch.GetElapsedTime(since).TotalSeconds;
            if (seconds < 5) return;
            Floe.Core.Services.FloeLog.Write("fps dispatcher " + string.Join(", ", counts.OrderByDescending(c => c.Value).Take(9).Select(c => $"{c.Key} {c.Value / seconds:F0}")));
            counts.Clear();
            since = Stopwatch.GetTimestamp();
        };
    }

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
