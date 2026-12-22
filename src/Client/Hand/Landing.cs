using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public sealed class Landing<T> where T : class, ITablePiece
{
    readonly Footing<T> _footing;
    readonly HashSet<HeldPiece<T>> _held;
    readonly ILookup<HeldPiece<T>, HeldPiece<T>> _bases;
    readonly Vec2 _cursor;
    readonly HashSet<T> _moving;
    readonly IReadOnlyDictionary<T, Landed>? _others;
    readonly bool _slide;
    readonly Dictionary<HeldPiece<T>, (Vec2 pos, double y, Vec2 slid)> _landed = new();

    public Landing(Footing<T> footing, List<HeldPiece<T>> held, Vec2 cursor, int slideAtMost, HashSet<T>? moving = null, IReadOnlyDictionary<T, Landed>? landed = null)
    {
        _footing = footing;
        _held = held.ToHashSet();
        _bases = held.Where(IsBase).ToLookup(h => h.Whole);
        _cursor = cursor;
        _moving = moving ?? held.Select(h => h.Node).ToHashSet();
        _others = landed;
        _slide = held.Count <= slideAtMost;
    }

    bool IsBase(HeldPiece<T> h) => h.Parent == null || !_held.Contains(h.Parent);

    bool Several(HeldPiece<T> h) => _bases[h.Whole].Skip(1).Any();

    void LandTogether(List<HeldPiece<T>> bases)
    {
        double Ground(HeldPiece<T> b) => _footing.GroundUnder(b.Node, _cursor + b.Offset, b.Rot);
        double rise = bases.Max(b => _footing.Rest(b.Node, _cursor + b.Offset, b.Rot, _moving, slide: false, _others).y - Ground(b) - b.Lift);
        foreach (var b in bases) _landed[b] = (_cursor + b.Offset, Ground(b) + Math.Max(0, rise + b.Lift), default);
    }

    public (Vec2 pos, double y, Vec2 slid) Land(HeldPiece<T> h)
    {
        if (_landed.TryGetValue(h, out var done)) return done;
        var hand = _cursor + h.Offset;
        (Vec2, double, Vec2) r;
        if (!IsBase(h))
        {
            var under = Land(h.Parent!);
            r = (hand + under.slid, under.y + h.Lift, under.slid);
        }
        else if (Several(h))
        {
            LandTogether(_bases[h.Whole].ToList());
            return _landed[h];
        }
        else
        {
            var (p, y) = _footing.Rest(h.Node, hand, h.Rot, _moving, _slide, _others);
            r = (p, y, p - hand);
        }
        return _landed[h] = r;
    }

    public MovePiece Move(HeldPiece<T> h)
    {
        var (pos, y, _) = Land(h);
        if (IsBase(h))
            y = !Several(h) ? _footing.Stored(h.Node, pos, h.Rot, y, _moving, _others)
                : y <= _footing.GroundUnder(h.Node, pos, h.Rot) + Footing<T>.Settle ? 0 : y;
        return new MovePiece { Layer = h.Node.Layer, Id = h.Node.Piece.Id, Pos = pos, RotDeg = Angles.Norm360(h.Rot), Stack = 0, Y = y };
    }

    public static List<Command> ParentsFirst(List<(T n, MovePiece m)> moved, IEnumerable<PieceInstance> layer)
    {
        var parents = PieceTree.Parents(layer);
        return moved.OrderBy(x => PieceTree.Depth(parents, x.n.Piece.Id)).Select(x => (Command)x.m).ToList();
    }
}

public static class Angles
{
    public static double Norm360(double d) { d %= 360; return d < 0 ? d + 360 : d; }
}
