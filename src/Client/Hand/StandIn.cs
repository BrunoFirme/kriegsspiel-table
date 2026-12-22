using System.Numerics;
using KTable.Client.Geometry;
using KTable.Core.Model;

namespace KTable.Client.Hand;

public sealed class StandIn(ClippedPiece clipped, string layer, bool prop, bool followsGround) : ITablePiece
{
    readonly ClippedShape _shape = clipped.Shape ?? new();

    public string Layer => layer;
    public PieceInstance Piece => clipped.Piece;
    public Vector2 Footprint => new((float)_shape.Wide, (float)_shape.Deep);
    public Vector2 GroundCentre => new((float)_shape.Across, (float)_shape.Back);
    public float Thickness => (float)_shape.Thick;
    public float TopY => (float)Piece.Y + (Leans(Piece.RotDeg)?.Rise * 2 ?? Thickness);
    public bool IsDie => false;
    public bool IsEffect => false;
    public bool IsProp => prop;
    public bool FollowsGround => followsGround;
    public bool Placed => false;
    public string CardTitle => Piece.Label ?? Piece.Def;
    public float SurfaceReach => GroundCentre.Length() + new Vector3(Footprint, Thickness).Length() / 2;
    public float? SurfaceAt(Vec2 p) => ContainsAt(p, Piece.Pos, Piece.RotDeg) ? TopY : null;
    public Slant? Leans(double rotDeg) => Slant.Leaning(Piece, rotDeg, new Vector3(Footprint.X, Thickness, Footprint.Y));

    public bool ContainsAt(Vec2 point, Vec2 at, double rotDeg)
    {
        var off = point - this.MiddleAt(at, rotDeg);
        if (Leans(rotDeg) is { } lean) return lean.Column(off) != null;
        double rad = rotDeg * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        return PieceShapes.Inside(_shape.Outline, Footprint.X, Footprint.Y, new Vector2((float)(off.Z * sin - off.X * cos), (float)(-off.X * sin - off.Z * cos)));
    }
}
