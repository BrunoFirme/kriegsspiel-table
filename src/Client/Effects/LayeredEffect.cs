using System.Numerics;
using KTable.Client.Geometry;
using KTable.Core.Model;

namespace KTable.Client.Effects;

public readonly record struct VolleyShot(Vector3 From, Vector3 To, float Starts, float Flight, float Wobble);

public readonly record struct LayerSpan(float Starts, float Lasts, float FadeIn, float FadeOut, float Every)
{
    public bool Always => Starts <= 0 && Lasts <= 0;

    public float Length => Lasts > 0 ? MathF.Min(Lasts, Every - Starts) : Every - Starts;

    public float Shown(float cycle)
    {
        float since = cycle - Starts, length = Length;
        if (since < 0 || since >= length) return 0;
        float on = FadeIn > 0 ? Math.Clamp(since / FadeIn, 0, 1) : 1, off = FadeOut > 0 ? Math.Clamp((length - since) / FadeOut, 0, 1) : 1;
        return on * off;
    }

    public float Age(float cycle) => Length > 0 ? Math.Clamp((cycle - Starts) / Length, 0, 1) : 0;
}

public readonly record struct LayerNow(float Shown, Rgba Tint, float Size, float Turned);

public readonly record struct LayerBar(float From, float To, float Tail);

public sealed class LayerLife
{
    public LayerSpan Span = new(0, 0, 0, 0, (float)LayeredEffect.DefaultEvery);
    public (float at, Rgba c)[]? Ramp;
    public (float x, float y)[]? Curve;
    public float Turns, Phase, Speed = 1;

    public bool Still => Span.Always && Span.FadeIn <= 0 && Span.FadeOut <= 0 && Ramp == null && Curve == null && Turns == 0;

    public LayerNow At(double t)
    {
        float cycle = (float)(t % Span.Every), age = Span.Age(cycle);
        var tint = Ramp != null ? Sampled.Colour(Ramp, age) : Rgba.White;
        return new LayerNow(Span.Shown(cycle) * tint.A, tint, Curve != null ? Sampled.Size(Curve, age) : 1, Turns * (float)t);
    }
}

public static class Sampled
{
    public static Rgba Colour((float at, Rgba c)[] stops, float u)
    {
        if (stops.Length == 0) return Rgba.White;
        if (u <= stops[0].at) return stops[0].c;
        for (int i = 1; i < stops.Length; i++)
        {
            if (u > stops[i].at) continue;
            var (a, b) = (stops[i - 1], stops[i]);
            float k = b.at > a.at ? (u - a.at) / (b.at - a.at) : 1;
            return new Rgba(a.c.R + (b.c.R - a.c.R) * k, a.c.G + (b.c.G - a.c.G) * k, a.c.B + (b.c.B - a.c.B) * k, a.c.A + (b.c.A - a.c.A) * k);
        }
        return stops[^1].c;
    }

    public static float Size((float x, float y)[] keys, float u)
    {
        if (keys.Length == 0) return 1;
        if (u <= keys[0].x) return keys[0].y;
        for (int i = 1; i < keys.Length; i++)
        {
            if (u > keys[i].x) continue;
            var (a, b) = (keys[i - 1], keys[i]);
            return b.x > a.x ? a.y + (b.y - a.y) * (u - a.x) / (b.x - a.x) : b.y;
        }
        return keys[^1].y;
    }
}

public sealed class TailSpec
{
    public float Seconds, Width, Widens, Strength, PatternSize = 1, Run, Glow, Body, Wavy, Rise, Drift;
    public string? Along;
    public bool Lit;
    public (float at, Rgba c)[] Across = { (0, Rgba.White), (1, Rgba.White) };
}

public sealed class RiderSpec
{
    public string When = EffectLayerDef.AtHead, Sprite = "spark";
    public bool Add, Picture;
    public float Size, Seconds, Delay;
    public Vector3 At;
    public (float at, Rgba c)[] Ramp = { (0, Rgba.White), (1, Rgba.White) };
    public (float x, float y)[] Curve = { (0, 1), (1, 1) };
}

public sealed class CarriedSurface
{
    public string When = EffectLayerDef.WhereItLands;
    public float Delay, Seconds;
    public SurfaceSpec Surface = new();
}

public sealed class FeedSpec
{
    public string When = EffectLayerDef.WhereItLands;
    public float Delay, Seconds;
    public EffectLayer Layer = new();
}

public sealed class VolleySpec
{
    public readonly List<VolleyShot> Shots = new();
    public readonly List<TailSpec> Tails = new();
    public readonly List<RiderSpec> Riders = new();
    public readonly List<EffectLayer> Trail = new();
    public readonly List<FeedSpec> Feeds = new();
    public readonly List<CarriedSurface> Surfaces = new();
    public float Every = 5, Speed = 1, Starts, Arc, Drop = 1, Ease = 1, Wobble;
    public float LightRange;
    public Rgba LightColor;
}

public sealed class LineSpec
{
    public Vector3 From, To;
    public float Width, Widens, Strength, PatternSize = 1, Run, Flicker, Glow, Body, SoftStart, SoftEnd, LightRange, Bend, Strikes;
    public int Bends = 6;
    public string? Along, Path;
    public bool Lit = true;
    public (float at, Rgba c)[] Across = { (0, Rgba.White), (1, Rgba.White) };
    public Rgba LightColor;
    public LayerLife Life = new();
}

public static class LinePath
{
    public const int Most = 32;
    const int BowPoints = 16, WavePoints = 24;
    const float Least = 0.0001f;

    public static bool Moves(LineSpec l) => l.Path == EffectLineDef.Jagged && l.Strikes > 0 && l.Bend != 0 || l.Path == EffectLineDef.Waving && l.Run != 0 && l.Bend != 0;

    public static Vector3[] Points(LineSpec l, double t, float seed)
    {
        var along = l.To - l.From;
        float length = along.Length();
        if (l.Path == null || l.Bend == 0 || length < Least) return new[] { l.From, l.To };
        var dir = along / length;
        var side = MathF.Abs(dir.Y) < 0.99f ? Vector3.Normalize(Vector3.Cross(dir, Axis.Up)) : Vector3.UnitX;
        var over = Vector3.Cross(side, dir);
        switch (l.Path)
        {
            case EffectLineDef.Bowed:
            {
                var lift = MathF.Abs(dir.Y) < 0.99f ? Axis.Up : side;
                return Enumerable.Range(0, BowPoints + 1).Select(i => i / (float)BowPoints).Select(u => l.From + along * u + lift * (l.Bend * 4 * u * (1 - u))).ToArray();
            }
            case EffectLineDef.Waving:
            {
                float turn = (float)(t * l.Run);
                float Sway(float u) => l.Bend * MathF.Sin((u * l.Bends - turn) * MathF.Tau);
                return Enumerable.Range(0, WavePoints + 1).Select(i => i / (float)WavePoints).Select(u => l.From + along * u + side * Sway(u)).ToArray();
            }
            default:
            {
                int bends = Math.Clamp(l.Bends, 1, Most - 2), strike = l.Strikes > 0 ? (int)Math.Floor(t * l.Strikes) : 0;
                var rng = new Random(EffectKinds.Seed(seed) * 31 + strike);
                float Stray() => ((float)rng.NextDouble() * 2 - 1) * l.Bend;
                var points = new Vector3[bends + 2];
                points[0] = l.From;
                points[^1] = l.To;
                for (int i = 1; i <= bends; i++)
                    points[i] = l.From + along * ((i + ((float)rng.NextDouble() - 0.5f) * 0.6f) / (bends + 1)) + side * Stray() + over * Stray();
                return points;
            }
        }
    }

    public static Vector3 At(Vector3[] points, float share)
    {
        float total = 0;
        for (int i = 1; i < points.Length; i++) total += Vector3.Distance(points[i - 1], points[i]);
        float want = Math.Clamp(share, 0, 1) * total;
        for (int i = 1; i < points.Length; i++)
        {
            float span = Vector3.Distance(points[i - 1], points[i]);
            if (want <= span || i == points.Length - 1) return span > Least ? Vector3.Lerp(points[i - 1], points[i], Math.Clamp(want / span, 0, 1)) : points[i];
            want -= span;
        }
        return points[^1];
    }
}

public sealed class SurfaceSpec
{
    public string Shape = SurfaceDef.Dome;
    public string? Pattern;
    public Vector3 At, Size;
    public float Fill, Rim, RimWidth, Fade, Strength, PatternSize, PatternSpeed, Glow, LightRange, Facing, Lean;
    public Rgba Color;
    public LayerLife Life = new();
}

public static class LayeredEffect
{
    public const double DefaultEvery = 5;
    public const int MostShots = 240, MostParticles = 900, MostLayers = 24, MostCarried = 16;
    const float LeastScale = 0.05f, MostScale = 40f;
    const float LightFade = 1.3f, LeastBurn = 0.12f, LeastWindow = 0.01f, CarriedSeconds = 0.5f;
    const int MostBends = 30;

    public static double Every(EffectDef e) => e.Every > 0.05 ? e.Every : DefaultEvery;

    public static Vector3 Sizes(EffectDef e, float w, float h)
    {
        var made = e.MadeAt is { W: > 0, H: > 0 } at ? at : new Size2(Math.Max(w, 0.01f), Math.Max(h, 0.01f));
        float x = Mathf.Clamp(Mathf.Max(w, 0.01f) / (float)made.W, LeastScale, MostScale), z = Mathf.Clamp(Mathf.Max(h, 0.01f) / (float)made.H, LeastScale, MostScale);
        return new Vector3(x, Mathf.Sqrt(x * z) * (float)Math.Clamp(e.Height, 0.1, 6), z);
    }

    static IEnumerable<EffectLayerDef> Shown(EffectDef e) => (e.Layers ?? new()).Where(l => !l.Hidden);

    static IEnumerable<EffectLayerDef> All(EffectDef e) => (e.Layers ?? new()).SelectMany(l => l.Flight is { } f ? f.Layers.Prepend(l) : new[] { l });

    public static bool Fires(EffectDef e) => Shown(e).Any(l => l.Flight != null || l.Timed);

    public static bool Tinted(EffectDef e) => All(e).Any(l => l.Tinted);

    public static bool Smokes(EffectDef e) => All(e).Any(l => l.Particles is { Smoke: not null });

    public static bool Lights(EffectDef e) => All(e).Any(l => l.Light != null || l.Line is { Light: > 0 } || l.Surface is { Light: > 0 });

    public static string? Problem(IReadOnlyList<EffectLayerDef> layers)
    {
        if (layers.Count > MostLayers) return $"An effect has at most {MostLayers} layers.";
        foreach (var l in layers)
        {
            if (Flaw(l, carried: false) is { } flaw) return flaw;
            if (l.Flight is not { } flight) continue;
            if (flight.Layers.Count > MostCarried) return $"{Named(l)}: a flight carries at most {MostCarried} layers.";
            foreach (var c in flight.Layers)
                if (Flaw(c, carried: true) is { } inside) return inside;
        }
        return null;
    }

    const string OneBlock = "a layer is one of particles, line, surface, light or flight.";

    public static string Unread(string name) => (name.Length > 0 ? name : "layers") + ": " + OneBlock;

    static string Named(EffectLayerDef l) => l.Name.Length > 0 ? l.Name : l.Type;

    static string? Flaw(EffectLayerDef l, bool carried)
    {
        string name = Named(l);
        int kinds = new object?[] { l.Particles, l.Line, l.Surface, l.Light, l.Flight }.Count(k => k != null);
        if (kinds != 1) return $"{name}: {OneBlock}";
        if (carried && l.Flight != null) return $"{name}: a flight carries particles, lines, surfaces and lights.";
        if (!carried && l.Shown != null) return $"{name}: shown is for a layer inside a flight.";
        if (l.Shown != null && !EffectLayerDef.Places.Contains(l.Shown)) return $"{name}: shown is one of {string.Join(", ", EffectLayerDef.Places)}.";
        if (l.Particles is { } p)
        {
            if (!ParticlesDef.Sprites.Contains(p.Sprite)) return $"{name}: sprite is one of {string.Join(", ", ParticlesDef.Sprites)}.";
            if (p.Smoke is not (null or ParticlesDef.ColdSmoke or ParticlesDef.HotSmoke)) return $"{name}: smoke is {ParticlesDef.ColdSmoke} or {ParticlesDef.HotSmoke}.";
            if (p.Shape is { } from && !ParticlesDef.Shapes.Contains(from)) return $"{name}: a particles shape is one of {string.Join(", ", ParticlesDef.Shapes)}, or left out for a box.";
        }
        if (l.Line is { Along: { } along } && !EffectLineDef.Patterns.Contains(along)) return $"{name}: along is one of {string.Join(", ", EffectLineDef.Patterns)}.";
        if (l.Line is { Path: { } path } && !EffectLineDef.Paths.Contains(path)) return $"{name}: path is one of {string.Join(", ", EffectLineDef.Paths)}, or left out for straight.";
        if (l.Surface is { } surface)
        {
            if (!SurfaceDef.Shapes.Contains(surface.Shape)) return $"{name}: shape is one of {string.Join(", ", SurfaceDef.Shapes)}.";
            if (surface.Pattern is { } pattern && !SurfaceDef.Patterns.Contains(pattern)) return $"{name}: pattern is one of {string.Join(", ", SurfaceDef.Patterns)}.";
        }
        return null;
    }

    public static EffectPlan Plan(EffectDef e, IReadOnlyList<EffectLayerDef> stored, float w, float h, float phase, Rgba color, bool ownPicture, SmokeAir? air, bool playing)
    {
        var made = e.MadeAt is { W: > 0, H: > 0 } at ? at : new Size2(Math.Max(w, 0.01f), Math.Max(h, 0.01f));
        var scale = new Scale(e, Mathf.Max(w, 0.01f) / (float)made.W, Mathf.Max(h, 0.01f) / (float)made.H, color, ownPicture, playing ? 0 : phase, playing);
        var plan = new EffectPlan { Span = Mathf.Max(w, h) / 2, TrailSpan = Mathf.Max(w, h), Speed = scale.Speed };
        int n = 0;
        foreach (var l in stored.Take(MostLayers))
        {
            n++;
            if (l.Hidden || l.OnPlay && !playing) continue;
            if (l.Flight is { } flight) plan.Volleys.Add(scale.Volley(l, flight, n));
            else if (l.Line is { } line) plan.Lines.Add(scale.Line(l, line));
            else if (l.Surface is { } surface) plan.Surfaces.Add(scale.Surface(l, surface));
            else if (l.Light is { } light) { if (e.Light) plan.Lights.Add(scale.Light(l, light)); }
            else if (l.Particles is { } particles) plan.Layers.Add(scale.Particles(l, particles, timed: true));
        }
        if (!e.Light)
        {
            foreach (var v in plan.Volleys) v.LightRange = 0;
            foreach (var b in plan.Lines) b.LightRange = 0;
            foreach (var s in plan.Surfaces) s.LightRange = 0;
        }
        var windy = air ?? new SmokeAir(SmokeDrift.DefaultWindStrength, 1 / SmokeDrift.UncalibratedMetresPerUnit);
        double wind = SmokeDrift.WindMetresPerSecond(windy.WindStrength);
        EffectRecipe.InTheWind(plan.Layers.Concat(plan.Volleys.SelectMany(v => v.Trail.Concat(v.Feeds.Select(f => f.Layer)))), wind, scale.Wind);
        plan.Rise = Mathf.Max(0.1f, Reach(plan) / RiseShare);
        return plan;
    }

    public static LayerBar Bar(EffectLayerDef l, EffectLayerDef? carrier, double round)
    {
        float every = (float)Math.Max(round, 0.5), starts = (float)Math.Clamp(l.Starts, 0, every), lasts = (float)Math.Max(l.Lasts, 0), life = (float)(l.Particles?.Life ?? 0);
        LayerBar Clip(float from, float to, float tail) => new(Math.Min(from, every), Math.Min(to, every), Math.Min(Math.Max(tail, to), every));
        if (carrier != null)
        {
            float sets = (float)Math.Clamp(carrier.Starts, 0, every), flown = sets + (float)(carrier.Lasts > 0 ? carrier.Lasts : FlightDef.UsualSeconds);
            if (l.Line != null) return Clip(sets, flown, flown + (lasts > 0 ? lasts : 1));
            if (l.Surface != null && l.Shown is not (null or EffectLayerDef.AtHead or EffectLayerDef.Behind))
            {
                float comes = (l.Shown == EffectLayerDef.WhereItStarts ? sets : flown) + starts;
                return Clip(comes, comes + (lasts > 0 ? lasts : CarriedSeconds), 0);
            }
            if (l.Particles == null || l.Shown == EffectLayerDef.AtHead) return Clip(sets, flown, flown);
            if (l.Shown is null or EffectLayerDef.Behind) return Clip(sets, flown, flown + life);
            float from = (l.Shown == EffectLayerDef.WhereItStarts ? sets : flown) + (float)Math.Max(l.Starts, 0), to = from + Math.Max(lasts, LeastBurn);
            return Clip(from, to, to + life);
        }
        if (l.Flight != null) return Clip(starts, starts + (lasts > 0 ? lasts : (float)FlightDef.UsualSeconds), 0);
        if (!l.Timed) return new LayerBar(0, every, every);
        float ends = starts + (lasts > 0 ? Math.Min(lasts, every - starts) : every - starts);
        return Clip(starts, ends, ends + life);
    }

    const float RiseShare = 9;

    static float Reach(EffectPlan plan)
    {
        float top = 0;
        foreach (var l in plan.Layers) top = Mathf.Max(top, l.At.Y + l.Box.Y + (l.VMax + l.Lift * l.Life) * l.Life);
        foreach (var v in plan.Volleys) foreach (var s in v.Shots) top = Mathf.Max(top, Mathf.Max(s.From.Y, s.To.Y) + v.Arc);
        foreach (var b in plan.Lines) top = Mathf.Max(top, Mathf.Max(b.From.Y, b.To.Y));
        foreach (var s in plan.Surfaces) top = Mathf.Max(top, s.At.Y + s.Size.Y);
        return top;
    }

    sealed class Scale
    {
        readonly float _x, _z, _s, _amount, _height, _puff, _every, _phase;
        readonly Rgba _tint;
        readonly bool _ownPicture, _playing;
        public readonly float Wind;
        public readonly double Speed;

        public Scale(EffectDef e, float kx, float kz, Rgba tint, bool ownPicture, float phase, bool playing)
        {
            _x = Mathf.Clamp(kx, LeastScale, MostScale);
            _z = Mathf.Clamp(kz, LeastScale, MostScale);
            _s = Mathf.Sqrt(_x * _z);
            _amount = (float)Math.Clamp(e.Amount, 0.05, 6);
            _height = (float)Math.Clamp(e.Height, 0.1, 6);
            _puff = (float)Math.Clamp(e.Puff, 0.1, 6);
            _every = (float)Math.Clamp(Every(e), 0.5, 120);
            _phase = phase;
            _tint = tint;
            _ownPicture = ownPicture;
            _playing = playing;
            Wind = (float)Math.Clamp(e.Wind, 0, 5);
            Speed = Math.Clamp(e.Speed, 0.1, 5);
        }

        Vector3 Place(Vec3 v) => new((float)v.X * _x, (float)v.Y * _s * _height, (float)v.Z * _z);
        Vector3 Extent(Vec3 v) => new(Mathf.Abs((float)v.X) * _x, Mathf.Abs((float)v.Y) * _s * _height, Mathf.Abs((float)v.Z) * _z);
        float Long(double v) => (float)v * _s;

        Rgba Colour(string hex, bool tinted)
        {
            var c = Rgba.Hex(hex);
            return tinted ? new Rgba(c.R * _tint.R, c.G * _tint.G, c.B * _tint.B, c.A * _tint.A) : c with { A = c.A * _tint.A };
        }

        LayerSpan Span(EffectLayerDef l)
        {
            float starts = (float)Math.Clamp(l.Starts, 0, _every - LeastWindow);
            return new LayerSpan(starts, (float)Math.Clamp(l.Lasts, 0, _every), (float)Math.Clamp(l.FadeIn, 0, _every), (float)Math.Clamp(l.FadeOut, 0, _every), _every);
        }

        LayerLife Life(EffectLayerDef l) => new()
        {
            Span = Span(l), Phase = _phase * _every, Speed = (float)Speed, Turns = (float)l.Turns,
            Ramp = l.Colours is { Count: > 0 } colours ? Stops(colours, tinted: false, 1, plain: true) : null,
            Curve = l.Grows is { Count: > 0 } grows ? Keys(grows, 1) : null,
        };

        public EffectLayer Particles(EffectLayerDef l, ParticlesDef p, bool timed)
        {
            bool picture = p.Sprite == ParticlesDef.OwnPicture;
            bool burst = timed && l.Timed;
            var span = Span(l);
            float life = (float)Math.Clamp(p.Life, 0.05, 120);
            float lasts = burst ? Mathf.Min(life, _every) : life, turn = burst ? _every : life, share = lasts / turn;
            var dir = new Vector3((float)p.Dir.X, (float)p.Dir.Y, (float)p.Dir.Z);
            var layer = new EffectLayer
            {
                Sprite = picture ? "puff" : p.Sprite, Picture = picture && _ownPicture, Add = p.Add, Glow = p.Add || p.Lit,
                Amount = Math.Clamp((int)Math.Round(p.Amount * _amount), 1, MostParticles), Fixed = true,
                Life = turn, Explosive = burst ? Math.Clamp(1 - Mathf.Max(span.Length, LeastWindow) / _every, 0, 1) : 0,
                Box = Extent(p.Box), At = Place(p.At), Dir = dir.LengthSquared() > 0 ? Vector3.Normalize(dir) : Axis.Up,
                Spread = (float)Math.Clamp(p.Spread, 0, 180), Flat = p.Flat,
                VMin = Long(p.SpeedMin) * _height, VMax = Long(Math.Max(p.SpeedMin, p.SpeedMax)) * _height,
                Lift = Long(Math.Max(p.Gravity, 0)) * _height, Fall = Long(Math.Max(-p.Gravity, 0)) * _height, Damp = Long(Math.Max(p.Damp, 0)),
                SMin = Long(p.SizeMin) * _puff, SMax = Long(Math.Max(p.SizeMin, p.SizeMax)) * _puff,
                Curve = Keys(l.Grows is { Count: > 0 } grows ? grows : ParticlesDef.UsualGrows, share),
                Ramp = Stops(l.Colours is { Count: > 0 } colours ? colours : ParticlesDef.UsualColours, l.Tinted, share, plain: false),
                Spin = (float)l.Turns, Turb = (float)p.Turb, Drift = (float)p.Drift * Wind, Soft = p.Soft, Lying = p.Lying,
                Cross = p.StretchLength > 0 ? new Vector2(Long(Math.Max(p.StretchWidth, 0.001)) * _puff, Long(p.StretchLength) * _puff) : Vector2.Zero,
                Heat = p.Smoke switch { ParticlesDef.ColdSmoke => SmokeHeat.Cold, ParticlesDef.HotSmoke => SmokeHeat.Hot, _ => SmokeHeat.None }, Shape = p.Shape,
            };
            if (burst) layer.Start = Wrap01(_phase - span.Starts / _every) * _every;
            return layer;
        }

        static float Wrap01(float v) => v - Mathf.Floor(v);

        static (float x, float y)[] Keys(IReadOnlyList<EffectKey> grow, float share)
        {
            var keys = grow.OrderBy(k => k.At).Select(k => ((float)Math.Clamp(k.At, 0, 1) * share, (float)Math.Max(k.Size, 0))).ToList();
            if (keys[0].Item1 > 0) keys.Insert(0, (0, keys[0].Item2));
            if (keys[^1].Item1 < 1) keys.Add((1, keys[^1].Item2));
            return keys.ToArray();
        }

        (float at, Rgba c)[] Stops(IReadOnlyList<EffectStop> colours, bool tinted, float share, bool plain)
        {
            Rgba Read(string hex) => plain ? Rgba.Hex(hex) : Colour(hex, tinted);
            var stops = colours.OrderBy(k => k.At).Select(k => ((float)Math.Clamp(k.At, 0, 1) * share, Read(k.Colour))).ToList();
            if (stops[0].Item1 > 0) stops.Insert(0, (0, stops[0].Item2));
            if (share < 1) stops.Add((Mathf.Min(share + 0.001f, 1), stops[^1].Item2 with { A = 0 }));
            if (stops[^1].Item1 < 1) stops.Add((1, stops[^1].Item2));
            return stops.ToArray();
        }

        public VolleySpec Volley(EffectLayerDef l, FlightDef d, int layer)
        {
            var rng = new Random(EffectKinds.Seed(_phase) + layer * 7919);
            float Spread() => (float)rng.NextDouble() * 2 - 1;
            var volley = new VolleySpec
            {
                Every = _every, Speed = (float)Speed, Starts = (float)Math.Clamp(l.Starts, 0, _every), Arc = Long(d.Arc) * _height,
                Drop = (float)Math.Clamp(d.Drop, 0.2, 6), Ease = (float)Math.Clamp(d.Ease, 0.2, 6), Wobble = Long(d.Wobble),
            };
            int count = Math.Clamp((int)Math.Round(d.Count * _amount), 1, MostShots);
            float flight = (float)Math.Clamp(l.Lasts > 0 ? l.Lasts : FlightDef.UsualSeconds, 0.1, 60), varies = (float)Math.Clamp(d.Varies, 0, 0.9), stagger = (float)Math.Clamp(d.Stagger, 0, 1);
            Vector3 from = Place(d.From), fromBox = Extent(d.FromBox), to = Place(d.To), toBox = Extent(d.ToBox);
            for (int i = 0; i < count; i++)
            {
                var a = from + new Vector3(Spread() * fromBox.X, Spread() * fromBox.Y, Spread() * fromBox.Z);
                var b = to + new Vector3(Spread() * toBox.X, Spread() * toBox.Y, Spread() * toBox.Z);
                float starts = (float)rng.NextDouble() * stagger * Mathf.Max(_every - flight, 0);
                volley.Shots.Add(new VolleyShot(a, b, starts, flight * (1 + Spread() * varies), (float)rng.NextDouble() * Mathf.Tau));
            }
            foreach (var c in d.Layers.Take(MostCarried))
            {
                if (c.Hidden || c.OnPlay && !_playing) continue;
                if (c.Line is { } line) volley.Tails.Add(Tail(c, line));
                else if (c.Light is { } light) (volley.LightRange, volley.LightColor) = (Long(light.Range), Colour(light.Colour, c.Tinted));
                else if (c.Surface is { } surface) volley.Surfaces.Add(Carry(c, surface));
                else if (c.Particles is { } p) Carry(volley, c, p);
            }
            return volley;
        }

        void Carry(VolleySpec volley, EffectLayerDef c, ParticlesDef p)
        {
            string when = c.Shown ?? EffectLayerDef.Behind;
            if (when == EffectLayerDef.Behind) { volley.Trail.Add(Particles(c, p, timed: false)); return; }
            bool one = when == EffectLayerDef.AtHead || p.Amount <= 1 && p.SpeedMax <= 0 && p.SpeedMin <= 0;
            if (!one)
            {
                float delay = (float)Math.Clamp(c.Starts, 0, 60), seconds = Mathf.Max((float)Math.Clamp(c.Lasts, 0, 60), LeastBurn);
                var given = Particles(c, p, timed: false);
                if (seconds < given.Life) given.Amount = Math.Clamp((int)Math.Round(given.Amount * given.Life / seconds), 1, MostParticles);
                volley.Feeds.Add(new FeedSpec { When = when, Delay = delay, Seconds = seconds, Layer = given });
                return;
            }
            bool picture = p.Sprite == ParticlesDef.OwnPicture;
            volley.Riders.Add(new RiderSpec
            {
                When = when, Sprite = picture ? "puff" : p.Sprite, Picture = picture && _ownPicture, Add = p.Add, Size = Long(Math.Max(p.SizeMin, p.SizeMax)) * _puff,
                Seconds = (float)Math.Clamp(p.Life, 0.05, 120), Delay = when == EffectLayerDef.AtHead ? 0 : (float)Math.Clamp(c.Starts, 0, 60), At = Place(p.At),
                Ramp = Stops(c.Colours is { Count: > 0 } colours ? colours : new[] { new EffectStop(0, "#FFFFFF") }, c.Tinted, 1, plain: false),
                Curve = Keys(c.Grows is { Count: > 0 } grows ? grows : ParticlesDef.UsualGrows, 1),
            });
        }

        CarriedSurface Carry(EffectLayerDef c, SurfaceDef d)
        {
            string when = c.Shown is null or EffectLayerDef.Behind ? EffectLayerDef.WhereItLands : c.Shown;
            float seconds = (float)Math.Clamp(c.Lasts > 0 ? c.Lasts : CarriedSeconds, 0.05, 60);
            var spec = Surface(c, d);
            spec.Life.Span = new LayerSpan(0, seconds, (float)Math.Clamp(c.FadeIn, 0, seconds), (float)Math.Clamp(c.FadeOut, 0, seconds), seconds);
            spec.Life.Phase = 0;
            return new CarriedSurface { When = when, Delay = when == EffectLayerDef.AtHead ? 0 : (float)Math.Clamp(c.Starts, 0, 60), Seconds = seconds, Surface = spec };
        }

        (float at, Rgba c)[] Across(EffectLineDef d, bool tinted) =>
            Stops(d.Across.Count > 0 ? d.Across : new List<EffectStop> { new(0, "#FFFFFF"), new(1, "#FFFFFF00") }, tinted, 1, plain: false);

        TailSpec Tail(EffectLayerDef c, EffectLineDef d) => new()
        {
            Seconds = (float)Math.Clamp(c.Lasts > 0 ? c.Lasts : 1, 0.05, 120), Width = Long(d.Width) * _puff, Widens = (float)Math.Clamp(d.Widens, 0, 40), Across = Across(d, c.Tinted),
            Along = d.Along, Strength = (float)Math.Clamp(d.Strength, 0, 1), Run = (float)d.Run, Glow = (float)Math.Clamp(d.Glow, 0, 4), Body = (float)Math.Clamp(d.Body, 0, 1), Lit = d.Lit,
            PatternSize = Mathf.Max(Long(d.PatternSize), 0.01f), Wavy = Long(d.Wavy), Rise = Long(d.Rise) * _height, Drift = (float)d.Drift * Wind,
        };

        public LineSpec Line(EffectLayerDef l, EffectLineDef d)
        {
            var across = Across(d, l.Tinted);
            float seen = across.Sum(s => s.c.A);
            var mean = seen > 0 ? new Rgba(across.Sum(s => s.c.R * s.c.A) / seen, across.Sum(s => s.c.G * s.c.A) / seen, across.Sum(s => s.c.B * s.c.A) / seen) : Rgba.White;
            return new LineSpec
            {
                From = Place(d.From), To = Place(d.To), Width = Long(d.Width) * _puff, Widens = (float)Math.Clamp(d.Widens, -0.95, 40), Across = across, LightColor = mean,
                Along = d.Along, Strength = (float)Math.Clamp(d.Strength, 0, 1), Run = (float)d.Run, Flicker = (float)Math.Clamp(d.Flicker, 0, 1),
                Glow = (float)Math.Clamp(d.Glow, 0, 4), Body = (float)Math.Clamp(d.Body, 0, 1), Lit = d.Lit,
                SoftStart = (float)Math.Clamp(d.SoftStart, 0, 1), SoftEnd = (float)Math.Clamp(d.SoftEnd, 0, 1), LightRange = Long(d.Light), Life = Life(l),
                Path = d.Path, Bend = Long(d.Bend) * (d.Path == EffectLineDef.Bowed ? _height : 1), Bends = Math.Clamp(d.Bends, 1, MostBends), Strikes = (float)Math.Clamp(d.Strikes, 0, 60),
                PatternSize = Mathf.Max(Long(d.PatternSize), 0.01f),
            };
        }

        public SurfaceSpec Surface(EffectLayerDef l, SurfaceDef d) => new()
        {
            Shape = d.Shape, At = Place(d.At), Size = Extent(d.Size), Color = Colour(d.Colour, l.Tinted),
            Fill = (float)Math.Clamp(d.Fill, 0, 1), Rim = (float)Math.Clamp(d.Rim, 0, 4), RimWidth = (float)Math.Clamp(d.RimWidth, 0.02, 1), Fade = (float)Math.Clamp(d.Fade, 0, 1),
            Pattern = d.Pattern, Strength = d.Pattern == null ? 0 : (float)Math.Clamp(d.Strength, 0, 1),
            PatternSize = (float)Math.Clamp(d.PatternSize, 0.05, 20) * _s, PatternSpeed = (float)d.PatternSpeed,
            Glow = (float)Math.Clamp(d.Glow, 0, 4), LightRange = Long(d.Light), Life = Life(l), Facing = (float)d.Facing, Lean = (float)Math.Clamp(d.Lean, -180, 180),
        };

        public EffectLightSpec Light(EffectLayerDef l, GlowDef d) => new()
        {
            Color = Colour(d.Colour, l.Tinted) with { A = 1 }, Range = Mathf.Max(Long(d.Range), 0.1f), Attenuation = LightFade, Position = Place(d.At),
            Base = (float)Math.Clamp(d.Energy, 0, 16), Flicker = (float)Math.Clamp(d.Flicker, 0, 1), Life = Life(l), Phase = _phase * _every, Speed = (float)Speed,
        };
    }
}
