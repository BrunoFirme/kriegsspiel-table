namespace KTable.Core.Model;

public sealed class FormerBeam
{
    public Vec3 From { get; set; } = new(0, 0.2, 1);
    public Vec3 To { get; set; } = new(0, 0.2, -1);
    public double Width { get; set; } = 0.3;
    public double Core { get; set; } = 0.25;
    public string Colour { get; set; } = "#5A86FF";
    public string CoreColour { get; set; } = "#FFFFFF";
    public double Glow { get; set; } = 1;
    public double Body { get; set; } = 0.5;
    public double Flicker { get; set; }
    public double Haze { get; set; }
    public double Run { get; set; } = 1;
    public double FadeIn { get; set; }
    public double FadeOut { get; set; }
    public double Widen { get; set; }
    public double On { get; set; }
    public double Light { get; set; }
    public bool Tinted { get; set; }
}

public sealed class FormerShell
{
    public string Shape { get; set; } = SurfaceDef.Dome;
    public Vec3 At { get; set; }
    public Vec3 Size { get; set; } = new(2, 1, 2);
    public string Colour { get; set; } = "#4AA3FF";
    public double Fill { get; set; } = 0.1;
    public double Rim { get; set; } = 0.8;
    public double RimWidth { get; set; } = 0.4;
    public double Ripple { get; set; }
    public double RippleSize { get; set; } = 1;
    public double RippleSpeed { get; set; } = 1;
    public double Glow { get; set; }
    public double Flash { get; set; }
    public double Light { get; set; }
    public bool Tinted { get; set; }
}

public sealed class FormerTail
{
    public double Seconds { get; set; } = 1;
    public double Width { get; set; } = 0.1;
    public double Widens { get; set; }
    public string Colour { get; set; } = "#FFE9C0";
    public double Glow { get; set; } = 1;
    public bool Lit { get; set; }
    public double Wavy { get; set; }
    public double Ragged { get; set; }
    public double Rise { get; set; }
    public double Drift { get; set; }
}

public sealed class FormerShots
{
    public int Count { get; set; } = 12;
    public Vec3 From { get; set; } = new(0, 3, 0);
    public Vec3 FromBox { get; set; }
    public Vec3 To { get; set; }
    public Vec3 ToBox { get; set; } = new(1, 0, 1);
    public double Flight { get; set; } = 1.5;
    public double FlightVaries { get; set; }
    public double Arc { get; set; }
    public double Drop { get; set; } = 1;
    public double Ease { get; set; } = 1;
    public double Stagger { get; set; }
    public double Wobble { get; set; }
    public double HeadSize { get; set; } = 0.1;
    public string HeadColour { get; set; } = "#FFE0A8";
    public double HeadLight { get; set; }
    public double Flash { get; set; }
    public string FlashColour { get; set; } = "#FFF2D0";
    public double Burns { get; set; }
    public List<FormerTail> Tails { get; set; } = new();
    public List<ParticlesDef> Trail { get; set; } = new();
    public List<ParticlesDef> Landing { get; set; } = new();
}

internal sealed class FormerLayer
{
    public FormerBeam? Beam;
    public FormerShell? Shell;
    public FormerShots? Shots;
}

internal sealed class FormerParticles
{
    public double Burst, Offset;
    public bool Tinted;
    public double? Spin;
    public List<EffectKey>? Grow;
    public List<EffectStop>? Colours;

    public bool Any => Burst != 0 || Offset != 0 || Tinted || Spin != null || Grow != null || Colours != null;
}

internal static class FormerLayers
{
    const double UsualRound = 5, UsualSpin = 20, Attack = 0.04, Release = 0.12, LandingFlash = 0.28, LeastBurn = 0.12, PulseSeconds = 0.8, PulseDecay = 9, AtOnce = 0.01;
    static readonly double[] Across = { 0, 0.25, 0.5, 0.75, 1 };
    static readonly double[] Fading = { 0, 0.25, 0.5, 0.75, 1 };
    const double Apart = 0.02;

    static double Rounded(double v) => Math.Round(v, 4);

    public static void Upgrade(EffectDef e)
    {
        if (e.Layers == null) return;
        double round = e.Every > 0.05 ? e.Every : UsualRound;
        foreach (var l in e.Layers) Upgrade(l, round);
        var unread = new List<string>();
        LeaveOut(e.Layers, unread);
        foreach (var l in e.Layers)
            if (l.Flight is { } flight) LeaveOut(flight.Layers, unread);
        e.Unread = unread.Count > 0 ? unread[0] : null;
    }

    static void LeaveOut(List<EffectLayerDef> layers, List<string> unread)
    {
        unread.AddRange(layers.Where(l => l.Blank).Select(l => l.Name));
        layers.RemoveAll(l => l.Blank);
    }

    static void Upgrade(EffectLayerDef l, double round)
    {
        var was = l.Former;
        l.Former = new FormerLayer();
        if (l.Particles is { } p) Particles(l, p, round, timed: true);
        if (was.Beam is { } beam) Beam(l, beam);
        if (was.Shell is { } shell) Shell(l, shell);
        if (was.Shots is { } shots) Shots(l, shots, round);
        if (l.Light is { Former: { } mode } light)
        {
            light.Former = null;
            if (mode == "flicker") light.Flicker = 1;
            if (mode == "pulse") (l.Lasts, l.Colours) = (PulseSeconds, Fading.Select(t => new EffectStop(t, White(Math.Exp(-t * PulseSeconds * PulseDecay) * (1 - t * t * t)))).ToList());
        }
    }

    static void Particles(EffectLayerDef l, ParticlesDef p, double round, bool timed)
    {
        var was = p.Former;
        p.Former = new FormerParticles();
        if (!was.Any) return;
        l.Tinted |= was.Tinted;
        l.Turns = was.Spin ?? UsualSpin;
        if (was.Grow != null) l.Grows = was.Grow;
        if (was.Colours != null) l.Colours = was.Colours;
        if (!timed || was.Burst <= 0) return;
        l.Starts = Rounded(Math.Clamp(was.Offset, 0, 1) * round);
        l.Lasts = Rounded(Math.Max((1 - Math.Clamp(was.Burst, 0, 1)) * round, AtOnce));
    }

    static string Hex(double r, double g, double b, double a)
    {
        static int Byte(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return $"#{Byte(r):X2}{Byte(g):X2}{Byte(b):X2}{Byte(a):X2}";
    }

    static string White(double a) => Hex(1, 1, 1, a);

    static (double r, double g, double b, double a) Rgba(string hex)
    {
        string h = hex.TrimStart('#');
        if (h.Length is not (6 or 8) || !h.All(Uri.IsHexDigit)) return (1, 1, 1, 1);
        double At(int i) => Convert.ToInt32(h.Substring(i, 2), 16) / 255.0;
        return (At(0), At(2), At(4), h.Length == 8 ? At(6) : 1);
    }

    static double Smooth(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static void Beam(EffectLayerDef l, FormerBeam b)
    {
        var edge = Rgba(b.Colour);
        var core = Rgba(b.CoreColour);
        double heart = Math.Clamp(b.Core, 0.02, 1);
        var at = core.a > 0 ? Across.Concat(new[] { heart * 0.35, heart * 0.675, heart }).Where(x => x <= 1).Select(Rounded).Distinct().OrderBy(x => x) : Across.AsEnumerable();
        var stops = new List<EffectStop>();
        foreach (double x in at)
        {
            if (stops.Count > 0 && x < 1 && x - stops[^1].At < Apart) continue;
            double halo = Math.Pow(1 - Smooth(0, 1, x), 2) * edge.a, bright = (1 - Smooth(heart * 0.35, heart, x)) * core.a, sum = halo + bright;
            if (sum <= 0) { stops.Add(new EffectStop(x, Hex(edge.r, edge.g, edge.b, 0))); continue; }
            stops.Add(new EffectStop(x, Hex((edge.r * halo + core.r * bright) / sum, (edge.g * halo + core.g * bright) / sum, (edge.b * halo + core.b * bright) / sum, sum)));
        }
        l.Line = new EffectLineDef
        {
            From = b.From, To = b.To, Width = b.Width, Widens = b.Widen, Across = stops, Along = b.Haze > 0 ? EffectLineDef.Streaks : null, Strength = b.Haze, Run = b.Run,
            Flicker = b.Flicker, Glow = b.Glow, Body = b.Body, Lit = true, SoftStart = b.FadeIn, SoftEnd = b.FadeOut, Light = b.Light,
        };
        l.Tinted |= b.Tinted;
        if (b.On > 0) (l.Lasts, l.FadeIn, l.FadeOut) = (b.On, Attack, Release);
    }

    static void Shell(EffectLayerDef l, FormerShell s)
    {
        l.Surface = new SurfaceDef
        {
            Shape = s.Shape, At = s.At, Size = s.Size, Colour = s.Colour, Fill = s.Fill, Rim = s.Rim, RimWidth = s.RimWidth,
            Pattern = s.Ripple > 0 ? SurfaceDef.Threads : null, Strength = s.Ripple, PatternSize = s.RippleSize, PatternSpeed = s.RippleSpeed, Glow = s.Glow, Light = s.Light,
        };
        l.Tinted |= s.Tinted;
        if (s.Flash > 0) (l.Lasts, l.Colours) = (s.Flash, Fading.Select(t => new EffectStop(t, White((1 - t) * (1 - t)))).ToList());
    }

    static void Shots(EffectLayerDef l, FormerShots s, double round)
    {
        var flight = new FlightDef
        {
            Count = s.Count, From = s.From, FromBox = s.FromBox, To = s.To, ToBox = s.ToBox, Varies = s.FlightVaries, Arc = s.Arc, Drop = s.Drop, Ease = s.Ease, Stagger = s.Stagger, Wobble = s.Wobble,
        };
        l.Flight = flight;
        l.Lasts = s.Flight;
        if (s.HeadSize > 0)
            flight.Layers.Add(new EffectLayerDef
            {
                Name = "Head", Shown = EffectLayerDef.AtHead, Colours = new() { new(0, s.HeadColour) },
                Particles = new ParticlesDef { Sprite = "spark", Add = true, Amount = 1, Life = 1, Spread = 0, SizeMin = s.HeadSize, SizeMax = s.HeadSize, Soft = false },
            });
        int n = 0;
        foreach (var t in s.Tails)
        {
            var c = Rgba(t.Colour);
            flight.Layers.Add(new EffectLayerDef
            {
                Name = "Tail " + ++n, Shown = EffectLayerDef.Behind, Lasts = t.Seconds,
                Line = new EffectLineDef
                {
                    Width = t.Width, Widens = t.Widens, Glow = Math.Clamp(t.Glow, 0, 1), Body = 1 - Math.Clamp(t.Glow, 0, 1), Lit = t.Lit, Wavy = t.Wavy, Rise = t.Rise, Drift = t.Drift,
                    Along = t.Ragged > 0 ? EffectLineDef.Torn : null, Strength = t.Ragged, Run = 0,
                    Across = new() { new(0, t.Colour), new(0.15, t.Colour), new(0.575, Hex(c.r, c.g, c.b, c.a * 0.5)), new(1, Hex(c.r, c.g, c.b, 0)) },
                },
            });
        }
        n = 0;
        foreach (var p in s.Trail) flight.Layers.Add(Carried("Trail " + ++n, EffectLayerDef.Behind, p, round, 0));
        if (s.Flash > 0)
        {
            var c = Rgba(s.FlashColour);
            flight.Layers.Add(new EffectLayerDef
            {
                Name = "Flash", Shown = EffectLayerDef.WhereItLands,
                Colours = new() { new(0, s.FlashColour), new(0.5, Hex(c.r, c.g, c.b, c.a * 0.25)), new(1, Hex(c.r, c.g, c.b, 0)) }, Grows = new() { new(0, 1), new(1, 0.55) },
                Particles = new ParticlesDef
                {
                    Sprite = "flash", Add = true, Amount = 1, Life = LandingFlash, At = new Vec3(0, s.Flash * 0.25, 0), Spread = 0, SizeMin = s.Flash, SizeMax = s.Flash, Soft = false,
                },
            });
        }
        n = 0;
        double burns = Math.Max(s.Burns, LeastBurn);
        foreach (var p in s.Landing)
        {
            if (burns < p.Life) p.Amount = Math.Max(1, (int)Math.Round(p.Amount * burns / p.Life));
            flight.Layers.Add(Carried("Landing " + ++n, EffectLayerDef.WhereItLands, p, round, burns));
        }
        if (s.HeadLight > 0)
            flight.Layers.Add(new EffectLayerDef { Name = "Light", Light = new GlowDef { At = default, Colour = s.HeadColour, Range = s.HeadLight, Energy = 1 } });
    }

    static EffectLayerDef Carried(string name, string shown, ParticlesDef p, double round, double lasts)
    {
        var l = new EffectLayerDef { Name = name, Shown = shown, Lasts = lasts, Particles = p, Turns = UsualSpin };
        Particles(l, p, round, timed: false);
        return l;
    }
}
