using System.Text.Json.Serialization;

namespace KTable.Core.Model;

public record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Up = new(0, 1, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
}

public record struct EffectStop(double At, string Colour);

public record struct EffectKey(double At, double Size);

public sealed class EffectLayerDef
{
    public const string ParticlesType = "particles", LineType = "line", SurfaceType = "surface", LightType = "light", FlightType = "flight";
    public static readonly string[] Types = { ParticlesType, LineType, SurfaceType, LightType, FlightType };

    public const string AtHead = "head", Behind = "behind", WhereItLands = "lands", WhereItStarts = "starts";
    public static readonly string[] Places = { AtHead, Behind, WhereItLands, WhereItStarts };

    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Hidden { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool OnPlay { get; set; }
    public string? Shown { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Starts { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Lasts { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FadeIn { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FadeOut { get; set; }
    public List<EffectStop>? Colours { get; set; }
    public List<EffectKey>? Grows { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Turns { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Tinted { get; set; }
    public ParticlesDef? Particles { get; set; }
    public EffectLineDef? Line { get; set; }
    public SurfaceDef? Surface { get; set; }
    public GlowDef? Light { get; set; }
    public FlightDef? Flight { get; set; }

    [JsonPropertyName("beam")] public FormerBeam? FormerBeam { get => null; set => Former.Beam = value; }
    [JsonPropertyName("shell")] public FormerShell? FormerShell { get => null; set => Former.Shell = value; }
    [JsonPropertyName("shots")] public FormerShots? FormerShots { get => null; set => Former.Shots = value; }
    internal FormerLayer Former = new();

    [JsonIgnore]
    public string Type => Flight != null ? FlightType : Line != null ? LineType : Surface != null ? SurfaceType : Light != null ? LightType : ParticlesType;

    [JsonIgnore] public bool Blank => Flight == null && Line == null && Surface == null && Light == null && Particles == null;

    [JsonIgnore] public bool Timed => Starts > 0 || Lasts > 0;

    public static EffectLayerDef Of(string type, string name) => type switch
    {
        FlightType => new EffectLayerDef { Name = name, Lasts = FlightDef.UsualSeconds, Flight = new FlightDef() },
        LineType => new EffectLayerDef { Name = name, Line = new EffectLineDef() },
        SurfaceType => new EffectLayerDef { Name = name, Surface = new SurfaceDef() },
        LightType => new EffectLayerDef { Name = name, Light = new GlowDef() },
        _ => new EffectLayerDef { Name = name, Particles = new ParticlesDef() },
    };

    public EffectLayerDef Clone()
    {
        var copy = (EffectLayerDef)MemberwiseClone();
        copy.Former = new FormerLayer();
        copy.Colours = Colours?.ToList();
        copy.Grows = Grows?.ToList();
        copy.Particles = Particles?.Clone();
        copy.Line = Line?.Clone();
        copy.Surface = Surface?.Clone();
        copy.Light = Light?.Clone();
        copy.Flight = Flight?.Clone();
        return copy;
    }
}

public sealed class ParticlesDef
{
    public const string OwnPicture = "picture", ColdSmoke = "cold", HotSmoke = "hot";
    public const string Ball = "ball", Ring = "ring";
    public static readonly string[] Shapes = { Ball, Ring };
    public static readonly string[] Sprites = { "puff", "mist", "dust", "flame", "flash", "spark", "streak", "drop", OwnPicture };
    public static readonly EffectStop[] UsualColours = { new(0, "#FFFFFF00"), new(0.15, "#FFFFFFCC"), new(1, "#FFFFFF00") };
    public static readonly EffectKey[] UsualGrows = { new(0, 1), new(1, 1) };

    public string Sprite { get; set; } = "puff";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Add { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lit { get; set; }
    public int Amount { get; set; } = 16;
    public double Life { get; set; } = 4;
    public string? Shape { get; set; }
    public Vec3 At { get; set; }
    public Vec3 Box { get; set; }
    public Vec3 Dir { get; set; } = Vec3.Up;
    public double Spread { get; set; } = 15;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Flat { get; set; }
    public double SpeedMin { get; set; }
    public double SpeedMax { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Gravity { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Damp { get; set; }
    public double SizeMin { get; set; } = 1;
    public double SizeMax { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Turb { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Drift { get; set; }
    public bool Soft { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double StretchWidth { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double StretchLength { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lying { get; set; }
    public string? Smoke { get; set; }

    [JsonPropertyName("burst"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FormerBurst { get => 0; set => Former.Burst = value; }
    [JsonPropertyName("offset"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FormerOffset { get => 0; set => Former.Offset = value; }
    [JsonPropertyName("tinted"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FormerTinted { get => false; set => Former.Tinted = value; }
    [JsonPropertyName("spin")] public double? FormerSpin { get => null; set => Former.Spin = value; }
    [JsonPropertyName("grow")] public List<EffectKey>? FormerGrow { get => null; set => Former.Grow = value; }
    [JsonPropertyName("colours")] public List<EffectStop>? FormerColours { get => null; set => Former.Colours = value; }
    internal FormerParticles Former = new();

    public ParticlesDef Clone()
    {
        var copy = (ParticlesDef)MemberwiseClone();
        copy.Former = new FormerParticles();
        return copy;
    }
}

public sealed class EffectLineDef
{
    public const string Streaks = "streaks", Torn = "torn", Dashes = "dashes";
    public static readonly string[] Patterns = { Streaks, Torn, Dashes };
    public const string Bowed = "bowed", Jagged = "jagged", Waving = "wavy";
    public static readonly string[] Paths = { Bowed, Jagged, Waving };

    public Vec3 From { get; set; } = new(0, 0.2, 1);
    public Vec3 To { get; set; } = new(0, 0.2, -1);
    public string? Path { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Bend { get; set; }
    public int Bends { get; set; } = 6;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Strikes { get; set; }
    public double Width { get; set; } = 0.3;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Widens { get; set; }
    public List<EffectStop> Across { get; set; } = new() { new(0, "#FFFFFF"), new(0.3, "#5A86FF"), new(1, "#5A86FF00") };
    public string? Along { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Strength { get; set; }
    public double PatternSize { get; set; } = 1;
    public double Run { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Flicker { get; set; }
    public double Glow { get; set; } = 1;
    public double Body { get; set; } = 0.5;
    public bool Lit { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double SoftStart { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double SoftEnd { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Wavy { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Rise { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Drift { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Light { get; set; }

    public EffectLineDef Clone()
    {
        var copy = (EffectLineDef)MemberwiseClone();
        copy.Across = Across.ToList();
        return copy;
    }
}

public sealed class SurfaceDef
{
    public const string Dome = "dome", Ball = "ball", Block = "box", Disc = "disc", Column = "column", Cone = "cone", Wall = "wall";
    public static readonly string[] Shapes = { Dome, Ball, Block, Disc, Column, Cone, Wall };
    public const string Threads = "threads", Bands = "bands", Cells = "cells", Clouds = "clouds";
    public static readonly string[] Patterns = { Threads, Bands, Cells, Clouds };

    public string Shape { get; set; } = Dome;
    public Vec3 At { get; set; }
    public Vec3 Size { get; set; } = new(2, 1, 2);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Facing { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Lean { get; set; }
    public string Colour { get; set; } = "#4AA3FF";
    public double Fill { get; set; } = 0.1;
    public double Rim { get; set; } = 0.8;
    public double RimWidth { get; set; } = 0.4;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Fade { get; set; }
    public string? Pattern { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Strength { get; set; }
    public double PatternSize { get; set; } = 1;
    public double PatternSpeed { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Glow { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Light { get; set; }

    public SurfaceDef Clone() => (SurfaceDef)MemberwiseClone();
}

public sealed class GlowDef
{
    public Vec3 At { get; set; } = new(0, 1, 0);
    public string Colour { get; set; } = "#FFC27A";
    public double Range { get; set; } = 4;
    public double Energy { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Flicker { get; set; }

    [JsonPropertyName("mode")] public string? FormerMode { get => null; set => Former = value; }
    internal string? Former;

    public GlowDef Clone()
    {
        var copy = (GlowDef)MemberwiseClone();
        copy.Former = null;
        return copy;
    }
}

public sealed class FlightDef
{
    public const double UsualSeconds = 1.5;

    public int Count { get; set; } = 12;
    public Vec3 From { get; set; } = new(0, 3, 0);
    public Vec3 FromBox { get; set; }
    public Vec3 To { get; set; }
    public Vec3 ToBox { get; set; } = new(1, 0, 1);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Varies { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Arc { get; set; }
    public double Drop { get; set; } = 1;
    public double Ease { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Stagger { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Wobble { get; set; }
    public List<EffectLayerDef> Layers { get; set; } = new();

    public FlightDef Clone()
    {
        var copy = (FlightDef)MemberwiseClone();
        copy.Layers = Layers.Select(l => l.Clone()).ToList();
        return copy;
    }
}
