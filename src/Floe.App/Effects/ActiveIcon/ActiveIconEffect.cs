using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Floe.App.Effects.MetalRim;
using Floe.App.Effects.Visualizer;
using Floe.App.Services;

namespace Floe.App.Effects.ActiveIcon;

public enum ActiveIconMode
{
    Neon = 0,
    Glass = 1,
}

/// <summary>Neon tube or glass ripples drawn straight onto the active dock icon.</summary>
public sealed class ActiveIconEffect : ShaderEffect
{
    /// <summary>Room the effect may draw in around the icon (DIP); icons sit 8 DIP apart.</summary>
    public const double Pad = 22;

    private static readonly Lazy<PixelShader?> Shader = new(() => ShaderCompiler.LoadShader("Floe.ActiveIcon.hlsl"));
    // the film studies (IconLab): read from the prebuilt cache only on the UI thread; a missing one is
    // compiled once on a worker thread and cached after (a failed one is cached as null and falls back)
    private static readonly object StudyGate = new();
    private static readonly Dictionary<string, PixelShader?> Studies = new();
    private static readonly HashSet<string> PendingStudies = new();

    /// <summary>Raised on a worker thread when a study finishes compiling; UI listeners must dispatch.</summary>
    public static event Action<string, PixelShader?>? StudyCompiled;

    private static PixelShader? StudyShader(string id)
    {
        lock (StudyGate) return Studies.TryGetValue(id, out var cached) ? cached : null;
    }

    // Never blocks: the HLSL compiler takes seconds and IsStudyAvailable runs on the dock's UI thread.
    private static void RequestStudy(string id)
    {
        lock (StudyGate)
        {
            if (Studies.ContainsKey(id) || !PendingStudies.Add(id)) return;
        }

        _ = System.Threading.Tasks.Task.Run(() =>
        {
            PixelShader? shader = null;
            try
            {
                shader = new PixelShader();
                using var stream = new System.IO.MemoryStream(IconLab.Compile(id, "ps_3_0"), writable: false);
                shader.SetStreamSource(stream);
                shader.Freeze();
            }
            catch (Exception ex)
            {
                ShaderCompiler.Log($"Icon study {id} disabled: {ex.Message}");
            }

            lock (StudyGate)
            {
                Studies[id] = shader;
                PendingStudies.Remove(id);
            }

            StudyCompiled?.Invoke(id, shader);
        });
    }

    /// <summary>Whether this film study is ready (ps_3_0); a missing one starts compiling in the background.</summary>
    public static bool IsStudyAvailable(string id)
    {
        if (StudyShader(id) is not null) return true;
        RequestStudy(id);
        return false;
    }

    private string? _study;

    /// <summary>A film study from <see cref="IconLab"/> instead of the neon / glass modes; null goes back to them.</summary>
    public string? Study
    {
        get => _study;
        set
        {
            // re-evaluated even for the same id: a study that was still compiling falls back to neon
            // until it is ready, and the next aura pass must pick the finished shader up
            _study = value;
            // the unseen world's smoke drifts all the time, and dropping from the monitor's rate to the ambient one
            // the moment the dock rests is plain to see
            _clock.IdleFps = value is not null && value.StartsWith("F11.", StringComparison.Ordinal) ? SmokeFps : 0;
            PixelShader = value is null ? Shader.Value : StudyShader(value) ?? Shader.Value;
            if (value is not null) RequestStudy(value);
        }
    }

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(ActiveIconEffect), 0);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    public static readonly DependencyProperty FieldProperty = RegisterPixelShaderSamplerProperty(nameof(Field), typeof(ActiveIconEffect), 1, SamplingMode.Bilinear);
    public Brush Field { get => (Brush)GetValue(FieldProperty); set => SetValue(FieldProperty, value); }

    // a picture a study reads besides the icon: the One Ring's inscription (RingScript)
    public static readonly DependencyProperty ScriptProperty = RegisterPixelShaderSamplerProperty(nameof(Script), typeof(ActiveIconEffect), 2, SamplingMode.Bilinear);
    public Brush Script { get => (Brush)GetValue(ScriptProperty); set => SetValue(ScriptProperty, value); }

    public static readonly DependencyProperty TimeProperty = Register(nameof(Time), 0.0, 0);
    public double Time { get => (double)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }

    public static readonly DependencyProperty ModeProperty = Register(nameof(Mode), 0.0, 1);
    public double Mode { get => (double)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    public static readonly DependencyProperty ColorAProperty = Register(nameof(ColorA), Color.FromRgb(255, 51, 178), 2);
    public Color ColorA { get => (Color)GetValue(ColorAProperty); set => SetValue(ColorAProperty, value); }

    public static readonly DependencyProperty ColorBProperty = Register(nameof(ColorB), Color.FromRgb(51, 230, 255), 3);
    public Color ColorB { get => (Color)GetValue(ColorBProperty); set => SetValue(ColorBProperty, value); }

    public static readonly DependencyProperty StrengthProperty = Register(nameof(Strength), 0.0, 4);
    public double Strength { get => (double)GetValue(StrengthProperty); set => SetValue(StrengthProperty, value); }

    public static readonly DependencyProperty BoxProperty = Register(nameof(Box), new Point(1, 0), 5);
    public Point Box { get => (Point)GetValue(BoxProperty); set => SetValue(BoxProperty, value); }

    // seconds since the effect went onto this icon: the CP77 studies play their lock-in on it
    public static readonly DependencyProperty AgeProperty = Register(nameof(Age), 0.0, 6);
    public double Age { get => (double)GetValue(AgeProperty); set => SetValue(AgeProperty, value); }

    // 0 = the study as drawn, 1 = its light pulled into the icon: a click bites the wisps in
    public static readonly DependencyProperty PullProperty = Register(nameof(Pull), 0.0, 7);
    public double Pull { get => (double)GetValue(PullProperty); set => SetValue(PullProperty, value); }

    /// <summary>The unseen world's smoke while the dock rests, on the icon and round the dock.</summary>
    public const double SmokeFps = 60;

    private readonly PacedClock _clock;
    private double _lastTime = double.NegativeInfinity;
    private double _startedAt = double.NaN;

    public ActiveIconEffect(double iconSize)
    {
        // inside the dock window: every other visualizer frame is plenty for a slow colour flow
        _clock = new PacedClock(now =>
        {
            // the neon only flows its colour slowly: 12 fps is indistinguishable and saves constant writes;
            // the glass ripples move, and need twice that to glide
            // the film studies move all the time (rain, rings, light walls): they need a smooth rate
            double fps = Math.Min(_study is not null ? 30 : Mode >= 0.5 ? 24 : 12, Performance.AmbientFps);
            // the unseen world's smoke is held to its own rate by the clock (see Study)
            if (!VisualizerPacing.DockAnimating && (fps <= 0 || (_clock!.IdleFps <= 0 && now - _lastTime < 1.0 / fps)))
            {
                return;
            }

            _lastTime = now;
            FpsLog.Tick("ActiveIcon " + (_study ?? "neon"));
            if (double.IsNaN(_startedAt)) _startedAt = now;
            // capped: only the first second matters, and a small number keeps its precision
            Age = Math.Min(now - _startedAt, 60.0);
            // wrapped: the shaders' noise and sines lose precision on a clock that has run for days
            Time = now % 3600.0;
        }, 2, everyFrameWhileDockAnimates: true);
        PixelShader = Shader.Value;
        PaddingLeft = PaddingTop = PaddingRight = PaddingBottom = Pad;
        Box = new Point(iconSize + (2 * Pad), iconSize);
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(FieldProperty);
        UpdateShaderValue(ScriptProperty);
        foreach (var property in new[] { TimeProperty, ModeProperty, ColorAProperty, ColorBProperty, StrengthProperty, BoxProperty, AgeProperty, PullProperty })
        {
            UpdateShaderValue(property);
        }
    }

    public static bool IsAvailable => Shader.Value is not null;

    /// <summary>Starts the clock and fades in; call when the effect goes onto an icon.</summary>
    public void Start()
    {
        _startedAt = double.NaN;
        Age = 0;
        // the wisps start over on this icon, not sucked in from the last click
        BeginAnimation(PullProperty, null);
        Pull = 0;
        _clock.Start();
        BeginAnimation(StrengthProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = new QuadraticEase() });
    }

    /// <summary>Stops the clock so a detached effect costs no frames.</summary>
    public void Stop()
    {
        _clock.Stop();
        BeginAnimation(StrengthProperty, null);
        BeginAnimation(PullProperty, null);
        Pull = 0;
    }

    public void SetVisible(bool visible)
    {
        if (visible) _clock.Start();
        else _clock.Stop();
    }

    private static DependencyProperty Register<T>(string name, T value, int register) =>
        DependencyProperty.Register(name, typeof(T), typeof(ActiveIconEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
