using System.Numerics;
using KTable.Client.Geometry;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public sealed class Reshaped : ITablePiece
{
    readonly ITablePiece _was;
    readonly double _wide, _deep, _tall;
    (double Rot, Slant? Is)? _leans;

    Reshaped(ITablePiece was, double wide, double deep, double tall, double tiltX, double tiltZ)
    {
        (_was, _wide, _deep, _tall) = (was, wide, deep, tall);
        Piece = was.Piece.Clone();
        (Piece.TiltX, Piece.TiltZ) = (tiltX, tiltZ);
    }

    public static Reshaped Sized(ITablePiece was, SetScale to)
    {
        var p = was.Piece;
        double by = p.Scale > 0 ? to.Scale / p.Scale : 1;
        return new Reshaped(was, by * (to.Wide ?? p.WideBy) / p.WideBy, by * (to.Deep ?? p.DeepBy) / p.DeepBy, by * (to.Tall ?? p.TallBy) / p.TallBy, p.TiltX, p.TiltZ);
    }

    public static Reshaped Tilted(ITablePiece was, TiltPiece to) => new(was, 1, 1, 1, Tilt.Signed(to.X), Tilt.Signed(to.Z));

    public string Layer => _was.Layer;
    public PieceInstance Piece { get; }
    public Vector2 Footprint => new(_was.Footprint.X * (float)_wide, _was.Footprint.Y * (float)_deep);
    public Vector2 GroundCentre => new(_was.GroundCentre.X * (float)_wide, _was.GroundCentre.Y * (float)_deep);
    public float Thickness => _was.Thickness * (float)_tall;
    public float TopY => (float)Piece.Y + (Leans(Piece.RotDeg)?.Rise * 2 ?? Thickness);
    public bool IsDie => _was.IsDie;
    public bool IsEffect => _was.IsEffect;
    public bool IsProp => _was.IsProp;
    public bool FollowsGround => _was.FollowsGround;
    public bool Placed => _was.Placed;
    public bool AtRest => false;
    public bool Away => _was.Away;
    public string CardTitle => _was.CardTitle;
    public float SurfaceReach => Math.Max(_was.SurfaceReach * (float)Math.Max(_wide, Math.Max(_deep, _tall)), GroundCentre.Length() + new Vector3(Footprint, Thickness).Length() / 2);
    public float? SurfaceAt(Vec2 p) => RiseAt(p, Piece.Pos, Piece.RotDeg) + (float)Piece.Y;

    public Slant? Leans(double rotDeg)
    {
        if (IsDie || IsEffect) return null;
        if (_leans is not { } was || was.Rot != rotDeg) _leans = was = (rotDeg, Slant.Leaning(Piece, rotDeg, new Vector3(Footprint.X, Thickness, Footprint.Y)));
        return was.Is;
    }

    public bool ContainsAt(Vec2 point, Vec2 at, double rotDeg)
    {
        if (Leans(rotDeg) is { } lean) return lean.Column(point - this.MiddleAt(at, rotDeg)) != null;
        if (_was.Leans(rotDeg) == null) return _was.ContainsAt(Before(point, at, rotDeg), at, rotDeg);
        var (across, along) = On(point - this.MiddleAt(at, rotDeg), rotDeg);
        return Math.Abs(across) <= Footprint.X / 2 && Math.Abs(along) <= Footprint.Y / 2;
    }

    public float? RiseAt(Vec2 point, Vec2 at, double rotDeg)
    {
        if (Leans(rotDeg) is { } lean) return lean.Column(point - this.MiddleAt(at, rotDeg)) is { } through ? through.High + lean.Rise : null;
        return _was.Leans(rotDeg) == null ? _was.RiseAt(Before(point, at, rotDeg), at, rotDeg) * (float)_tall : ContainsAt(point, at, rotDeg) ? Thickness : null;
    }

    static (double Across, double Along) On(Vec2 off, double rotDeg)
    {
        double rad = rotDeg * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        return (off.Z * sin - off.X * cos, off.X * sin + off.Z * cos);
    }

    Vec2 Before(Vec2 point, Vec2 at, double rotDeg)
    {
        var (across, along) = On(point - at, rotDeg);
        return at + Vec2.OnPiece(across / _wide, along / _deep, rotDeg);
    }
}
