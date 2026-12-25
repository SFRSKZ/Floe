using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using Floe.App.Effects.Visualizer;
using Floe.App.Services;
using Floe.Core.Interop;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Floe.App.Effects.Gpu;

/// <summary>
/// A composition-hosted visualizer strip. One background thread owns the window, the D3D11 device and the
/// render loop, so a frame never waits on the WPF render thread; the WPF side only posts small requests.
/// The window is click-through, never activates and is excluded from the dock's backdrop capture.
/// </summary>
internal sealed class GpuLayerWindow : IDisposable
{
    // The old layered visualizer's fades, so the switch is invisible.
    private const double FadeInSeconds = .22;
    private const double FadeOutSeconds = .40;
    private static readonly MediaColor BasePrimary = MediaColor.FromRgb(0x5C, 0xA8, 0xFF);

    private IGpuScene _scene;
    // a scene handed over by ChangeScene, picked up by the render thread; the old one keeps drawing until the move ends
    private readonly object _sceneGate = new();
    private IGpuScene? _pendingScene;
    private SceneTransition _pendingMove;
    private IGpuScene? _outgoing;
    private SceneTransition _move;
    private double _moveStart;
    private SceneTransitionPass? _transitionPass;
    private bool _transitionUnavailable;
    private const double MoveSeconds = 1.6;
    private double _moveSeconds = MoveSeconds;
    private int _cutVariant;
    private float _cutSeed;
    // a scene waiting, ready, for the kick its cut lands on (SceneTransition.TapeCut); after ArmSeconds it cuts anyway
    private IGpuScene? _armed;
    private double _armedAt;
    private const double ArmSeconds = 2.5;
    private readonly Random _cutDice = new();
    private readonly bool _needAudio;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _ready = new(false);
    private readonly object _gate = new();
    private readonly GpuFrame _frame = new();
    private readonly float[] _paletteR = new float[GpuFrame.PaletteSize];
    private readonly float[] _paletteG = new float[GpuFrame.PaletteSize];
    private readonly float[] _paletteB = new float[GpuFrame.PaletteSize];
    private readonly IntPtr[] _waitOne = new IntPtr[1];
    private readonly ID3D11ShaderResourceView[] _noInputs = new ID3D11ShaderResourceView[1];
    private readonly WndProc _wndProc;

    // Requests from the WPF thread, guarded by _gate.
    private bool _placePending;
    private bool _dockPending;
    private bool _sinkPending;
    private Int32Rect _requestedRect;
    private double _requestedPpd = 1;
    private IntPtr _requestedDock;
    private volatile bool _runningWanted;
    private volatile bool _waveRequested;
    // the album cover and the playing icon's place, handed over from the UI thread
    private volatile byte[]? _cover;
    private volatile int _coverSize;
    private int _coverVersion;
    private float _sourceX = 0.5f;
    private float _dockLeft = 0.37f, _dockRight = 0.63f;
    private volatile bool _led;
    private volatile bool _disposed;

    // Render-thread state; nothing below is touched from the WPF thread.
    private string _className = string.Empty;
    private IntPtr _hwnd;
    private volatile bool _exit;
    private bool _halted;
    private bool _logged;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private GpuSwapChain? _swapChain;
    private ID3D11RenderTargetView? _renderTarget;
    private LedScreenPass? _ledPass;
    // the strip on another edge than the bottom: the scene draws it foot down, this pass turns it onto the edge
    private EdgeTurnPass? _turnPass;
    private bool _turnUnavailable;
    // the strip under a shrunken dock: the scene draws a lower strip, this pass stands it on the strip's foot
    private ShrinkPass? _shrinkPass;
    private bool _shrinkUnavailable;
    // guarded by _gate: how much of the strip's height the picture takes, and how much the scene is laid out for
    private float _share = 1, _sceneShare = 1;
    private float _appliedSceneShare = 1;
    private ClearFeatherPass? _featherPass;
    private bool _featherUnavailable;

    // how far the light thins out before a cleared span, in DIP
    private const double ClearFeatherDip = 40;
    private int _edge;
    private int _appliedEdge;
    private bool _ledUnavailable;
    private AudioSpectrum? _audio;
    private readonly AudioCalm _calm = new();
    private bool _active;
    private bool _shown;
    private double _fade;
    private double _time;
    private double _lastFrameSeconds;
    private long _lastPresent;
    private int _width = 1;
    private int _height = 1;
    private int _left;
    private int _top;
    private int _windowWidth;
    private int _windowHeight;
    private double _ppd = 1;
    private IntPtr _dock;

    /// <param name="capturable">
    /// Leaves the layer in screen captures, so the dock's glass shows it through its blur; by default the
    /// light stays out of the dock's backdrop.
    /// </param>
    public GpuLayerWindow(IGpuScene scene, bool capturable = false, bool needAudio = true)
    {
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        _needAudio = needAudio;
        _wndProc = WindowProc;
        _className = "FloeGpuLayer_" + Guid.NewGuid().ToString("N");
        _thread = new Thread(RenderThread) { IsBackground = true, Name = "FloeGpuLayer" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
        // The handle is public API, so wait for the window to exist; a hung creation simply leaves it zero.
        _ready.WaitOne(TimeSpan.FromSeconds(5));

        var hwnd = Volatile.Read(ref _hwnd);
        if (hwnd != IntPtr.Zero && !capturable && Application.Current is { } app)
        {
            app.Dispatcher.Invoke(() => CaptureReveal.Exclude(hwnd));
        }
    }

    public IntPtr Handle => Volatile.Read(ref _hwnd);

    /// <summary>
    /// Swaps in another scene without tearing the layer down: the current one keeps drawing while the new one zooms
    /// or pushes it out over <see cref="MoveSeconds"/>, or (<see cref="SceneTransition.TapeCut"/>) it cuts on the next
    /// kick. The layer owns <paramref name="next"/> from here on.
    /// </summary>
    public void ChangeScene(IGpuScene next, SceneTransition move)
    {
        if (_disposed)
        {
            next.Dispose();
            return;
        }

        IGpuScene? dropped;
        lock (_sceneGate)
        {
            dropped = _pendingScene;
            _pendingScene = next;
            _pendingMove = move;
        }

        dropped?.Dispose();
        _wake.Set();
    }

    /// <summary>
    /// Frames a second this layer draws at, overriding the visualizer pacing (0 keeps it); a layer that moves with
    /// the dock asks for the monitor's rate, so it never steps slower than the dock beside it.
    /// </summary>
    public double Fps { get; set; }

    /// <summary>
    /// Draws only when <see cref="RequestFrame"/> asks (while running; the fade-out still runs at <see cref="Fps"/>):
    /// for a layer whose content arrives from the dock's frames, so it never presents the same picture twice.
    /// </summary>
    public bool OnDemand { get => _onDemand; set => _onDemand = value; }

    private volatile bool _onDemand;

    public void RequestFrame()
    {
        _frameRequested = true;
        _wake.Set();
    }

    private volatile bool _frameRequested;

    public bool IsRunning => _runningWanted && !_disposed && !Halted;

    /// <summary>The layer stopped on an error it could not recover from; it draws nothing until it is rebuilt.</summary>
    public bool Halted => Volatile.Read(ref _halted);

    /// <summary>The dust wave look of the stardust scene; copied into <see cref="GpuFrame.Wave"/>.</summary>
    public bool Wave
    {
        get => _waveRequested;
        set => _waveRequested = value;
    }

    /// <summary>Shows the strip as a colour LED screen instead of the plain picture.</summary>
    /// <summary>The album cover as square BGRA rows (null: none); a new array counts as a new song.</summary>
    public void SetCover(byte[]? bgra, int size)
    {
        if (ReferenceEquals(bgra, _cover)) return;
        _coverSize = size;
        _cover = bgra;
        Interlocked.Increment(ref _coverVersion);
    }

    /// <summary>Where the dock's capsule stands along the strip, 0..1.</summary>
    public void SetDock(float left, float right)
    {
        Volatile.Write(ref _dockLeft, left);
        Volatile.Write(ref _dockRight, right);
    }

    /// <summary>
    /// Spans along the strip (0..1, left and right) wiped back to transparent after every frame: on the taskbar the
    /// strip lies over the bar, and the icons, the start button and the clock must stay readable under it.
    /// </summary>
    /// <param name="top">How far down the strip (0..1) the clearing starts: the strip reaches up past the bar so the
    /// light's peaks show, and above the bar nothing needs to stay readable.</param>
    public void SetClear(float[] spans, float top = 0, float strength = 1f)
    {
        Volatile.Write(ref _clearTop, Math.Clamp(top, 0, 1));
        Volatile.Write(ref _clearStrength, Math.Clamp(strength, 0f, 1f));
        Volatile.Write(ref _clearSpans, spans);
    }

    private float _clearTop;
    private float _clearStrength = 1f;

    /// <summary>The screen edge the strip lies on: 0 bottom, 1 top, 2 left, 3 right (Floe.Core.Models.DockEdge).</summary>
    public void SetEdge(int edge)
    {
        if (Volatile.Read(ref _edge) == edge) return;
        Volatile.Write(ref _edge, edge);
        _wake.Set();
    }

    /// <summary>
    /// The dock is smaller than its full size (see <see cref="Floe.Core.Services.StripShrink"/>): the picture takes
    /// <paramref name="share"/> of the strip's height from its foot, the scene being laid out for
    /// <paramref name="sceneShare"/> of it. The window keeps its size; 1 and 1 is the plain strip.
    /// </summary>
    public void SetShrink(float share, float sceneShare)
    {
        lock (_gate)
        {
            if (_share == share && _sceneShare == sceneShare) return;
            _share = share;
            _sceneShare = sceneShare;
        }

        // drawn at once, not at the strip's own pace: it moves with the dock beside it
        if (_runningWanted) _wake.Set();
    }

    // the scenes always draw a horizontal strip: down a side it is the window's height long
    private int StripWidth => _appliedEdge >= 2 ? _height : _width;

    private int StripHeight => _appliedEdge >= 2 ? _width : _height;

    private int SceneWidth => StripWidth;

    // under a shrunken dock the scene's strip is as low as the dock
    private int SceneHeight => _appliedSceneShare >= 1 ? StripHeight : Math.Clamp((int)MathF.Round(StripHeight * _appliedSceneShare), 2, Math.Max(2, StripHeight));

    private float[] _clearSpans = Array.Empty<float>();
    private ID3D11DeviceContext1? _context1;
    private bool _clearUnavailable;
    // the spans in pixels, worked out again only when the spans or the strip's size change
    private Vortice.RawRect[] _clearRects = Array.Empty<Vortice.RawRect>();
    private float[]? _clearRectsFor;
    private int _clearRectsWidth, _clearRectsHeight, _clearRectsTop;

    private void ClearSpans()
    {
        var spans = Volatile.Read(ref _clearSpans);
        float strength = Volatile.Read(ref _clearStrength);
        if (spans.Length < 2 || strength <= 0.001f || _context is null || _renderTarget is null) return;

        // soft ends where the pass is there; the hard clear below is the fallback
        if (!_featherUnavailable && spans.Length / 2 <= ClearFeatherPass.MaxSpans)
        {
            _featherPass ??= CreateFeatherPass();
            if (_featherPass is not null)
            {
                float feather = (float)((ClearFeatherDip + ((1f - strength) * 56.0)) * _ppd);
                _featherPass.Apply(_context, _renderTarget, _width, _height, spans, feather, Volatile.Read(ref _clearTop) * _height, (float)(4 * _ppd), strength);
                return;
            }
        }

        if (_clearUnavailable || strength < 0.5f) return;
        _context1 ??= _context.QueryInterfaceOrNull<ID3D11DeviceContext1>();
        if (_context1 is null)
        {
            _clearUnavailable = true;
            return;
        }

        int clearTop = (int)MathF.Floor(Volatile.Read(ref _clearTop) * _height);
        if (!ReferenceEquals(spans, _clearRectsFor) || _clearRectsWidth != _width || _clearRectsHeight != _height || _clearRectsTop != clearTop)
        {
            var rects = new List<Vortice.RawRect>(spans.Length / 2);
            for (int i = 0; i + 1 < spans.Length; i += 2)
            {
                int left = (int)MathF.Floor(Math.Clamp(spans[i], 0, 1) * _width);
                int right = (int)MathF.Ceiling(Math.Clamp(spans[i + 1], 0, 1) * _width);
                if (right > left) rects.Add(new Vortice.RawRect(left, clearTop, right, _height));
            }

            _clearRects = rects.ToArray();
            _clearRectsFor = spans;
            _clearRectsWidth = _width;
            _clearRectsHeight = _height;
            _clearRectsTop = clearTop;
        }

        if (_clearRects.Length > 0) _context1.ClearView(_renderTarget, new Color4(0, 0, 0, 0), _clearRects);
    }

    /// <summary>Where the playing app's icon sits along the strip, 0..1.</summary>
    public float SourceX
    {
        get => Volatile.Read(ref _sourceX);
        set => Volatile.Write(ref _sourceX, value);
    }

    public bool LedScreen
    {
        get => _led;
        set => _led = value;
    }

    /// <summary>Physical-pixel strip, in screen coordinates, kept just below <paramref name="dock"/>.</summary>
    public void Place(Int32Rect pixels, double pixelsPerDip, IntPtr dock)
    {
        if (pixels.Width <= 0 || pixels.Height <= 0 || pixelsPerDip <= 0) return;
        lock (_gate)
        {
            if (_requestedRect == pixels
                && Math.Abs(_requestedPpd - pixelsPerDip) < .0001
                && _requestedDock == dock
                && !_placePending
                && !_dockPending)
            {
                return;
            }

            _requestedRect = pixels;
            _requestedPpd = pixelsPerDip;
            _requestedDock = dock;
            _placePending = true;
        }

        _wake.Set();
    }

    public void PlaceBelowDock(IntPtr dock)
    {
        // always re-applied: the dock may have come back above or below us with the same handle
        lock (_gate)
        {
            _requestedDock = dock;
            _dockPending = true;
            _sinkPending = true;
        }

        _wake.Set();
    }

    public void SetRunning(bool running)
    {
        if (_disposed) return;
        _runningWanted = running;
        _wake.Set();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runningWanted = false;

        // Take the handle before the render thread destroys it: CaptureReveal keys its registry by hwnd.
        var hwnd = Volatile.Read(ref _hwnd);

        // Never wait for the render thread here: it may be compiling a look's shaders or stuck in Present for
        // seconds, and this runs on the dock's UI thread (closing seven layers froze the dock for up to 21 s).
        // The window goes out of sight now; the thread tears itself down and frees the rest (FinishDispose).
        if (hwnd != IntPtr.Zero) ShowWindowAsync(hwnd, 0);
        _exit = true;
        _wake.Set();
        if (!_thread.IsAlive) FinishDispose();

        if (hwnd != IntPtr.Zero)
        {
            if (Application.Current is { } app && !app.Dispatcher.CheckAccess())
            {
                try { app.Dispatcher.BeginInvoke(() => CaptureReveal.Forget(hwnd)); }
                catch (Exception ex) { Debug.WriteLine($"[Floe.Gpu] capture cleanup: {ex.Message}"); }
            }
            else
            {
                CaptureReveal.Forget(hwnd);
            }
        }
    }

    private int _finished;

    // what is left once the render thread has stopped: run once, by whichever side sees it stop last
    private void FinishDispose()
    {
        if (Interlocked.Exchange(ref _finished, 1) != 0) return;
        try
        {
            _scene.Dispose();
            _outgoing?.Dispose();
            _outgoing = null;
            _armed?.Dispose();
            _armed = null;
            lock (_sceneGate)
            {
                _pendingScene?.Dispose();
                _pendingScene = null;
            }
        }
        catch (Exception ex) { Log(ex); }
        _wake.Dispose();
        _ready.Dispose();
    }

    // ---- render thread ---------------------------------------------------------------------------

    private void RenderThread()
    {
        try
        {
            CreateWindow();
            CreateDevice();
        }
        catch (Exception ex)
        {
            // a half-built layer must not look running: halted, it is rebuilt or given up by its owner
            _halted = true;
            Log(ex);
        }
        finally
        {
            _ready.Set();
        }

        // the scene is built after the owner stopped waiting: its shaders may still have to compile (seconds for the
        // big looks the first time), and the dock's UI thread must not stand still for that
        if (_hwnd != IntPtr.Zero && _device is not null && !_halted)
        {
            try
            {
                _scene.Initialize(_device);
                _scene.Resize(SceneWidth, SceneHeight);
            }
            catch (Exception ex)
            {
                _halted = true;
                Log(ex);
            }
        }

        if (_hwnd != IntPtr.Zero && _device is not null && !_halted)
        {
            try { RenderLoop(); }
            catch (Exception ex) { Log(ex); }
        }

        // Dispose ends the loop without the fade-out that releases the audio, so the capture stops here
        try { _audio?.Dispose(); } catch (Exception ex) { Log(ex); }
        _audio = null;
        try { _scene.ReleaseDevice(); } catch (Exception ex) { Log(ex); }
        try { _outgoing?.ReleaseDevice(); } catch (Exception ex) { Log(ex); }
        try { _armed?.ReleaseDevice(); } catch (Exception ex) { Log(ex); }
        ReleaseDevice();
        if (_hwnd != IntPtr.Zero)
        {
            var hwnd = _hwnd;
            _hwnd = IntPtr.Zero;
            // Win32 only destroys a window on the thread that created it, so this is Dispose's teardown.
            DestroyWindow(hwnd);
            UnregisterClass(_className, GetModuleHandleW(null));
        }

        // Dispose no longer waits for this thread, so the thread frees what Dispose would have
        if (_disposed) FinishDispose();
    }

    private void RenderLoop()
    {
        var clock = Stopwatch.StartNew();
        _lastFrameSeconds = 0;

        while (!_exit)
        {
            PumpMessages();
            if (_exit) return;

            try
            {
                ApplyPendingPlace();

                bool wanted = _runningWanted;
                if (wanted && !_active && !_halted) StartRendering(clock);

                if (!_active)
                {
                    WaitIdle();
                    continue;
                }

                // The chain first, the frame rate second: this is what keeps latency at one frame.
                WaitForSlot();

                double now = clock.Elapsed.TotalSeconds;
                double dt = Math.Clamp(now - _lastFrameSeconds, .001, .1);
                _lastFrameSeconds = now;

                if (wanted)
                {
                    _fade = Math.Min(1, _fade + (dt / FadeInSeconds));
                }
                else
                {
                    _fade -= dt / FadeOutSeconds;
                    if (_fade <= 0)
                    {
                        _fade = 0;
                        if (!_runningWanted)
                        {
                            // the fade has finished: hide, release the audio and wait on the event
                            StopRendering();
                            continue;
                        }
                    }
                }

                _time += dt;
                DrawFrame((float)dt);
            }
            catch (Exception ex) when (GpuDevice.IsDeviceLost(ex))
            {
                try { RecoverDevice(); }
                catch (Exception again) { Log(again); Halt(); }
            }
            catch (Exception ex)
            {
                Log(ex);
                Halt();
            }
        }
    }

    private void StartRendering(Stopwatch clock)
    {
        // The window is shown on the first presented frame (DrawFrame), so it never flashes empty.
        _active = true;
        _fade = 0;
        _lastFrameSeconds = clock.Elapsed.TotalSeconds;
        if (_needAudio) _audio ??= new AudioSpectrum();
    }

    private void StopRendering()
    {
        if (_shown)
        {
            ShowWindow(_hwnd, SwHide);
            _shown = false;
        }

        _active = false;
        _audio?.Dispose();
        _audio = null;
    }

    private void Halt()
    {
        _halted = true;
        StopRendering();
    }

    private void WaitIdle()
    {
        while (!_exit)
        {
            _waitOne[0] = _wake.SafeWaitHandle.DangerousGetHandle();
            uint result = MsgWaitForMultipleObjects(1, _waitOne, false, Infinite, QsAllInput);
            if (result == WaitObject0) return;
            if (result == WaitObject0 + 1)
            {
                PumpMessages();
                continue;
            }

            return;
        }
    }

    private void WaitForSlot()
    {
        if (_exit) return;

        if (_swapChain is { FrameLatency: not 0 } chain)
        {
            _waitOne[0] = chain.FrameLatency;
            uint result = MsgWaitForMultipleObjects(1, _waitOne, false, 1000, QsAllInput);
            if (result == WaitObject0 + 1) PumpMessages();
        }

        if (OnDemand && _runningWanted)
        {
            while (!_exit && OnDemand && !_frameRequested && _runningWanted)
            {
                _waitOne[0] = _wake.SafeWaitHandle.DangerousGetHandle();
                uint woke = MsgWaitForMultipleObjects(1, _waitOne, false, 250, QsAllInput);
                if (woke == WaitObject0 + 1) PumpMessages();
            }

            _frameRequested = false;
            return;
        }

        // Performance.VisualizerFps is the user's cap; without one the strip runs at 60, or 30 while
        // the dock animates (see VisualizerPacing).
        double fps = Fps > 0 ? Fps : Performance.VisualizerFps;
        if (fps <= 0) fps = VisualizerPacing.DockAnimating ? 30 : 60;
        // the screensaver without music moves slowly; it needs no more than 30 frames a second
        if (IdleDream.Active) fps = Math.Min(fps, 30);
        long interval = (long)(Stopwatch.Frequency / fps);
        while (!_exit)
        {
            long remaining = interval - (Stopwatch.GetTimestamp() - _lastPresent);
            if (remaining <= 0) return;
            int wait = (int)Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency);
            _waitOne[0] = _wake.SafeWaitHandle.DangerousGetHandle();
            uint result = MsgWaitForMultipleObjects(1, _waitOne, false, (uint)Math.Clamp(wait, 0, 250), QsAllInput);
            if (result == WaitObject0) return; // something changed; take it up on the next frame
            if (result == WaitObject0 + 1) PumpMessages();
        }
    }

    private void ApplyPendingPlace()
    {
        Int32Rect rect;
        double ppd;
        IntPtr dock;
        bool place;
        bool dockChanged, sink;
        lock (_gate)
        {
            sink = _sinkPending;
            _sinkPending = false;
            place = _placePending;
            dockChanged = _placePending || _dockPending;
            _placePending = false;
            _dockPending = false;
            rect = _requestedRect;
            ppd = _requestedPpd;
            dock = _requestedDock;
        }

        if (!place && !dockChanged) return;

        if (place)
        {
            int width = Math.Max(1, rect.Width);
            int height = Math.Max(1, rect.Height);
            if (rect.X != _left || rect.Y != _top || width != _windowWidth || height != _windowHeight)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, rect.X, rect.Y, width, height, SwpNoActivate | SwpNoZOrder);
                _left = rect.X;
                _top = rect.Y;
                _windowWidth = width;
                _windowHeight = height;
            }

            if (width != _width || height != _height)
            {
                _width = width;
                _height = height;
                ResizeTarget();
            }

            _ppd = ppd;
        }

        if (dockChanged && (dock != _dock || sink))
        {
            _dock = dock;
            WindowStyling.PlaceBelow(_hwnd, dock);
        }
    }

    private void ResizeTarget()
    {
        if (_swapChain is null || _device is null) return;
        _renderTarget?.Dispose();
        _renderTarget = null;
        _swapChain.Resize(_width, _height);
        CreateTarget();
        ResizeScene();
        _lastPresent = 0;
    }

    private void ResizeScene()
    {
        _scene.Resize(SceneWidth, SceneHeight);
        _outgoing?.Resize(SceneWidth, SceneHeight);
        _armed?.Resize(SceneWidth, SceneHeight);
        _transitionPass?.Resize(SceneWidth, SceneHeight);
        _ledPass?.Resize(SceneWidth, SceneHeight);
        _shrinkPass?.Resize(SceneWidth, SceneHeight);
        _turnPass?.Resize(StripWidth, StripHeight);
    }

    private void DrawFrame(float dt)
    {
        if (_swapChain is null || _renderTarget is null || _context is null) return;
        FpsLog.Tick(_scene.GetType().Name);
        TakePendingScene();

        _frame.Dt = dt;
        _frame.Time = (float)_time;
        _frame.Fade = (float)Math.Clamp(_fade, 0, 1);
        int edge = Volatile.Read(ref _edge);
        float share, sceneShare;
        lock (_gate)
        {
            share = _share;
            sceneShare = _sceneShare;
        }

        if (_shrinkUnavailable) share = sceneShare = 1;
        if (edge != _appliedEdge || sceneShare != _appliedSceneShare)
        {
            // the picture made for the other height stays a moment and fades, so the new layout is no cut
            if (edge == _appliedEdge) _shrinkPass?.Keep();
            _appliedEdge = edge;
            _appliedSceneShare = sceneShare;
            ResizeScene();
        }

        _frame.Width = SceneWidth;
        _frame.Height = SceneHeight;
        _frame.PixelsPerDip = (float)_ppd;
        _frame.Performance = Performance.Level;
        _frame.Wave = _waveRequested;
        _audio?.Read(_frame.Audio, dt);
        _calm.Apply(_frame.Audio, (float)dt);
        FireArmed();
        _frame.Balance = _frame.Audio.Balance;
        _frame.Cover = _cover;
        _frame.CoverSize = _coverSize;
        _frame.CoverVersion = Volatile.Read(ref _coverVersion);
        _frame.SourceX = SourceX;
        _frame.DockLeft = Volatile.Read(ref _dockLeft);
        _frame.DockRight = Volatile.Read(ref _dockRight);
        _frame.Clear = Volatile.Read(ref _clearSpans);

        VisualizerPalette.Fill(_paletteR, _paletteG, _paletteB, _time, BasePrimary);
        for (int i = 0; i < GpuFrame.PaletteSize; i++)
        {
            _frame.Palette[i] = new Vector3(_paletteR[i], _paletteG[i], _paletteB[i]);
        }

        _context.ClearRenderTargetView(_renderTarget, new Color4(0, 0, 0, 0));
        var output = _renderTarget;
        bool turning = false;
        if (_appliedEdge != 0 && !_turnUnavailable)
        {
            _turnPass ??= CreateTurnPass();
            if (_turnPass?.SceneTarget is { } unturned)
            {
                output = unturned;
                turning = true;
                _context.ClearRenderTargetView(output, new Color4(0, 0, 0, 0));
            }
        }

        var strip = output;
        bool shrunk = !_shrinkUnavailable && (share < 1 || _appliedSceneShare < 1 || _shrinkPass is { Fading: true });
        if (shrunk)
        {
            _shrinkPass ??= CreateShrinkPass();
            shrunk = _shrinkPass?.SceneTarget is not null;
            if (shrunk)
            {
                output = _shrinkPass!.SceneTarget!;
                _context.ClearRenderTargetView(output, new Color4(0, 0, 0, 0));
            }
        }
        else
        {
            _shrinkPass?.Rest();
        }

        if (_led && !_ledUnavailable)
        {
            // The scene draws into the pass's own picture, then the pass turns that into the LED grid; a failed
            // pass falls back to the plain picture rather than taking the strip down.
            _context.PSSetShaderResources(0, _noInputs);
            _ledPass ??= CreateLedPass();
            if (_ledPass?.SceneTarget is { } sceneTarget)
            {
                _context.ClearRenderTargetView(sceneTarget, new Color4(0, 0, 0, 0));
                RenderScenes(sceneTarget);
                _ledPass.Apply(_context, output, SceneWidth, SceneHeight, (float)_ppd, (float)_time);
            }
            else
            {
                RenderScenes(output);
            }
        }
        else
        {
            RenderScenes(output);
        }

        if (shrunk) _shrinkPass!.Apply(_context, strip, StripWidth, StripHeight, share == _appliedSceneShare ? SceneHeight : share * StripHeight, dt);

        // the cleared spans are the taskbar's, which lies on the bottom edge only
        if (turning) _turnPass!.Apply(_context, _renderTarget, _width, _height, _appliedEdge);
        else ClearSpans();

        // Pace from the start of the present: Present(1) itself waits for the monitor's vblank, so the
        // interval has to cover that wait or 30 fps would come out as 20.
        _lastPresent = Stopwatch.GetTimestamp();
        _swapChain.Chain.Present(1, PresentFlags.None).CheckError();

        if (!_shown)
        {
            ShowWindow(_hwnd, SwShowNoActivate);
            _shown = true;
            if (_dock != IntPtr.Zero)
            {
                // showing a topmost window may lift it above the dock again
                WindowStyling.PlaceBelow(_hwnd, _dock);
            }
        }
    }

    // ---- scene changes ---------------------------------------------------------------------------

    private void TakePendingScene()
    {
        IGpuScene? next;
        SceneTransition move;
        lock (_sceneGate)
        {
            next = _pendingScene;
            move = _pendingMove;
            _pendingScene = null;
        }

        if (next is null || _device is null) return;
        try
        {
            next.Initialize(_device);
            next.Resize(SceneWidth, SceneHeight);
        }
        catch (Exception ex)
        {
            // a scene that cannot start leaves the one that plays alone
            Log(ex);
            try { next.ReleaseDevice(); next.Dispose(); } catch (Exception inner) { Log(inner); }
            return;
        }

        // a newer change replaces a cut still waiting for its kick
        DropArmed();
        if (move == SceneTransition.TapeCut)
        {
            _armed = next;
            _armedAt = _time;
            return;
        }

        StartMove(next, move, 0);
    }

    // a move still running ends at once: its old scene goes, the scene it brought in becomes the old one
    private void StartMove(IGpuScene next, SceneTransition move, int variant)
    {
        DropOutgoing();
        _outgoing = _scene;
        _scene = next;
        _move = move;
        _moveStart = _time;
        _cutVariant = variant;
        _cutSeed = (float)(_cutDice.NextDouble() * 97.0);
        _moveSeconds = SceneTransitionPass.Seconds(move, variant);
    }

    /// <summary>Cuts to the waiting scene on a kick, or once it has waited long enough (no beat, or no music).</summary>
    private void FireArmed()
    {
        if (_armed is null) return;
        if (_frame.Audio.Kick <= 0 && _time - _armedAt < ArmSeconds) return;
        var next = _armed;
        _armed = null;
        // mostly torn cuts, sometimes a smear, a dip through black or a focus pull
        double roll = _cutDice.NextDouble();
        int variant = roll < .4 ? 0 : roll < .65 ? 1 : roll < .8 ? 2 : 3;
        StartMove(next, SceneTransition.TapeCut, variant);
    }

    private void DropArmed()
    {
        if (_armed is null) return;
        try { _armed.ReleaseDevice(); _armed.Dispose(); } catch (Exception ex) { Log(ex); }
        _armed = null;
    }

    private void DropOutgoing()
    {
        if (_outgoing is null) return;
        try { _outgoing.ReleaseDevice(); _outgoing.Dispose(); } catch (Exception ex) { Log(ex); }
        _outgoing = null;
    }

    /// <summary>The scene into <paramref name="target"/>; during a move, both scenes through the transition pass.</summary>
    private void RenderScenes(ID3D11RenderTargetView target)
    {
        if (_outgoing is not null && _context is not null)
        {
            double progress = (_time - _moveStart) / _moveSeconds;
            if (progress >= 1 || progress < 0)
            {
                DropOutgoing();
            }
            else
            {
                if (!_transitionUnavailable) _transitionPass ??= CreateTransitionPass();
                if (_transitionPass is { OldTarget: { } oldTarget, NewTarget: { } newTarget })
                {
                    var clear = new Color4(0, 0, 0, 0);
                    _context.ClearRenderTargetView(oldTarget, clear);
                    _context.ClearRenderTargetView(newTarget, clear);
                    _outgoing.Render(_context, oldTarget, _frame);
                    _scene.Render(_context, newTarget, _frame);
                    _transitionPass.Apply(_context, target, _move, (float)progress, _cutVariant, _cutSeed);
                    return;
                }

                // without the pass the change is a cut
                DropOutgoing();
            }
        }

        _scene.Render(_context!, target, _frame);
    }

    private SceneTransitionPass? CreateTransitionPass()
    {
        if (_device is null) return null;
        SceneTransitionPass? pass = null;
        try
        {
            pass = new SceneTransitionPass();
            pass.Initialize(_device);
            pass.Resize(SceneWidth, SceneHeight);
            return pass;
        }
        catch (Exception ex)
        {
            pass?.Dispose();
            _transitionUnavailable = true;
            Debug.WriteLine($"[Floe.Gpu] transition pass: {ex.Message}");
            return null;
        }
    }

    // ---- device ----------------------------------------------------------------------------------

    private void CreateDevice()
    {
        _device = GpuDevice.Create();
        _context = _device.ImmediateContext;
        _swapChain = GpuSwapChain.Create(_device, _hwnd, _width, _height);
        CreateTarget();
    }

    private void CreateTarget()
    {
        if (_device is null || _swapChain is null) return;
        using var backBuffer = _swapChain.Chain.GetBuffer<ID3D11Texture2D>(0);
        _renderTarget = _device.CreateRenderTargetView(backBuffer, null);
    }

    // Made on first use, so a layer that never turns the LED look on never pays for its picture and shaders.
    private LedScreenPass? CreateLedPass()
    {
        if (_device is null) return null;
        LedScreenPass? pass = null;
        try
        {
            pass = new LedScreenPass();
            pass.Initialize(_device);
            pass.Resize(SceneWidth, SceneHeight);
            return pass;
        }
        catch (Exception ex)
        {
            pass?.Dispose();
            _ledUnavailable = true;
            Debug.WriteLine($"[Floe.Gpu] led pass: {ex.Message}");
            return null;
        }
    }

    private ClearFeatherPass? CreateFeatherPass()
    {
        if (_device is null) return null;
        ClearFeatherPass? pass = null;
        try
        {
            pass = new ClearFeatherPass();
            pass.Initialize(_device);
            return pass;
        }
        catch (Exception ex)
        {
            pass?.Dispose();
            // the spans are then cleared with hard ends rather than not at all
            _featherUnavailable = true;
            Debug.WriteLine($"[Floe.Gpu] feather pass: {ex.Message}");
            return null;
        }
    }

    private EdgeTurnPass? CreateTurnPass()
    {
        if (_device is null) return null;
        EdgeTurnPass? pass = null;
        try
        {
            pass = new EdgeTurnPass();
            pass.Initialize(_device);
            pass.Resize(StripWidth, StripHeight);
            return pass;
        }
        catch (Exception ex)
        {
            pass?.Dispose();
            // the strip then plays unturned rather than not at all
            _turnUnavailable = true;
            Debug.WriteLine($"[Floe.Gpu] edge pass: {ex.Message}");
            return null;
        }
    }

    private ShrinkPass? CreateShrinkPass()
    {
        if (_device is null) return null;
        ShrinkPass? pass = null;
        try
        {
            pass = new ShrinkPass();
            pass.Initialize(_device);
            pass.Resize(SceneWidth, SceneHeight);
            return pass;
        }
        catch (Exception ex)
        {
            pass?.Dispose();
            // the strip then keeps its full height rather than not playing at all
            _shrinkUnavailable = true;
            Debug.WriteLine($"[Floe.Gpu] shrink pass: {ex.Message}");
            return null;
        }
    }

    private void RecoverDevice()
    {
        DropOutgoing();
        DropArmed();
        _scene.ReleaseDevice();
        ReleaseDevice();
        _device = GpuDevice.Create();
        _context = _device.ImmediateContext;
        _swapChain = GpuSwapChain.Create(_device, _hwnd, _width, _height);
        CreateTarget();
        _scene.Initialize(_device);
        _scene.Resize(SceneWidth, SceneHeight);
        _lastPresent = 0;
        Debug.WriteLine("[Floe.Gpu] device lost; recreated");
    }

    private void ReleaseDevice()
    {
        _ledPass?.Dispose();
        _ledPass = null;
        _transitionPass?.Dispose();
        _transitionPass = null;
        _transitionUnavailable = false;
        _turnPass?.Dispose();
        _turnPass = null;
        _turnUnavailable = false;
        _shrinkPass?.Dispose();
        _shrinkPass = null;
        _shrinkUnavailable = false;
        _featherPass?.Dispose();
        _featherPass = null;
        _featherUnavailable = false;
        // a new device may compile the pass fine even if the last one could not
        _ledUnavailable = false;
        _renderTarget?.Dispose();
        _renderTarget = null;
        _swapChain?.Dispose();
        _swapChain = null;
        _context1?.Dispose();
        _context1 = null;
        _context?.Dispose();
        _context = null;
        _device?.Dispose();
        _device = null;
    }

    // ---- window ----------------------------------------------------------------------------------

    private void CreateWindow()
    {
        var instance = GetModuleHandleW(null);
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = instance,
            lpszClassName = _className,
        };
        if (RegisterClassEx(ref wc) == 0)
        {
            throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastWin32Error()}");
        }

        const uint exStyle = WsExNoRedirectionBitmap | WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExTopmost;
        var hwnd = CreateWindowExW(
            exStyle,
            _className,
            "Floe GPU Visualizer",
            WsPopup,
            0, 0, 1, 1,
            IntPtr.Zero,
            IntPtr.Zero,
            instance,
            IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastWin32Error()}");
        }

        _hwnd = hwnd;
        SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha);
    }

    private IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WmNcHitTest:
                return new IntPtr(HtTransparent);
            case WmMouseActivate:
                return new IntPtr(MaNoActivate);
            case WmEraseBackground:
                return new IntPtr(1);
            case WmClose:
                return IntPtr.Zero;
            default:
                return DefWindowProcW(hwnd, message, wParam, lParam);
        }
    }

    private static void PumpMessages()
    {
        while (PeekMessageW(out var message, IntPtr.Zero, 0, 0, PmRemove))
        {
            if (message.Message == WmQuit) return;
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
    }

    private void Log(Exception exception)
    {
        if (_logged) return;
        _logged = true;
        Debug.WriteLine($"[Floe.Gpu] {exception}");
        try { Floe.Core.Services.FloeLog.Write($"gpu error {exception.GetType().Name}: {exception.Message}"); }
        catch { }
    }

    // ---- interop ---------------------------------------------------------------------------------

    private const uint WsPopup = 0x80000000;
    private const uint WsExNoRedirectionBitmap = 0x00200000;
    private const uint WsExLayered = 0x00080000;
    private const uint WsExTransparent = 0x00000020;
    private const uint WsExToolWindow = 0x00000080;
    private const uint WsExNoActivate = 0x08000000;
    private const uint WsExTopmost = 0x00000008;
    private const uint LwaAlpha = 0x00000002;
    private const int SwShowNoActivate = 4;
    private const int SwHide = 0;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const int HtTransparent = -1;
    private const int MaNoActivate = 3;
    private const uint WmNcHitTest = 0x0084;
    private const uint WmMouseActivate = 0x0021;
    private const uint WmEraseBackground = 0x0014;
    private const uint WmClose = 0x0010;
    private const uint WmQuit = 0x0012;
    private const uint PmRemove = 0x0001;
    private const uint QsAllInput = 0x04FF;
    private const uint WaitObject0 = 0;
    private const uint Infinite = 0xFFFFFFFF;

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public WndProc lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX wndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UnregisterClass(string className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    // posts the change to the window's own thread instead of waiting on it
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hwnd, int command);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PeekMessageW(out MSG message, IntPtr hwnd, uint filterMin, uint filterMax, uint remove);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessageW(ref MSG message);

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjects(uint count, IntPtr[] handles, bool waitAll, uint milliseconds, uint wakeMask);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}
