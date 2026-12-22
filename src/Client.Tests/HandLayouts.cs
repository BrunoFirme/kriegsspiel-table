using System.Globalization;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Tests;

sealed class FakePiece : ITablePiece
{
    public FakePiece(string id, double x, double z, float w, float d, double y = 0, double rot = 180, float thickness = 0.1f, bool prop = false)
    {
        Piece = new PieceInstance { Id = id, Def = "test.block", Pos = new Vec2(x, z), RotDeg = rot, Y = y };
        _size = new System.Numerics.Vector3(w, thickness, d);
        IsProp = prop;
    }

    public FakePiece Copy()
    {
        var copy = (FakePiece)MemberwiseClone();
        copy.Piece = Piece.Clone();
        return copy;
    }

    public string Layer { get; init; } = Layers.Umpire;
    readonly System.Numerics.Vector3 _size;

    public PieceInstance Piece { get; set; }
    public System.Numerics.Vector2 Footprint => new System.Numerics.Vector2(_size.X, _size.Z) * (float)Piece.Scale;
    public System.Numerics.Vector2 GroundCentre { get; init; }
    public float Thickness => _size.Y * (float)Piece.Scale;
    public float TopY => (float)(Piece.Y + 0.03) + (Leans(Piece.RotDeg)?.Rise * 2 ?? Thickness);
    public bool IsDie { get; init; }
    public bool IsEffect { get; init; }
    public bool IsProp { get; }
    public bool FollowsGround { get; init; }
    public bool Placed { get; init; }
    public string CardTitle => "the " + Piece.Id;

    public bool Unbounded { get; init; }
    public int Asked { get; private set; }
    public int Measured { get; private set; }

    public float SurfaceReach
    {
        get
        {
            Measured++;
            return Unbounded ? float.PositiveInfinity : GroundCentre.Length() + Footprint.Length() / 2;
        }
    }

    public float? SurfaceAt(Vec2 p)
    {
        Asked++;
        if (Leans(Piece.RotDeg) != null) return RiseAt(p, Piece.Pos, Piece.RotDeg) + 0.03f + (float)Piece.Y;
        return ContainsAt(new Vec2((float)p.X, (float)p.Z), Piece.Pos, Piece.RotDeg) ? TopY : null;
    }

    public Slant? Leans(double rotDeg) => Slant.Leaning(Piece, rotDeg, new System.Numerics.Vector3(Footprint.X, Thickness, Footprint.Y));

    public float? RiseAt(Vec2 point, Vec2 at, double rotDeg) =>
        Leans(rotDeg) is { } lean ? lean.Column(point - this.MiddleAt(at, rotDeg)) is { } c ? c.High + lean.Rise : null : ContainsAt(point, at, rotDeg) ? Thickness : null;

    public bool ContainsAt(Vec2 point, Vec2 at, double rotDeg)
    {
        var middle = this.MiddleAt(at, rotDeg);
        if (Leans(rotDeg) is { } lean) return lean.Column(point - middle) != null;
        double rad = rotDeg * Math.PI / 180, dx = point.X - middle.X, dz = point.Z - middle.Z;
        double lx = dx * -Math.Cos(rad) + dz * Math.Sin(rad), lz = dx * -Math.Sin(rad) + dz * -Math.Cos(rad);
        double across = lx / (Footprint.X / 2), deep = lz / (Footprint.Y / 2);
        if (Ring) return across * across + deep * deep is <= 1 and >= HoleShare * HoleShare;
        return Diamond ? Math.Abs(across) + Math.Abs(deep) <= 1 : Math.Abs(across) <= 1 && Math.Abs(deep) <= 1;
    }

    const double HoleShare = 0.75;

    public bool Diamond { get; init; }
    public bool Ring { get; init; }
}

static class HandLayouts
{
    public static IEnumerable<(string name, List<FakePiece> table, FakePiece dropped, Vec2 at, double rot)> Rests()
    {
        FakePiece B(string id, double x, double z, float w = 2, float d = 1, double y = 0, double rot = 180, float t = 0.1f, bool prop = false) => new(id, x, z, w, d, y, rot, t, prop);
        yield return ("bare table", new(), B("a", 0, 0), new Vec2(3, 4), 180);
        yield return ("on a big block", new() { B("base", 0, 0, 6, 6, t: 0.3f) }, B("a", 0, 0), new Vec2(0.5, 0.5), 180);
        yield return ("three high", new() { B("b1", 0, 0, 4, 4), B("b2", 0, 0, 3, 3, 0.1), B("b3", 0, 0, 2.5f, 2.5f, 0.2) }, B("a", 0, 0), new Vec2(0.2, -0.1), 180);
        yield return ("over an edge slides off", new() { B("base", 0, 0, 4, 4, t: 0.4f) }, B("a", 0, 0), new Vec2(2.7, 0), 180);
        yield return ("turned over an edge", new() { B("base", 0, 0, 4, 4, t: 0.4f) }, B("a", 0, 0), new Vec2(0, 2.45), 45);
        yield return ("between two blocks", new() { B("l", -1.2, 0, 2, 2, t: 0.25f), B("r", 1.2, 0, 2, 2, t: 0.5f) }, B("a", 0, 0, 1, 1), new Vec2(0.05, 0), 90);
        yield return ("prop is set down as let go", new() { B("base", 0, 0, 4, 4, t: 0.4f) }, B("p", 0, 0, 2, 2, prop: true), new Vec2(2, 0), 180);
        yield return ("other layer ignored", new() { new FakePiece("base", 0, 0, 6, 6, thickness: 0.3f) { Layer = "red" } }, B("a", 0, 0), new Vec2(0.5, 0.5), 180);
        yield return ("dice ignored", new() { new FakePiece("die", 0, 0, 6, 6, thickness: 0.3f) { IsDie = true } }, B("a", 0, 0), new Vec2(0.5, 0.5), 180);
        yield return ("on a turned block", new() { B("base", 1, 1, 5, 2, rot: 30, t: 0.2f) }, B("a", 0, 0, 1, 1), new Vec2(1.3, 1.2), 30);
    }

    public static string Describe(IEnumerable<Command> cmds) => string.Join("\n", cmds.Select(c => c switch
    {
        MovePiece m => FormattableString.Invariant($"move {m.Id} {m.Pos.X:R},{m.Pos.Z:R} rot {m.RotDeg:R} y {m.Y:R}"),
        Attach a => $"attach {a.Child} to {a.Parent}",
        Detach d => $"detach {d.Child}",
        _ => c.GetType().Name,
    }));

    public static string R(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
