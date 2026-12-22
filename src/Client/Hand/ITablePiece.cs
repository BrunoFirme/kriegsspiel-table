using System.Numerics;
using KTable.Core.Model;

namespace KTable.Client.Hand;

public interface ITablePiece
{
    string Layer { get; }
    PieceInstance Piece { get; }
    Vector2 Footprint { get; }
    Vector2 GroundCentre { get; }
    float Thickness { get; }
    float TopY { get; }
    bool IsDie { get; }
    bool IsEffect { get; }
    bool IsProp { get; }
    bool FollowsGround { get; }
    bool Placed { get; }
    bool AtRest => !Placed;
    bool Away => Placed;
    string CardTitle { get; }
    float? SurfaceAt(Vec2 p);
    bool HasFloors => false;
    float? FloorAt(Vec2 p, float below) => SurfaceAt(p);
    float SurfaceReach { get; }
    bool ContainsAt(Vec2 point, Vec2 at, double rotDeg);
    Slant? Leans(double rotDeg) => null;
    float? RiseAt(Vec2 point, Vec2 at, double rotDeg) => ContainsAt(point, at, rotDeg) ? Thickness : null;
}

public static class TablePieces
{
    public static Vec2 CentreOffset(this ITablePiece n, double rotDeg) => Vec2.OnPiece(n.GroundCentre.X, n.GroundCentre.Y, rotDeg);

    public static Vec2 MiddleAt(this ITablePiece n, Vec2 pos, double rotDeg) => pos + n.CentreOffset(rotDeg);

    const int GroundSteps = 6;

    static double Share(double from, double to, int step) => from + (to - from) * step / GroundSteps;

    public static double GroundUnder(this ITablePiece n, Ground ground, Vec2 pos, double rotDeg)
    {
        var middle = n.MiddleAt(pos, rotDeg);
        if (!ground.Any || n.Leans(rotDeg) is not { Stands: true } lean) return ground.Under(middle, rotDeg, n.Footprint.X, n.Footprint.Y);
        double top = double.MinValue;
        void Stand(Vec2 off)
        {
            if (lean.Column(off) is { } at) top = Math.Max(top, ground.DrawnAt(middle + off) - at.Low - lean.Rise);
        }
        for (int i = -GroundSteps; i <= GroundSteps; i++)
            for (int j = -GroundSteps; j <= GroundSteps; j++) Stand(new Vec2(lean.Shadow.X * i / GroundSteps, lean.Shadow.Y * j / GroundSteps));
        foreach (var (from, to) in lean.Edges())
            for (int i = 0; i <= GroundSteps; i++) Stand(new Vec2(Share(from.X, to.X, i), Share(from.Z, to.Z, i)));
        return top;
    }
}

public sealed class HeldPiece<T> where T : class
{
    public required T Node;
    public string Layer = "", Id = "";
    public Vec2 Offset;
    public double Rot;
    public float Lift;
    public HeldPiece<T>? Parent, Lead;
    public List<(HeldPiece<T> On, float Lift)> Stands = [];

    public HeldPiece<T> Root
    {
        get
        {
            var root = this;
            while (root.Parent != null) root = root.Parent;
            return root;
        }
    }

    public HeldPiece<T> Whole
    {
        get
        {
            var whole = Root;
            while (whole.Lead != null) whole = whole.Lead.Root;
            return whole;
        }
    }

    public float High
    {
        get
        {
            float high = Lift;
            for (var under = Parent; under != null; under = under.Parent) high += under.Lift;
            return high;
        }
    }
}
