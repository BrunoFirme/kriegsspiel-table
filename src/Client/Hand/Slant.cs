using System.Numerics;
using KTable.Core.Model;

namespace KTable.Client.Hand;

public sealed class Slant
{
    const float Edge = 1e-3f, Flat = 1e-6f;

    readonly Vector3 _across, _up, _along, _half;

    public Slant(Vector3 across, Vector3 up, Vector3 along, Vector3 size)
    {
        (_across, _up, _along, _half) = (across, up, along, size / 2);
        Rise = Reach(_across.Y, _up.Y, _along.Y);
        Shadow = new Vector2(Reach(_across.X, _up.X, _along.X), Reach(_across.Z, _up.Z, _along.Z));
        for (int i = 0; i < Ends; i++) Corners[i] = Corner(i);
    }

    const int Ends = 8, Ways = 3;

    const float LevelWithin = 0.02f, LevelShare = 0.012f, LevelAtMost = 0.05f;

    public static Slant? Leaning(PieceInstance piece, double rotDeg, Vector3 size) =>
        piece.HasTilt && Of(rotDeg, piece.TiltX, piece.TiltZ, size) is var lean && lean.Rise * 2 - size.Y > Math.Clamp(Math.Max(size.X, size.Z) * LevelShare, LevelWithin, LevelAtMost) ? lean : null;

    public static Slant Of(double rotDeg, double tiltX, double tiltZ, Vector3 size)
    {
        static float Rad(double deg) => (float)(deg * Math.PI / 180);
        var turn = Quaternion.CreateFromYawPitchRoll(Rad(180 - rotDeg), Rad(tiltX), -Rad(tiltZ));
        return new Slant(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), size);
    }

    public float Rise { get; }

    const float LiesWithin = 0.7f;

    public bool Stands => Math.Abs(_up.Y) < LiesWithin;

    public Vector2 Shadow { get; }

    public Vec2[] Corners { get; } = new Vec2[Ends];

    float Reach(float across, float up, float along) => Math.Abs(across) * _half.X + Math.Abs(up) * _half.Y + Math.Abs(along) * _half.Z;

    Vec2 Corner(int i)
    {
        var at = _across * (_half.X * Side(i, 0)) + _up * (_half.Y * Side(i, 1)) + _along * (_half.Z * Side(i, 2));
        return new Vec2(at.X, -at.Z);
    }

    static int Side(int corner, int way) => (corner >> way & 1) == 0 ? -1 : 1;

    public IEnumerable<(Vec2 From, Vec2 To)> Edges()
    {
        for (int i = 0; i < Ends; i++)
            for (int way = 0; way < Ways; way++)
                if ((i >> way & 1) == 0) yield return (Corners[i], Corners[i | 1 << way]);
    }

    public (float Low, float High)? Column(Vec2 off) => Column(off, 0) ?? Column(off, Edge);

    (float Low, float High)? Column(Vec2 off, float edge)
    {
        var at = new Vector3((float)off.X, 0, (float)-off.Z);
        float low = float.MinValue, high = float.MaxValue;
        return Between(Vector3.Dot(at, _across), _across.Y, _half.X + edge, ref low, ref high)
            && Between(Vector3.Dot(at, _up), _up.Y, _half.Y + edge, ref low, ref high)
            && Between(Vector3.Dot(at, _along), _along.Y, _half.Z + edge, ref low, ref high)
            ? (Math.Clamp(low, -Rise, Rise), Math.Clamp(high, -Rise, Rise)) : null;
    }

    static bool Between(float from, float climb, float half, ref float low, ref float high)
    {
        if (Math.Abs(climb) < Flat) return Math.Abs(from) <= half;
        float a = (-half - from) / climb, b = (half - from) / climb;
        low = Math.Max(low, Math.Min(a, b));
        high = Math.Min(high, Math.Max(a, b));
        return low <= high;
    }
}
