using System.Numerics;
using KTable.Client.Geometry;
using KTable.Core.Model;

namespace KTable.Client.Effects;

public readonly record struct VolleyShot(Vector3 From, Vector3 To, float Starts, float Flight, float Wobble);

public sealed class TailSpec
{
    public float Seconds, Width, Widens, Glow, Wavy, Ragged, Rise, Drift;
    public bool Lit;
    public Rgba Color;
}

public sealed class VolleySpec
{
    public readonly List<VolleyShot> Shots = new();
    public readonly List<TailSpec> Tails = new();
    public readonly List<EffectLayer> Trail = new();
    public readonly List<EffectLayer> Landing = new();
    public float Every = 5, Speed = 1, Arc, Drop = 1, Ease = 1, Wobble;
    public float HeadSize, Flash, Burns, LightRange;
    public Rgba HeadColor, FlashColor;
}

public sealed class BeamSpec
{
    public Vector3 From, To;
    public float Width, Core, Glow, Body, Flicker, Haze, Run, FadeIn, FadeOut, Widen;
    public float On, Every = 5, Phase, Speed = 1, LightRange;
    public Rgba Color, CoreColor;
}

public sealed class ShellSpec
{
    public string Shape = ShellDef.Dome;
    public Vector3 At, Size;
    public float Fill, Rim, RimWidth, Ripple, RippleSize, RippleSpeed, Glow;
    public float Flash, Every = 5, Phase, Speed = 1, LightRange;
    public Rgba Color;
}

public static class LayeredEffect
{
    public const double DefaultEvery = 5;
    public const int MostShots = 240, MostParticles = 900, MostLayers = 24;
    const float LeastScale = 0.05f, MostScale = 40f;
    const float LightFade = 1.3f;

    public static double Every(EffectDef e) => e.Every > 0.05 ? e.Every : DefaultEvery;

    public static bool Fires(EffectDef e) => e.Layers is { } layers && layers.Any(l => !l.Hidden &&
        (l.Shots != null || l.Particles is { Burst: > 0 } || l.Beam is { On: > 0 } || l.Shell is { Flash: > 0 } || l.Light is { Mode: GlowDef.Pulses }));

    public static bool Tinted(EffectDef e) => e.Layers is { } layers && layers.Any(l =>
        l.Particles is { Tinted: true } || l.Beam is { Tinted: true } || l.Shell is { Tinted: true } || l.Shots is { } s && s.Trail.Concat(s.Landing).Any(p => p.Tinted));

    public static bool Smokes(EffectDef e) => e.Layers is { } layers && layers.Any(l =>
        l.Particles is { Smoke: not null } || l.Shots is { } s && s.Trail.Concat(s.Landing).Any(p => p.Smoke != null));

    public static bool Lights(EffectDef e) => e.Layers is { } layers && layers.Any(l => l.Light != null || l.Beam is { Light: > 0 } || l.Shell is { Light: > 0 } || l.Shots is { HeadLight: > 0 });

    public static string? Problem(IReadOnlyList<EffectLayerDef> layers)
    {
        if (layers.Count > MostLayers) return $"An effect has at most {MostLayers} layers.";
        foreach (var l in layers)
        {
            string name = l.Name.Length > 0 ? l.Name : l.Type;
            int kinds = new object?[] { l.Particles, l.Shots, l.Beam, l.Shell, l.Light }.Count(k => k != null);
            if (kinds != 1) return $"{name}: a layer is one of particles, shots, beam, shell or light.";
            var particles = l.Particles != null ? new[] { l.Particles } : l.Shots is { } s ? s.Trail.Concat(s.Landing) : Enumerable.Empty<ParticlesDef>();
            foreach (var p in particles)
            {
                if (!ParticlesDef.Sprites.Contains(p.Sprite)) return $"{name}: sprite is one of {string.Join(", ", ParticlesDef.Sprites)}.";
                if (p.Smoke is not (null or ParticlesDef.ColdSmoke or ParticlesDef.HotSmoke)) return $"{name}: smoke is {ParticlesDef.ColdSmoke} or {ParticlesDef.HotSmoke}.";
            }
            if (l.Shell is { } shell && !ShellDef.Shapes.Contains(shell.Shape)) return $"{name}: shape is one of {string.Join(", ", ShellDef.Shapes)}.";
            if (l.Light is { } light && !GlowDef.Modes.Contains(light.Mode)) return $"{name}: mode is one of {string.Join(", ", GlowDef.Modes)}.";
        }
        return null;
    }

    public static EffectPlan Plan(EffectDef e, IReadOnlyList<EffectLayerDef> stored, float w, float h, float phase, Rgba color, bool ownPicture, SmokeAir? air, bool playing)
    {
        var made = e.MadeAt is { W: > 0, H: > 0 } at ? at : new Size2(Math.Max(w, 0.01f), Math.Max(h, 0.01f));
        var scale = new Scale(e, Mathf.Max(w, 0.01f) / (float)made.W, Mathf.Max(h, 0.01f) / (float)made.H, color, ownPicture, playing ? 0 : phase);
        var plan = new EffectPlan { Span = Mathf.Max(w, h) / 2, TrailSpan = Mathf.Max(w, h), Speed = scale.Speed };
        int n = 0;
        foreach (var l in stored.Take(MostLayers))
        {
            n++;
            if (l.Hidden || l.OnPlay && !playing) continue;
            if (l.Shots is { } shots) plan.Volleys.Add(scale.Volley(shots, n));
            else if (l.Beam is { } beam) plan.Beams.Add(scale.Beam(beam));
            else if (l.Shell is { } shell) plan.Shells.Add(scale.Shell(shell));
            else if (l.Light is { } light) { if (e.Light) plan.Lights.Add(scale.Light(light)); }
            else if (l.Particles is { } particles) plan.Layers.Add(scale.Particles(particles, timed: true));
        }
        if (!e.Light)
        {
            foreach (var v in plan.Volleys) v.LightRange = 0;
            foreach (var b in plan.Beams) b.LightRange = 0;
            foreach (var s in plan.Shells) s.LightRange = 0;
        }
        var windy = air ?? new SmokeAir(SmokeDrift.DefaultWindStrength, 1 / SmokeDrift.UncalibratedMetresPerUnit);
        double wind = SmokeDrift.WindMetresPerSecond(windy.WindStrength);
        EffectRecipe.InTheWind(plan.Layers.Concat(plan.Volleys.SelectMany(v => v.Trail.Concat(v.Landing))), wind, scale.Wind);
        plan.Rise = Mathf.Max(0.1f, Reach(plan) / RiseShare);
        return plan;
    }

    const float RiseShare = 9;

    static float Reach(EffectPlan plan)
    {
        float top = 0;
        foreach (var l in plan.Layers) top = Mathf.Max(top, l.At.Y + l.Box.Y + (l.VMax + l.Lift * l.Life) * l.Life);
        foreach (var v in plan.Volleys) foreach (var s in v.Shots) top = Mathf.Max(top, Mathf.Max(s.From.Y, s.To.Y) + v.Arc);
        foreach (var b in plan.Beams) top = Mathf.Max(top, Mathf.Max(b.From.Y, b.To.Y));
        foreach (var s in plan.Shells) top = Mathf.Max(top, s.At.Y + s.Size.Y);
        return top;
    }

    sealed class Scale
    {
        readonly float _x, _z, _s, _amount, _height, _puff, _every, _phase;
        readonly Rgba _tint;
        readonly bool _ownPicture;
        public readonly float Wind;
        public readonly double Speed;

        public Scale(EffectDef e, float kx, float kz, Rgba tint, bool ownPicture, float phase)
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

        public EffectLayer Particles(ParticlesDef p, bool timed)
        {
            bool picture = p.Sprite == ParticlesDef.OwnPicture;
            bool burst = timed && p.Burst > 0;
            float life = (float)Math.Clamp(p.Life, 0.05, 120);
            float lasts = burst ? Mathf.Min(life, _every) : life, turn = burst ? _every : life, share = lasts / turn;
            var dir = new Vector3((float)p.Dir.X, (float)p.Dir.Y, (float)p.Dir.Z);
            var layer = new EffectLayer
            {
                Sprite = picture ? "puff" : p.Sprite, Picture = picture && _ownPicture, Add = p.Add, Glow = p.Add || p.Lit,
                Amount = Math.Clamp((int)Math.Round(p.Amount * _amount), 1, MostParticles), Fixed = true,
                Life = turn, Explosive = (float)Math.Clamp(p.Burst, 0, 1),
                Box = Extent(p.Box), At = Place(p.At), Dir = dir.LengthSquared() > 0 ? Vector3.Normalize(dir) : Axis.Up,
                Spread = (float)Math.Clamp(p.Spread, 0, 180), Flat = p.Flat,
                VMin = Long(p.SpeedMin) * _height, VMax = Long(Math.Max(p.SpeedMin, p.SpeedMax)) * _height,
                Lift = Long(Math.Max(p.Gravity, 0)) * _height, Fall = Long(Math.Max(-p.Gravity, 0)) * _height, Damp = Long(Math.Max(p.Damp, 0)),
                SMin = Long(p.SizeMin) * _puff, SMax = Long(Math.Max(p.SizeMin, p.SizeMax)) * _puff,
                Curve = Keys(p.Grow, share), Ramp = Stops(p.Colours, p.Tinted, share),
                Spin = (float)p.Spin, Turb = (float)p.Turb, Drift = (float)p.Drift * Wind, Soft = p.Soft, Lying = p.Lying,
                Cross = p.StretchLength > 0 ? new Vector2(Long(Math.Max(p.StretchWidth, 0.001)) * _puff, Long(p.StretchLength) * _puff) : Vector2.Zero,
                Heat = p.Smoke switch { ParticlesDef.ColdSmoke => SmokeHeat.Cold, ParticlesDef.HotSmoke => SmokeHeat.Hot, _ => SmokeHeat.None },
            };
            if (burst) layer.Start = Wrap01(_phase - (float)p.Offset) * _every;
            return layer;
        }

        static float Wrap01(float v) => v - Mathf.Floor(v);

        static (float x, float y)[] Keys(List<EffectKey> grow, float share)
        {
            var keys = grow.Count > 0 ? grow.OrderBy(k => k.At).Select(k => ((float)Math.Clamp(k.At, 0, 1) * share, (float)Math.Max(k.Size, 0))).ToList() : new List<(float, float)> { (0, 1) };
            if (keys[0].Item1 > 0) keys.Insert(0, (0, keys[0].Item2));
            if (keys[^1].Item1 < 1) keys.Add((1, keys[^1].Item2));
            return keys.ToArray();
        }

        (float at, Rgba c)[] Stops(List<EffectStop> colours, bool tinted, float share)
        {
            var stops = colours.Count > 0
                ? colours.OrderBy(k => k.At).Select(k => ((float)Math.Clamp(k.At, 0, 1) * share, Colour(k.Colour, tinted))).ToList()
                : new List<(float, Rgba)> { (0, Colour("#FFFFFF", tinted)) };
            if (stops[0].Item1 > 0) stops.Insert(0, (0, stops[0].Item2));
            if (share < 1) stops.Add((Mathf.Min(share + 0.001f, 1), stops[^1].Item2 with { A = 0 }));
            if (stops[^1].Item1 < 1) stops.Add((1, stops[^1].Item2));
            return stops.ToArray();
        }

        public VolleySpec Volley(ShotsDef d, int layer)
        {
            var rng = new Random(EffectKinds.Seed(_phase) + layer * 7919);
            float Spread() => (float)rng.NextDouble() * 2 - 1;
            var volley = new VolleySpec
            {
                Every = _every, Speed = (float)Speed, Arc = Long(d.Arc) * _height, Drop = (float)Math.Clamp(d.Drop, 0.2, 6), Ease = (float)Math.Clamp(d.Ease, 0.2, 6),
                Wobble = Long(d.Wobble), HeadSize = Long(d.HeadSize) * _puff, HeadColor = Colour(d.HeadColour, false),
                Flash = Long(d.Flash) * _puff, FlashColor = Colour(d.FlashColour, false), Burns = (float)Math.Clamp(d.Burns, 0, 60), LightRange = Long(d.HeadLight),
            };
            int count = Math.Clamp((int)Math.Round(d.Count * _amount), 1, MostShots);
            float flight = (float)Math.Clamp(d.Flight, 0.1, 60), varies = (float)Math.Clamp(d.FlightVaries, 0, 0.9), stagger = (float)Math.Clamp(d.Stagger, 0, 1);
            Vector3 from = Place(d.From), fromBox = Extent(d.FromBox), to = Place(d.To), toBox = Extent(d.ToBox);
            for (int i = 0; i < count; i++)
            {
                var a = from + new Vector3(Spread() * fromBox.X, Spread() * fromBox.Y, Spread() * fromBox.Z);
                var b = to + new Vector3(Spread() * toBox.X, Spread() * toBox.Y, Spread() * toBox.Z);
                float starts = (float)rng.NextDouble() * stagger * Mathf.Max(_every - flight, 0);
                volley.Shots.Add(new VolleyShot(a, b, starts, flight * (1 + Spread() * varies), (float)rng.NextDouble() * Mathf.Tau));
            }
            foreach (var t in d.Tails)
                volley.Tails.Add(new TailSpec
                {
                    Seconds = (float)Math.Clamp(t.Seconds, 0.05, 120), Width = Long(t.Width) * _puff, Widens = (float)Math.Clamp(t.Widens, 0, 40), Color = Colour(t.Colour, false),
                    Glow = (float)Math.Clamp(t.Glow, 0, 1), Lit = t.Lit, Wavy = Long(t.Wavy), Ragged = (float)Math.Clamp(t.Ragged, 0, 1), Rise = Long(t.Rise) * _height, Drift = (float)t.Drift * Wind,
                });
            foreach (var t in d.Trail) volley.Trail.Add(Particles(t, timed: false));
            foreach (var t in d.Landing) volley.Landing.Add(Particles(t, timed: false));
            return volley;
        }

        public BeamSpec Beam(BeamDef d) => new()
        {
            From = Place(d.From), To = Place(d.To), Width = Long(d.Width) * _puff, Core = (float)Math.Clamp(d.Core, 0.02, 1),
            Color = Colour(d.Colour, d.Tinted), CoreColor = Colour(d.CoreColour, false), Glow = (float)Math.Clamp(d.Glow, 0, 4), Body = (float)Math.Clamp(d.Body, 0, 1),
            Flicker = (float)Math.Clamp(d.Flicker, 0, 1), Haze = (float)Math.Clamp(d.Haze, 0, 1), Run = (float)d.Run,
            FadeIn = (float)Math.Clamp(d.FadeIn, 0, 1), FadeOut = (float)Math.Clamp(d.FadeOut, 0, 1), Widen = (float)Math.Clamp(d.Widen, -0.95, 8),
            On = (float)Math.Clamp(d.On, 0, _every), Every = _every, Phase = _phase * _every, Speed = (float)Speed, LightRange = Long(d.Light),
        };

        public ShellSpec Shell(ShellDef d) => new()
        {
            Shape = d.Shape, At = Place(d.At), Size = Extent(d.Size), Color = Colour(d.Colour, d.Tinted),
            Fill = (float)Math.Clamp(d.Fill, 0, 1), Rim = (float)Math.Clamp(d.Rim, 0, 4), RimWidth = (float)Math.Clamp(d.RimWidth, 0.02, 1),
            Ripple = (float)Math.Clamp(d.Ripple, 0, 1), RippleSize = (float)Math.Clamp(d.RippleSize, 0.05, 20) * _s, RippleSpeed = (float)d.RippleSpeed,
            Glow = (float)Math.Clamp(d.Glow, 0, 4), Flash = (float)Math.Clamp(d.Flash, 0, _every), Every = _every, Phase = _phase * _every, Speed = (float)Speed, LightRange = Long(d.Light),
        };

        public EffectLightSpec Light(GlowDef d) => new()
        {
            Color = Colour(d.Colour, false) with { A = 1 }, Range = Mathf.Max(Long(d.Range), 0.1f), Attenuation = LightFade, Position = Place(d.At),
            Base = (float)Math.Clamp(d.Energy, 0, 16), Mode = d.Mode switch { GlowDef.Flickers => 1, GlowDef.Pulses => 2, _ => 0 },
            Every = _every, Phase = _phase * _every, Speed = (float)Speed,
        };
    }
}
