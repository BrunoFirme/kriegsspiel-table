using Godot;
using KTable.Client.Hand;
using KTable.Core.Model;

namespace KTable.App;

public partial class PieceNode
{
    Basis OwnTilt => Piece.HasTilt ? Basis.FromEuler(new Vector3(Mathf.DegToRad((float)Piece.TiltX), 0, -Mathf.DegToRad((float)Piece.TiltZ))) : Basis.Identity;

    Basis PoseBasis(float yaw, float flip) => Basis.FromEuler(new Vector3(0, yaw, 0)) * OwnTilt * Basis.FromEuler(new Vector3(0, 0, flip));

    Basis PoseBasis(Vector3 pose) => PoseBasis(pose.Y, pose.Z);

    readonly KeptTurn _turn = new();

    Basis TurnOf(Vector3 pose) => _turn.Of(Piece, pose, PoseBasis);

    public Quaternion PoseTurn(float yaw) => new(PoseBasis(PoseFromYaw(yaw)).Orthonormalized());

    void Turn(Basis b)
    {
        Quaternion = new Quaternion(b.Orthonormalized());
        Mark.Follows();
    }

    Vector3 SlabMiddle => new(0, _thickness / 2, 0);

    float TiltHalf => TurnedBox.HalfRise(Transform.Basis, Slab);

    Vector3 Slab => new(Footprint.X, _thickness, Footprint.Y);

    Transform3D TiltedRest(Basis ground, Vec2 pos, float baseY)
    {
        var own = PoseBasis(_poseYaw, _flipA);
        var b = ground * own;
        return new Transform3D(b, Coords.ToWorld(pos, baseY) + ground * (Vector3.Up * TurnedBox.HalfRise(own, Slab)) - b * SlabMiddle);
    }

    public Transform3D RestBox => Piece.HasTilt ? new Transform3D(Basis.Orthonormalized(), Transform * SlabMiddle) : new Transform3D(new Basis(Vector3.Up, Heading), SlabCentre);

    public Vector3 RestBoxShift => Piece.HasTilt ? new(FootprintCentre.X, 0, FootprintCentre.Y) : HeadingShift;

    public Vector3 HeadingShift => new(GroundCentre.X, 0, GroundCentre.Y);

    public Vector3 MiddlePosition => Position + new Basis(Vector3.Up, Heading) * HeadingShift;

    float TiltedTop => (Transform * SlabMiddle).Y + TiltHalf;

    const double Unturned = 180;

    bool InsideTilted(Slant lean, Vector2 local) => lean.Column(new Vec2(local.X, -local.Y)) != null;

    Vector3 HungAt(Vec2 pos, float baseY, Basis shown) => Coords.ToWorld(pos, baseY + TurnedBox.HalfRise(shown, Slab)) - shown * SlabMiddle;

    public void SlabTo(Vector3 middle, float yaw)
    {
        _shownElsewhere = true;
        Quaternion = PoseTurn(yaw);
        Position = Piece.HasTilt ? middle - Quaternion * SlabMiddle : middle + Vector3.Up * (LiftY - Thickness / 2);
    }

    public float SlabRise => Piece.HasTilt ? TiltHalf : Thickness / 2;
}

static class TurnedBox
{
    public static float HalfRise(Basis b, Vector3 size) => (Mathf.Abs(b.Column0.Y) * size.X + Mathf.Abs(b.Column1.Y) * size.Y + Mathf.Abs(b.Column2.Y) * size.Z) / 2;
}

sealed class KeptTurn
{
    (float Yaw, float Flip, double TiltX, double TiltZ, Basis Turned)? _kept;

    public Basis Of(PieceInstance piece, Vector3 pose, System.Func<Vector3, Basis> turn)
    {
        if (_kept is { } was && was.Yaw == pose.Y && was.Flip == pose.Z && was.TiltX == piece.TiltX && was.TiltZ == piece.TiltZ) return was.Turned;
        var turned = turn(pose).Orthonormalized();
        _kept = (pose.Y, pose.Z, piece.TiltX, piece.TiltZ, turned);
        return turned;
    }
}

sealed class KeptLean
{
    (double Rot, double TiltX, double TiltZ, Vector3 Slab, Slant? Is)? _kept;

    public Slant? Of(PieceInstance piece, double rotDeg, Vector3 slab)
    {
        if (_kept is not { } was || was.Rot != rotDeg || was.TiltX != piece.TiltX || was.TiltZ != piece.TiltZ || was.Slab != slab)
            _kept = was = (rotDeg, piece.TiltX, piece.TiltZ, slab, Slant.Leaning(piece, rotDeg, new System.Numerics.Vector3(slab.X, slab.Y, slab.Z)));
        return was.Is;
    }
}
