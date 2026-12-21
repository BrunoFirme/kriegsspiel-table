using System.Text.Json.Serialization;

namespace KTable.Core.Model;

public record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Up = new(0, 1, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}

public record struct EffectStop(double At, string Colour);

public record struct EffectKey(double At, double Size);

public sealed class EffectLayerDef
{
    public const string ParticlesType = "particles", ShotsType = "shots", BeamType = "beam", ShellType = "shell", LightType = "light";
    public static readonly string[] Types = { ParticlesType, ShotsType, BeamType, ShellType, LightType };

    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Hidden { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool OnPlay { get; set; }
    public ParticlesDef? Particles { get; set; }
    public ShotsDef? Shots { get; set; }
    public BeamDef? Beam { get; set; }
    public ShellDef? Shell { get; set; }
    public GlowDef? Light { get; set; }

    [JsonIgnore]
    public string Type => Shots != null ? ShotsType : Beam != null ? BeamType : Shell != null ? ShellType : Light != null ? LightType : ParticlesType;

    public static EffectLayerDef Of(string type, string name) => type switch
    {
        ShotsType => new EffectLayerDef { Name = name, Shots = new ShotsDef() },
        BeamType => new EffectLayerDef { Name = name, Beam = new BeamDef() },
        ShellType => new EffectLayerDef { Name = name, Shell = new ShellDef() },
        LightType => new EffectLayerDef { Name = name, Light = new GlowDef() },
        _ => new EffectLayerDef { Name = name, Particles = new ParticlesDef() },
    };

    public EffectLayerDef Clone()
    {
        var copy = (EffectLayerDef)MemberwiseClone();
        copy.Particles = Particles?.Clone();
        copy.Shots = Shots?.Clone();
        copy.Beam = Beam?.Clone();
        copy.Shell = Shell?.Clone();
        copy.Light = Light?.Clone();
        return copy;
    }
}

public sealed class ParticlesDef
{
    public const string OwnPicture = "picture", ColdSmoke = "cold", HotSmoke = "hot";
    public static readonly string[] Sprites = { "puff", "mist", "dust", "flame", "flash", "spark", "streak", "drop", OwnPicture };

    public string Sprite { get; set; } = "puff";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Add { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lit { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Tinted { get; set; }
    public int Amount { get; set; } = 16;
    public double Life { get; set; } = 4;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Burst { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Offset { get; set; }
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
    public List<EffectKey> Grow { get; set; } = new() { new(0, 1), new(1, 1) };
    public List<EffectStop> Colours { get; set; } = new() { new(0, "#FFFFFF00"), new(0.15, "#FFFFFFCC"), new(1, "#FFFFFF00") };
    public double Spin { get; set; } = 20;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Turb { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Drift { get; set; }
    public bool Soft { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double StretchWidth { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double StretchLength { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lying { get; set; }
    public string? Smoke { get; set; }

    public ParticlesDef Clone()
    {
        var copy = (ParticlesDef)MemberwiseClone();
        copy.Grow = new List<EffectKey>(Grow);
        copy.Colours = new List<EffectStop>(Colours);
        return copy;
    }
}

public sealed class ShotsDef
{
    public int Count { get; set; } = 12;
    public Vec3 From { get; set; } = new(0, 3, 0);
    public Vec3 FromBox { get; set; }
    public Vec3 To { get; set; }
    public Vec3 ToBox { get; set; } = new(1, 0, 1);
    public double Flight { get; set; } = 1.5;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FlightVaries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Arc { get; set; }
    public double Drop { get; set; } = 1;
    public double Ease { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Stagger { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Wobble { get; set; }
    public double HeadSize { get; set; } = 0.1;
    public string HeadColour { get; set; } = "#FFE0A8";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double HeadLight { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Flash { get; set; }
    public string FlashColour { get; set; } = "#FFF2D0";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Burns { get; set; }
    public List<TailDef> Tails { get; set; } = new();
    public List<ParticlesDef> Trail { get; set; } = new();
    public List<ParticlesDef> Landing { get; set; } = new();

    public ShotsDef Clone()
    {
        var copy = (ShotsDef)MemberwiseClone();
        copy.Tails = Tails.Select(t => t.Clone()).ToList();
        copy.Trail = Trail.Select(t => t.Clone()).ToList();
        copy.Landing = Landing.Select(t => t.Clone()).ToList();
        return copy;
    }
}

public sealed class TailDef
{
    public double Seconds { get; set; } = 1;
    public double Width { get; set; } = 0.1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Widens { get; set; }
    public string Colour { get; set; } = "#FFE9C0";
    public double Glow { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lit { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Wavy { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Ragged { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Rise { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Drift { get; set; }

    public TailDef Clone() => (TailDef)MemberwiseClone();
}

public sealed class BeamDef
{
    public Vec3 From { get; set; } = new(0, 0.2, 1);
    public Vec3 To { get; set; } = new(0, 0.2, -1);
    public double Width { get; set; } = 0.3;
    public double Core { get; set; } = 0.25;
    public string Colour { get; set; } = "#5A86FF";
    public string CoreColour { get; set; } = "#FFFFFF";
    public double Glow { get; set; } = 1;
    public double Body { get; set; } = 0.5;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Flicker { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Haze { get; set; }
    public double Run { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FadeIn { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double FadeOut { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Widen { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double On { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Light { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Tinted { get; set; }

    public BeamDef Clone() => (BeamDef)MemberwiseClone();
}

public sealed class ShellDef
{
    public const string Dome = "dome", Ball = "ball", Block = "box";
    public static readonly string[] Shapes = { Dome, Ball, Block };

    public string Shape { get; set; } = Dome;
    public Vec3 At { get; set; }
    public Vec3 Size { get; set; } = new(2, 1, 2);
    public string Colour { get; set; } = "#4AA3FF";
    public double Fill { get; set; } = 0.1;
    public double Rim { get; set; } = 0.8;
    public double RimWidth { get; set; } = 0.4;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Ripple { get; set; }
    public double RippleSize { get; set; } = 1;
    public double RippleSpeed { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Glow { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Flash { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Light { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Tinted { get; set; }

    public ShellDef Clone() => (ShellDef)MemberwiseClone();
}

public sealed class GlowDef
{
    public const string Steady = "steady", Flickers = "flicker", Pulses = "pulse";
    public static readonly string[] Modes = { Steady, Flickers, Pulses };

    public Vec3 At { get; set; } = new(0, 1, 0);
    public string Colour { get; set; } = "#FFC27A";
    public double Range { get; set; } = 4;
    public double Energy { get; set; } = 1;
    public string Mode { get; set; } = Steady;

    public GlowDef Clone() => (GlowDef)MemberwiseClone();
}
