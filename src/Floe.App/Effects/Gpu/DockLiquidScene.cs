namespace Floe.App.Effects.Gpu;

/// <summary>
/// The glass dock half full of a heavy blue liquid, as in the wave boxes with oil over coloured water: the pointer drags
/// it along, it runs up the end of the dock, turns and comes back, slow and soft. The surface is a real one, a row of
/// columns obeying the shallow-water equations between two walls, so what the hand does is what the liquid answers.
/// Like the dock's lights it is cut to the dock's outline last of all, so nothing stands outside the glass.
/// </summary>
public sealed class DockLiquidScene : FeedbackGpuScene, IDockLight
{
    private const int Columns = 160, HeightsAt = 40, SwellAt = HeightsAt + Columns, ConstantFloats = SwellAt + 4;
    // DIPs per second: how fast a wave runs. A dock's length and back takes about twelve seconds: dense to look at, but it rises and sinks as if it weighed
    // nothing (Haluk, 22.12.2026: heavy, yet moving like air)
    private const float WaveSpeed = 185, Drag = .17f, Thickness = 2300, Step = 1 / 240f;

    private readonly float[] _height = new float[Columns], _flow = new float[Columns + 1], _thick = new float[Columns + 1];
    private float _pointer = float.NaN, _seen = float.NaN, _push, _owed, _bass, _level, _clock, _stir, _sway;
    // the little sailing ship: place and speed along the dock, how it leans, which way it heads (-1 .. 1, turning slowly)
    private float _ship = float.NaN, _shipSpeed, _lean, _leanSpeed, _heading = 1, _course = 1;

    public DockLiquidScene() : base(ConstantFloats, Header + FeedbackMain, Header + ShowMain)
    {
    }

    /// <summary>Where the pointer is over the dock, in DIPs from its left end; NaN while it is elsewhere. Set from the UI thread.</summary>
    public float Pointer
    {
        get => Volatile.Read(ref _pointer);
        set => Volatile.Write(ref _pointer, value);
    }

    public float CornerRadius { get; set; } = 22;

    private volatile DockOutline? _dock;

    public DockOutline? Dock { get => _dock; set => _dock = value; }

    private volatile bool _quiet;

    public bool Quiet => _quiet;

    /// <summary>The surface over the resting level at a place along the dock, both in DIPs; for tests and for whatever floats.</summary>
    public float SurfaceAt(float x, float width)
    {
        float at = Math.Clamp((x / Math.Max(1, width) * Columns) - .5f, 0, Columns - 1.001f);
        int i = (int)at;
        return _height[i] + ((_height[i + 1] - _height[i]) * (at - i));
    }

    /// <summary>The made-up hand of the previews: where it is along the dock (0..1) at a time; NaN while it is away.</summary>
    internal static float PreviewHand(float t)
    {
        static float Glide(float a, float b, float from, float to, float t)
        {
            float u = Math.Clamp((t - from) / (to - from), 0, 1);
            return a + ((b - a) * u * u * (3 - (2 * u)));
        }

        return t switch
        {
            < 1f => float.NaN,
            < 2.4f => Glide(.12f, .86f, 1.1f, 2.1f, t),
            < 5.5f => float.NaN,
            < 6.8f => Glide(.9f, .15f, 5.6f, 6.5f, t),
            < 9.2f => float.NaN,
            < 12.2f => .5f + (.22f * MathF.Sin((t - 9.2f) * 5.2f)),
            _ => float.NaN,
        };
    }

    /// <summary>All the liquid there is over the resting level; stays 0 however it is stirred.</summary>
    public float Spilled => _height.Sum();

    protected override void Advance(GpuFrame frame)
    {
        float dt = Math.Clamp(frame.Dt, 0f, .1f);
        var a = frame.Audio;
        _bass += (a.Bass - _bass) * (1 - MathF.Exp(-dt * (a.Bass > _bass ? 24 : 5)));
        _level += (a.Level - _level) * (1 - MathF.Exp(-dt * 6));
        var dock = _dock ?? DockOutline.Whole(frame, CornerRadius);
        float width = dock.Width, deep = dock.Height * .5f;

        float pointer = Pointer;
        float wanted = 0;
        if (!float.IsNaN(pointer) && !float.IsNaN(_seen) && dt > 0) wanted = Math.Clamp((pointer - _seen) / dt, -2200, 2200);
        _seen = pointer;
        // the pointer moves in jumps between two frames; the hand behind it does not
        _push += (wanted - _push) * (1 - MathF.Exp(-dt * 22));

        _owed = Math.Min(_owed + dt, .1f);
        while (_owed >= Step)
        {
            _owed -= Step;
            Flow(width, deep, pointer);
            Sail(width);
        }

        _sway = (_sway + dt) % 10000f;
        float steep = 0;
        for (int i = 1; i < Columns; i++) steep = Math.Max(steep, MathF.Abs(_height[i] - _height[i - 1]));
        float moved = 0;
        for (int i = 0; i < Columns; i++) moved = Math.Max(moved, MathF.Abs(_height[i]));
        _quiet = moved < 6f && _stir < .12f && _bass < .02f && float.IsNaN(pointer) && MathF.Abs(_shipSpeed) < 6;
        _stir += (Math.Clamp(steep / 5, 0, 1) - _stir) * (1 - MathF.Exp(-dt * 5));
        _clock = (_clock + (dt * (.25f + _stir))) % 1000f;
    }

    private volatile float _shipFrom;

    /// <summary>Where the water the ship can be seen on begins, in DIPs from the dock's left end: past the song's card, 0 without one.</summary>
    public float ShipFrom { get => _shipFrom; set => _shipFrom = value; }

    // The ship goes with the liquid under it, slides down its slope, and drifts home when all is still.
    private void Sail(float width)
    {
        const float half = 17;
        float from = _shipFrom, first = from > 0 && from < width - (4 * half) ? from + half + 3 : half;
        float home = first > half ? (first + width - half) * .5f : width * .77f;
        if (float.IsNaN(_ship)) _ship = home;
        _ship = Math.Clamp(_ship, half, width - half);
        float slope = (SurfaceAt(_ship + 11, width) - SurfaceAt(_ship - 11, width)) / 22;
        float stream = _flow[Math.Clamp((int)(_ship / width * Columns), 1, Columns - 1)];
        _shipSpeed += Step * ((((stream * .75f) - _shipSpeed) * 1.5f) - (slope * 150) + ((home - _ship) * .035f));
        // the card opened over it: it sails out rather than jumping
        if (_ship < first) _shipSpeed += Step * (((first - _ship) * 9) + 60);
        _ship += Step * _shipSpeed;
        if (_ship > width - half || (_ship < first && _ship > first - 3 && _shipSpeed < 0)) { _shipSpeed *= -.25f; _ship = Math.Clamp(_ship, first, width - half); }
        // it leans with the wave, a little late and a little too far, as a thing with a mast does
        _leanSpeed += Step * ((((MathF.Atan(slope) * 1.15f) - (_shipSpeed * .0011f) - _lean) * 26) - (_leanSpeed * 3.2f));
        _lean += Step * _leanSpeed;
        if (MathF.Abs(_shipSpeed) > 14) _course = MathF.Sign(_shipSpeed);
        _heading += (_course - _heading) * Step * 2.4f;
    }

    private void Flow(float width, float deep, float pointer)
    {
        float dx = width / Columns, pull = WaveSpeed * WaveSpeed / deep;
        for (int i = 1; i < Columns; i++)
        {
            float f = _flow[i];
            float slope = (_height[i] - _height[i - 1]) / dx;
            float thick = (_flow[i - 1] - (2 * f) + _flow[i + 1]) / (dx * dx) * Thickness;
            // a breath that never quite stops: long swells passing under the surface
            float breath = (46 * MathF.Sin((i * dx * .017f) - (_sway * .55f))) + (30 * MathF.Sin((i * dx * .029f) + (_sway * .38f)));
            f += Step * ((-pull * slope) + thick - (Drag * f) + breath);
            if (!float.IsNaN(pointer))
            {
                // the hand drags the liquid under it towards its own speed
                float away = ((i * dx) - pointer) / 80;
                float grip = MathF.Exp(-away * away) * Math.Min(1, MathF.Abs(_push) / 60);
                f += ((_push * .20f) - f) * grip * 3.6f * Step;
            }

            _thick[i] = f;
        }

        Array.Copy(_thick, 1, _flow, 1, Columns - 1);
        float most = deep * .74f;
        for (int i = 0; i < Columns; i++) _height[i] -= Step * deep * (_flow[i + 1] - _flow[i]) / dx;

        // a crest near the top of the glass, or a trough near its floor, gives its excess to its neighbours, so the
        // liquid neither leaves the dock nor grows or shrinks
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < Columns; i++)
            {
                float over = _height[i] > most ? _height[i] - most : _height[i] < -most ? _height[i] + most : 0;
                if (over == 0) continue;
                _height[i] -= over;
                int left = i > 0 ? i - 1 : 1, right = i < Columns - 1 ? i + 1 : Columns - 2;
                _height[left] += over * .5f;
                _height[right] += over * .5f;
            }
        }
    }

    protected override void Fill(GpuFrame frame)
    {
        var d = Data;
        d[0] = frame.Width;
        d[1] = frame.Height;
        d[2] = frame.PixelsPerDip;
        d[3] = Math.Clamp(frame.Fade, 0, 1);
        d[4] = _bass;
        d[5] = _level;
        d[6] = _clock;
        var dock = _dock ?? DockOutline.Whole(frame, CornerRadius);
        d[7] = dock.Radius;
        dock.Put(d, 12, SwellAt);
        d[8] = _stir;
        d[9] = _ship;
        d[10] = _lean;
        d[11] = _heading;
        PutBands(16, frame);
        Array.Copy(_height, 0, d, HeightsAt, Columns);
    }

    private const string Header = """
        cbuffer DockLiquid : register(b0)
        {
            float2 Size;
            float Dip;
            float Fade;
            float Bass;
            float Level;
            float Clock;
            float Radius;
            float Stir;
            float3 Ship;     // place, lean, heading
            float4 Box;
            float4 Bands[6];
            float4 Column[40];
            float4 Swell;
        };

        """ + ShaderHelpers + DockOutline.Hlsl + """

        float At(int i) { i = clamp(i, 0, 159); return Column[i / 4][i % 4]; }

        // the surface at u (0..1) as a smooth curve through the columns; y is its slope per column
        float2 Surface(float u)
        {
            float f = saturate(u) * 160.0 - .5;
            int i = (int)floor(f);
            float t = f - i;
            float a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
            float k1 = c - a, k2 = 2 * a - 5 * b + 4 * c - d, k3 = 3 * (b - c) + d - a;
            return float2(b + .5 * t * (k1 + t * (k2 + t * k3)), .5 * (k1 + t * (2 * k2 + 3 * t * k3)));
        }

        """;

    private const string FeedbackMain = """
        float4 main(float4 pos : SV_Position) : SV_Target { return 0; }
        """;

    private const string ShowMain = """

        // inside a triangle whose corners run anticlockwise (y up), in DIPs, negative outside
        float Tri(float2 p, float2 a, float2 b, float2 c)
        {
            float2 e = b - a, f = c - b, g = a - c;
            return min(min(dot(p - a, normalize(float2(-e.y, e.x))), dot(p - b, normalize(float2(-f.y, f.x)))), dot(p - c, normalize(float2(-g.y, g.x))));
        }

        // the sailing ship: colour and cover at q, DIPs from its waterline, x towards the bow and y up
        float4 Sailer(float2 q)
        {
            float4 o = 0;
            float px = Dip;
            float mast = saturate((.55 - abs(q.x - .5)) * px) * step(1.0, q.y) * step(q.y, 29.0);
            o = lerp(o, float4(.62, .42, .24, 1), mast);
            // the sails belly out towards the bow
            float belly = 1.6 * sin(saturate((q.y - 4.0) / 23.0) * 3.14159);
            float2 s = float2(q.x - belly, q.y);
            float jib = Tri(s, float2(1.8, 5.0), float2(12.5, 5.6), float2(1.8, 24.5));
            float main_ = Tri(s, float2(-11.5, 4.6), float2(-.6, 4.6), float2(-.6, 28.0));
            float light_ = .80 + .20 * saturate(q.y / 26.0) - .10 * saturate(-q.x / 10.0);
            o = lerp(o, float4(float3(1.0, .97, .90) * light_, 1), saturate(jib * px));
            o = lerp(o, float4(float3(1.0, .94, .84) * (light_ - .05), 1), saturate(main_ * px));
            // the hull, sheer rising to the bow, a red band under a pale rail
            float sheer = 3.4 + .0085 * (q.x + 2.0) * (q.x + 2.0);
            float side = 12.6 + .55 * q.y;
            float hull = min(min(sheer - q.y, q.y + 5.0), min(side + 1.5 - q.x, side - 1.8 + q.x) * .85);
            float3 wood = lerp(float3(.56, .13, .10), float3(.96, .90, .80), smoothstep(sheer - 1.7, sheer - 1.3, q.y));
            return lerp(o, float4(wood, 1), saturate(hull * px));
        }

        float4 main(float4 pos : SV_Position) : SV_Target
        {
            float2 p = pos.xy / Dip - Box.xy, S = Box.zw;
            [branch] if (Outline(p) > .5) return 0;
            float wall = min(p.x, S.x - p.x);
            float2 front = Surface(p.x / S.x);
            // the far side of the box: the same wave seen a little further along and lower in height, for depth
            float2 rear = Surface((p.x + 15.0) / S.x);
            float meniscus = 2.6 * exp(-wall / 5.0);
            float level = S.y * .5;
            float yF = level - front.x - meniscus;
            float yR = level - rear.x * .86 - 4.2 - meniscus * .6;
            float d = p.y - yF;                                               // under the near surface
            float r = p.y - yR;                                               // under the far one
            float under = smoothstep(-.6, .6, d * Dip * .5), behind = smoothstep(-.6, .6, r * Dip * .5) * (1 - under);
            float lean = front.y / (S.x / 160.0);                             // the slope, DIP per DIP

            // the body: lit aqua under the surface, sinking to ink; swirls of thicker dye that move with the stirring
            float deep = saturate(d / (S.y * .62));
            float dye = Noise(float2(p.x / 46.0 + Clock * .25, d / 11.0 + front.x * .05)) * .6 + Noise(float2(p.x / 17.0 - Clock * .4, d / 6.0)) * .4;
            float3 body = lerp(float3(.03, .47, .93), float3(.012, .10, .46), smoothstep(0, .75, deep));
            body *= .80 + .40 * dye;
            // light that the wave gathers: brighter under a crest, dimmer in a trough
            float crest = saturate(front.x / (S.y * .30));
            body *= 1 + clamp(front.x / S.y * 1.3, -.35, .5);
            // a raised crest is thin: light comes through it, sea-green and soft
            body = lerp(body, float3(.16, .74, .92), crest * exp(-max(d, 0) / 13.0) * .62);
            // the music glows up from the floor
            body += float3(.02, .34, .62) * exp(-(S.y - p.y) / 11.0) * (.10 + .85 * Bass) * (.6 + .6 * dye);
            // threads of light on the way down
            float ray = pow(saturate(Noise(float2((p.x - d * .5) / 9.0 + Clock * .6, Clock * .35))), 4);
            body += float3(.12, .45, .60) * ray * exp(-max(d, 0) / 13.0) * .8;

            float3 c = body * under;
            float a = .86 * under;

            // the band of surface between the near side and the far one, seen from just above
            float3 skin = lerp(float3(.16, .62, .96), float3(.42, .84, 1.0), saturate(.5 - lean * 1.6));
            c += skin * behind * .62;
            a += .60 * behind;

            // the two edges catch the light, the slope that faces it most
            float shine = saturate(.55 - lean * 1.5);
            float edge = exp(-pow(d / .75, 2)), far = exp(-pow(r / .6, 2)) * (1 - under);
            c += float3(.80, .96, 1.0) * edge * (.30 + .75 * shine);
            c += float3(.55, .85, 1.0) * far * .30;
            a = max(a, max(edge * (.5 + .4 * shine), far * .4));

            // the ship rides between the far surface and the near one, so the liquid closes over its keel
            float2 at = p - float2(Ship.x, level - Surface(Ship.x / S.x).x - 1.6);
            [branch] if (abs(at.x) < 34.0)
            {
                float sn = sin(Ship.y), cs = cos(Ship.y);
                float2 q = float2(at.x * cs - at.y * sn, -(at.x * sn + at.y * cs)) / .92;
                // turning about, it shows its side narrower for a moment
                q.x /= (Ship.z < 0 ? -1 : 1) * max(abs(Ship.z), .42);
                float4 ship = Sailer(q);
                float wet = under * .80;
                float cover = ship.a * (1 - wet);
                c = c * (1 - cover) + ship.rgb * cover;
                a = a * (1 - cover) + cover;
            }

            // the clear oil over it fills the glass to the top: a pale tint, thicker towards the water, with slow veils
            // that lean with the wave and a soft light where it meets the glass above
            float oil = (1 - under) * (1 - behind) * (1 - saturate(a));
            float near_ = exp(-max(-r, 0) / 12.0);
            float veil = Noise(float2((p.x + front.x * 2.0) / 58.0 - Clock * .22, (p.y + front.x * .6) / 15.0));
            float3 pale = lerp(float3(.50, .80, .86), float3(.96, .86, .62), .35 + .4 * veil);
            float thick = .13 + .10 * near_ + .07 * veil + .10 * exp(-max(p.y, 0) / 2.2);
            c += pale * thick * oil;
            a += thick * 1.15 * oil;

            c += (Hash(pos.xy) - .5) * .008 * under;
            float inside = saturate(-Outline(p) * Dip) * Fade;
            a = saturate(a) * inside;
            return float4(min(saturate(c) * inside, a + .25 * inside * saturate(edge)), max(a, .25 * inside * saturate(edge)));
        }
        """;
}
