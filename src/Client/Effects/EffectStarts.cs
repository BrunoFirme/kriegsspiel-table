using KTable.Core.Model;

namespace KTable.Client.Effects;

public sealed record EffectStart(string Id, string Type, string Name, Func<EffectLayerDef> Make);

public static class EffectStarts
{
    public const double MadeFor = 4;
    const string P = EffectLayerDef.ParticlesType, L = EffectLayerDef.LineType, S = EffectLayerDef.SurfaceType, G = EffectLayerDef.LightType, F = EffectLayerDef.FlightType;
    const string Cream = "#FFF0C8";

    static List<EffectStop> Stops(params (double At, string Colour)[] stops) => stops.Select(s => new EffectStop(s.At, s.Colour)).ToList();
    static List<EffectKey> Keys(params (double At, double Size)[] keys) => keys.Select(k => new EffectKey(k.At, k.Size)).ToList();

    public static readonly EffectStart[] All =
    {
        new("smoke", P, "Smoke", () => new EffectLayerDef
        {
            Name = "Smoke", Turns = 12, Grows = Keys((0, 0.5), (1, 2.2)), Colours = Stops((0, "#D8D2C600"), (0.1, "#D8D2C6A0"), (0.6, "#BDB7AC60"), (1, "#B0AAA000")),
            Particles = new ParticlesDef
            {
                Sprite = "puff", Amount = 14, Life = 6, At = new Vec3(0, 0.2, 0), Box = new Vec3(0.4, 0, 0.4), SpeedMin = 0.3, SpeedMax = 0.6, Gravity = 0.05,
                SizeMin = 0.9, SizeMax = 1.4, Drift = 0.6, Smoke = ParticlesDef.HotSmoke,
            },
        }),
        new("fire", P, "Fire", () => new EffectLayerDef
        {
            Name = "Fire", Turns = 20, Grows = Keys((0, 0.6), (0.3, 1), (1, 0.4)), Colours = Stops((0, "#FFF4C0FF"), (0.3, "#FFB040E0"), (0.7, "#FF5A18A0"), (1, "#C0300000")),
            Particles = new ParticlesDef
            {
                Sprite = "flame", Add = true, Amount = 18, Life = 0.9, Box = new Vec3(0.5, 0, 0.5), SpeedMin = 0.5, SpeedMax = 1.1, Gravity = 0.6, SizeMin = 0.7, SizeMax = 1.1, Soft = false,
            },
        }),
        new("sparks", P, "Sparks", () => new EffectLayerDef
        {
            Name = "Sparks", Colours = Stops((0, "#FFF2C8FF"), (0.6, "#FFB050C0"), (1, "#C0400000")),
            Particles = new ParticlesDef
            {
                Sprite = "spark", Add = true, Amount = 20, Life = 1.4, Box = new Vec3(0.3, 0, 0.3), Spread = 35, SpeedMin = 1.2, SpeedMax = 2.6, Gravity = -2.2, SizeMin = 0.06, SizeMax = 0.1, Soft = false,
            },
        }),
        new("flash", P, "Flash", () => new EffectLayerDef
        {
            Name = "Flash", Lasts = 0.05, Grows = Keys((0, 0.4), (0.2, 1), (1, 1.3)), Colours = Stops((0, "#FFFFF0FF"), (0.3, "#FFD890C0"), (1, "#FF902000")),
            Particles = new ParticlesDef { Sprite = "flash", Add = true, Amount = 3, Life = 0.4, At = new Vec3(0, 0.6, 0), Spread = 0, SizeMin = 2, SizeMax = 2.8, Soft = false },
        }),
        new("dust", P, "Dust", () => new EffectLayerDef
        {
            Name = "Dust", Turns = 10, Grows = Keys((0, 0.5), (1, 1.8)), Colours = Stops((0, "#C8B48A00"), (0.15, "#C8B48A90"), (1, "#C8B48A00")),
            Particles = new ParticlesDef
            {
                Sprite = "dust", Amount = 16, Life = 4, Box = new Vec3(1.4, 0, 1.4), Spread = 60, SpeedMin = 0.15, SpeedMax = 0.4, Gravity = 0.02, Damp = 0.3, SizeMin = 1, SizeMax = 1.6, Drift = 1,
            },
        }),
        new("mist", P, "Mist", () => new EffectLayerDef
        {
            Name = "Mist", Turns = 6, Colours = Stops((0, "#E4E8EA00"), (0.2, "#E4E8EA70"), (1, "#E4E8EA00")),
            Particles = new ParticlesDef
            {
                Sprite = "mist", Amount = 12, Life = 8, At = new Vec3(0, 0.2, 0), Box = new Vec3(1.8, 0, 1.8), Spread = 80, Flat = true, SpeedMin = 0.05, SpeedMax = 0.15,
                SizeMin = 2.4, SizeMax = 3.4, Drift = 0.5,
            },
        }),
        new("embers", P, "Embers", () => new EffectLayerDef
        {
            Name = "Embers", Colours = Stops((0, "#FFC060FF"), (0.7, "#FF7A2AA0"), (1, "#C0300000")),
            Particles = new ParticlesDef
            {
                Sprite = "spark", Add = true, Amount = 14, Life = 3, Box = new Vec3(0.6, 0, 0.6), Spread = 25, SpeedMin = 0.3, SpeedMax = 0.7, Gravity = 0.15, SizeMin = 0.05, SizeMax = 0.08,
                Turb = 1.2, Drift = 0.6, Soft = false,
            },
        }),
        new("blank", P, "Blank", () => new EffectLayerDef
        {
            Name = "Particles", Turns = 20,
            Particles = new ParticlesDef { Box = new Vec3(2, 0, 2), SpeedMax = 0.8, SizeMin = 0.6, SizeMax = 1.2 },
        }),
        new("beam", L, "Beam", () => new EffectLayerDef
        {
            Name = "Beam", Tinted = true,
            Line = new EffectLineDef
            {
                From = new Vec3(0, 0.3, 2), To = new Vec3(0, 0.3, -2), Width = 0.5, Across = Stops((0, "#FFFFFF"), (0.25, "#9DB4FF"), (0.6, "#4C6EFF90"), (1, "#3D62FF00")),
                Along = EffectLineDef.Streaks, Strength = 0.4, Flicker = 0.08, Glow = 1, Body = 0.6, SoftStart = 0.03, SoftEnd = 0.05, Light = 3,
            },
        }),
        new("trail", L, "Smoke trail", () => new EffectLayerDef
        {
            Name = "Smoke trail",
            Line = new EffectLineDef
            {
                From = new Vec3(0, 0.4, 2), To = new Vec3(0, 0.4, -2), Width = 0.7, Widens = 1.5, Across = Stops((0, "#E8E2D8C0"), (0.5, "#D8D2C880"), (1, "#D0CAC000")),
                Along = EffectLineDef.Torn, Strength = 0.5, Run = 0.3, Glow = 0, Body = 1, Lit = false, SoftStart = 0.1, SoftEnd = 0.3,
            },
        }),
        new("lightning", L, "Lightning", () => new EffectLayerDef
        {
            Name = "Lightning", Lasts = 0.3, FadeOut = 0.1,
            Line = new EffectLineDef
            {
                From = new Vec3(0.4, 6, 0.2), To = new Vec3(0, 0, 0), Path = EffectLineDef.Jagged, Bend = 0.5, Bends = 9, Strikes = 14, Width = 0.35,
                Across = Stops((0, "#FFFFFF"), (0.2, "#E6DCFF"), (0.6, "#A996FF90"), (1, "#8C78FF00")), Flicker = 0.5, Glow = 1.6, Body = 0.7, Light = 8,
            },
        }),
        new("tracer", L, "Tracer", () => new EffectLayerDef
        {
            Name = "Tracer",
            Line = new EffectLineDef
            {
                From = new Vec3(0, 0.4, 2), To = new Vec3(0, 0.6, -2), Width = 0.12, Across = Stops((0, "#FFF3E0"), (0.4, "#FFB070"), (1, "#FF5A3A00")),
                Along = EffectLineDef.Dashes, Strength = 1, PatternSize = 0.9, Run = 6, Glow = 1.4, Body = 0.5,
            },
        }),
        new("dome", S, "Dome", () => new EffectLayerDef
        {
            Name = "Dome", Tinted = true,
            Surface = new SurfaceDef
            {
                Shape = SurfaceDef.Dome, Size = new Vec3(4, 1.6, 4), Colour = "#3D8BFF", Fill = 0.05, Rim = 0.6, RimWidth = 0.45, Pattern = SurfaceDef.Threads, Strength = 0.7, PatternSize = 0.6, Glow = 0.4,
            },
        }),
        new("ball", S, "Ball", () => new EffectLayerDef
        {
            Name = "Ball", Tinted = true,
            Surface = new SurfaceDef { Shape = SurfaceDef.Ball, At = new Vec3(0, 0.2, 0), Size = new Vec3(2.4, 2.4, 2.4), Colour = "#3D8BFF", Fill = 0.08, Rim = 0.7, RimWidth = 0.4, Glow = 0.4 },
        }),
        new("box", S, "Box", () => new EffectLayerDef
        {
            Name = "Box", Tinted = true,
            Surface = new SurfaceDef { Shape = SurfaceDef.Block, Size = new Vec3(4, 1.5, 4), Colour = "#3D8BFF", Fill = 0.08, Rim = 0.5, RimWidth = 0.4, Glow = 0.3 },
        }),
        new("ring", S, "Ring", () => new EffectLayerDef
        {
            Name = "Ring", Lasts = 1.2, Grows = Keys((0, 0.1), (1, 1)), Colours = Stops((0, "#FFFFFF"), (0.6, "#FFFFFFA0"), (1, "#FFFFFF00")),
            Surface = new SurfaceDef { Shape = SurfaceDef.Disc, Size = new Vec3(4, 0, 4), Colour = "#FFE2B0", Fill = 0.04, Rim = 1.4, RimWidth = 0.12, Glow = 0.6 },
        }),
        new("disc", S, "Disc", () => new EffectLayerDef
        {
            Name = "Disc", Turns = 12, Tinted = true,
            Surface = new SurfaceDef
            {
                Shape = SurfaceDef.Disc, Size = new Vec3(4, 0, 4), Colour = "#9FE0FF", Fill = 0.3, Rim = 0.8, RimWidth = 0.3, Pattern = SurfaceDef.Cells, Strength = 0.6, PatternSize = 0.7, Glow = 0.5,
            },
        }),
        new("column", S, "Column", () => new EffectLayerDef
        {
            Name = "Column", Tinted = true,
            Surface = new SurfaceDef
            {
                Shape = SurfaceDef.Column, Size = new Vec3(1.2, 5, 1.2), Colour = "#9FE0FF", Fill = 0.12, Rim = 0.6, RimWidth = 0.5, Pattern = SurfaceDef.Bands, Strength = 0.7, PatternSize = 0.5, Glow = 0.6,
                Fade = 0.6, Light = 4,
            },
        }),
        new("cone", S, "Cone", () => new EffectLayerDef
        {
            Name = "Cone", Turns = 20,
            Surface = new SurfaceDef { Shape = SurfaceDef.Cone, Size = new Vec3(2.2, 6, 2.2), Lean = 25, Colour = "#FFF7D8", Fill = 0.5, Rim = 0.05, RimWidth = 0.6, Fade = 1, Glow = 0.5 },
        }),
        new("wall", S, "Wall", () => new EffectLayerDef
        {
            Name = "Wall", Tinted = true,
            Surface = new SurfaceDef
            {
                Shape = SurfaceDef.Wall, Size = new Vec3(4, 1.6, 0), Colour = "#3D8BFF", Fill = 0.12, Rim = 0.7, RimWidth = 0.25, Pattern = SurfaceDef.Cells, Strength = 0.6, PatternSize = 0.5, Glow = 0.4,
            },
        }),
        new("lamp", G, "Steady", () => new EffectLayerDef { Name = "Light", Light = new GlowDef { At = new Vec3(0, 1.2, 0), Range = 8 } }),
        new("flicker", G, "Flickers", () => new EffectLayerDef { Name = "Firelight", Light = new GlowDef { At = new Vec3(0, 1.2, 0), Colour = "#FFA860", Range = 8, Flicker = 1 } }),
        new("flare", G, "Flash", () => new EffectLayerDef
        {
            Name = "Flash light", Lasts = 0.8, Colours = Stops((0, "#FFFFFFFF"), (0.15, "#FFFFFF60"), (0.5, "#FFFFFF10"), (1, "#FFFFFF00")),
            Light = new GlowDef { At = new Vec3(0, 1.5, 0), Colour = "#FFD9A0", Range = 12, Energy = 3 },
        }),
        new("falling", F, "Falling", () => new EffectLayerDef
        {
            Name = "Falling", Lasts = 2,
            Flight = new FlightDef
            {
                Count = 30, From = new Vec3(0, 5, 0), FromBox = new Vec3(0.2, 0.1, 0.2), ToBox = new Vec3(1.8, 0, 1.8), Drop = 2, Ease = 1.5, Varies = 0.2, Stagger = 0.02,
                Layers = { Head(0.25), Tail(0.6, 0.08) },
            },
        }),
        new("lobbed", F, "Lobbed", () => new EffectLayerDef
        {
            Name = "Lobbed", Lasts = 1.6,
            Flight = new FlightDef
            {
                Count = 12, From = new Vec3(0, 0.3, 2), FromBox = new Vec3(1.6, 0, 0), To = new Vec3(0, 0, -2), ToBox = new Vec3(1.6, 0, 0.4), Arc = 2, Varies = 0.15, Stagger = 0.3,
                Layers = { Head(0.2), Landing() },
            },
        }),
        new("straight", F, "Straight", () => new EffectLayerDef
        {
            Name = "Straight", Lasts = 0.5,
            Flight = new FlightDef
            {
                Count = 12, From = new Vec3(0, 0.4, 2), FromBox = new Vec3(1.4, 0, 0), To = new Vec3(0, 0.4, -2), ToBox = new Vec3(1.4, 0, 0), Stagger = 0.6,
                Layers = { Head(0.14), Tail(0.15, 0.05) },
            },
        }),
    };

    static EffectLayerDef Head(double size) => new()
    {
        Name = "Head", Shown = EffectLayerDef.AtHead, Colours = Stops((0, Cream)),
        Particles = new ParticlesDef { Sprite = "spark", Add = true, Amount = 1, Life = 1, Spread = 0, SizeMin = size, SizeMax = size, Soft = false },
    };

    static EffectLayerDef Tail(double seconds, double width) => new()
    {
        Name = "Tail", Shown = EffectLayerDef.Behind, Lasts = seconds,
        Line = new EffectLineDef { Width = width, Across = Stops((0, Cream), (0.4, "#FFE7B0C0"), (1, "#FFD08000")), Glow = 1, Body = 0, Run = 0 },
    };

    static EffectLayerDef Landing() => new()
    {
        Name = "Dust", Shown = EffectLayerDef.WhereItLands, Lasts = 0.2, Turns = 10, Grows = Keys((0, 0.5), (1, 2)), Colours = Stops((0, "#C8B48A00"), (0.1, "#C8B48AA0"), (1, "#C8B48A00")),
        Particles = new ParticlesDef { Sprite = "dust", Amount = 4, Life = 1.6, Spread = 50, SpeedMin = 0.2, SpeedMax = 0.6, Damp = 0.4, SizeMin = 0.4, SizeMax = 0.7 },
    };

    public static EffectStart? Find(string id) => All.FirstOrDefault(s => s.Id == id);

    public static EffectLayerDef Made(EffectStart start, Size2? size)
    {
        var layer = start.Make();
        if (size is not { W: > 0, H: > 0 } s) return layer;
        Size(layer, s.W / MadeFor, s.H / MadeFor);
        return layer;
    }

    static Vec3 Placed(Vec3 v, double kx, double kz) => new(v.X * kx, v.Y * Math.Min(kx, kz), v.Z * kz);

    public static void Size(EffectLayerDef l, double kx, double kz)
    {
        double k = Math.Min(kx, kz);
        if (l.Particles is { } p)
        {
            (p.At, p.Box) = (Placed(p.At, kx, kz), Placed(p.Box, kx, kz));
            (p.SpeedMin, p.SpeedMax, p.Gravity, p.Damp) = (p.SpeedMin * k, p.SpeedMax * k, p.Gravity * k, p.Damp * k);
            (p.SizeMin, p.SizeMax, p.StretchWidth, p.StretchLength) = (p.SizeMin * k, p.SizeMax * k, p.StretchWidth * k, p.StretchLength * k);
        }
        if (l.Line is { } line)
        {
            (line.From, line.To) = (Placed(line.From, kx, kz), Placed(line.To, kx, kz));
            (line.Width, line.Wavy, line.Rise, line.Light) = (line.Width * k, line.Wavy * k, line.Rise * k, line.Light * k);
            (line.Bend, line.PatternSize) = (line.Bend * k, line.PatternSize * k);
        }
        if (l.Surface is { } surface)
        {
            (surface.At, surface.Size) = (Placed(surface.At, kx, kz), Placed(surface.Size, kx, kz));
            (surface.PatternSize, surface.Light) = (surface.PatternSize * k, surface.Light * k);
        }
        if (l.Light is { } light) (light.At, light.Range) = (Placed(light.At, kx, kz), light.Range * k);
        if (l.Flight is not { } flight) return;
        (flight.From, flight.FromBox, flight.To, flight.ToBox) = (Placed(flight.From, kx, kz), Placed(flight.FromBox, kx, kz), Placed(flight.To, kx, kz), Placed(flight.ToBox, kx, kz));
        (flight.Arc, flight.Wobble) = (flight.Arc * k, flight.Wobble * k);
        foreach (var c in flight.Layers) Size(c, kx, kz);
    }
}
