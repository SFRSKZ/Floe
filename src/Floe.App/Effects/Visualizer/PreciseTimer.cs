using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace Floe.App.Effects.Visualizer;

/// <summary>
/// A timer for idle content that has to glide: a DispatcherTimer only wakes on Windows' ~15.6 ms beat and misses
/// some, so 60 a second came out near 40. Ticks arrive on the dispatcher; one still waiting there is not joined by another.
/// </summary>
internal sealed class PreciseTimer : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Action _tick;
    private readonly DispatcherPriority _priority;
    private readonly TimerHandle _handle;
    private readonly RegisteredWaitHandle _wait;
    private int _pending;
    private volatile bool _stopped;

    private PreciseTimer(Dispatcher dispatcher, Action tick, DispatcherPriority priority, TimerHandle handle)
    {
        _dispatcher = dispatcher;
        _tick = tick;
        _priority = priority;
        _handle = handle;
        _wait = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => Post(), null, Timeout.Infinite, false);
    }

    /// <summary>Null when the system has no high-resolution timers (before Windows 10 1803).</summary>
    /// <remarks>Below <see cref="DispatcherPriority.Input"/> a tick waits for as long as messages stream in, as they do while a mouse moves.</remarks>
    public static PreciseTimer? Start(Dispatcher dispatcher, double perSecond, Action tick, DispatcherPriority priority = DispatcherPriority.Background)
    {
        var raw = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess);
        if (raw == IntPtr.Zero) return null;
        var handle = new TimerHandle(raw);
        int period = Math.Max(1, (int)(1000 / perSecond));
        long due = -period * 10_000L;
        if (!SetWaitableTimer(raw, ref due, period, IntPtr.Zero, IntPtr.Zero, false))
        {
            handle.Dispose();
            return null;
        }

        return new PreciseTimer(dispatcher, tick, priority, handle);
    }

    private void Post()
    {
        if (_stopped || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _dispatcher.BeginInvoke(_priority, () =>
        {
            Volatile.Write(ref _pending, 0);
            if (!_stopped) _tick();
        });
    }

    public void Dispose()
    {
        if (_stopped) return;
        _stopped = true;
        _wait.Unregister(null);
        _handle.Dispose();
    }

    private sealed class TimerHandle : WaitHandle
    {
        public TimerHandle(IntPtr handle) => SafeWaitHandle = new SafeWaitHandle(handle, true);
    }

    // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, an auto-reset timer
    private const uint HighResolution = 0x2;
    private const uint AllAccess = 0x1F0003;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr routine, IntPtr argument, bool resume);
}
