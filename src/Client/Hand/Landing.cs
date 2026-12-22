using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public class Landing<T, N> where T : class, ITablePiece where N : class, ITablePiece
{
    readonly Footing<T> _footing;
    readonly HashSet<HeldPiece<N>> _held;
    readonly HashSet<HeldPiece<N>> _several;
    readonly Dictionary<string, HeldPiece<N>> _holders = new();
    readonly Vec2 _cursor;
    readonly HashSet<T> _moving;
    readonly LandedPieces? _others;
    readonly bool _slide;
    readonly Dictionary<HeldPiece<N>, (Vec2 pos, double y, Vec2 slid, bool borne)> _landed = new();
    readonly Dictionary<HeldPiece<N>, double> _raised = new();

    public Landing(Footing<T> footing, List<HeldPiece<N>> held, Vec2 cursor, int slideAtMost, HashSet<T> moving, LandedPieces? landed = null)
    {
        _footing = footing;
        _held = held.ToHashSet();
        _several = held.Where(IsBase).GroupBy(h => h.Whole).Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet();
        foreach (var h in held)
            foreach (var id in h.Node.Piece.Attached ?? []) if (id != null) _holders.TryAdd(id, h);
        _cursor = cursor;
        _moving = moving;
        _others = landed;
        _slide = held.Count <= slideAtMost;
    }

    bool IsBase(HeldPiece<N> h) => h.Parent == null || !_held.Contains(h.Parent);

    bool Fixed(HeldPiece<N> h) => !IsBase(h) && _holders.GetValueOrDefault(h.Node.Piece.Id) == h.Parent;

    (Vec2 pos, double y, Vec2 slid, bool borne) Land(HeldPiece<N> h)
    {
        if (_landed.TryGetValue(h, out var done)) return done;
        var hand = _cursor + h.Offset;
        _landed[h] = (hand, _footing.GroundUnder(h.Node, hand, h.Rot), default, false);
        if (Fixed(h) && Land(h.Parent!) is var holder) return _landed[h] = (hand + holder.slid, holder.y + h.Lift, holder.slid, true);
        bool on = IsBase(h);
        var slid = on ? default : Land(h.Parent!).slid;
        var (pos, y) = _footing.Rest(h.Node, hand + slid, h.Rot, _moving, slide: on && _slide && !_several.Contains(h.Whole), _others);
        bool borne = false;
        foreach (var (under, lift) in Under(h))
            if (Land(under).y + lift is var high && high >= y - Footing<T>.Settle) (y, borne) = (Math.Max(y, high), true);
        return _landed[h] = (pos, y, pos - hand, borne);
    }

    IEnumerable<(HeldPiece<N> On, float Lift)> Under(HeldPiece<N> h) =>
        h.Stands.Count > 0 ? h.Stands.Where(s => _held.Contains(s.On)) : IsBase(h) ? [] : [(h.Parent!, h.Lift)];

    Dictionary<(string Layer, string Id), HeldPiece<N>>? _named;

    public MovePiece Move(string layer, string id) => Move((_named ??= _held.ToDictionary(h => (h.Layer, h.Id)))[(layer, id)]);

    void Settle()
    {
        foreach (var h in _held)
        {
            var (pos, y, _, borne) = Land(h);
            _raised[h] = borne ? y : _footing.Stored(h.Node, pos, h.Rot, y, _moving, _others);
        }
        if (_held.Count < 2 || !_landed.Values.Any(l => l.borne)) return;
        var landed = new LandedPieces();
        double BaseOf(HeldPiece<N> h) => _footing.AbsoluteY(h.Node, _landed[h].pos, h.Rot, _raised[h]);
        foreach (var h in _held) landed[h.Node] = new Landed(_landed[h].pos, h.Rot, BaseOf(h));
        var fixedTo = _held.Where(Fixed).ToLookup(h => h.Parent!);
        var loose = _held.Where(h => _landed[h].borne && !Fixed(h) && !h.Node.Piece.Flies).ToList();
        bool dropped = true;
        for (int pass = 0; dropped && pass < Footing<T>.MostPasses; pass++)
        {
            dropped = false;
            foreach (var (h, y) in loose.Select(h => (h, BaseOf(h))).OrderBy(x => x.Item2).ToList()) dropped |= Lower(h, y);
        }

        bool Lower(HeldPiece<N> h, double y)
        {
            var pos = _landed[h].pos;
            double lower = _footing.Settled(h.Node, pos, h.Rot, y, _moving, landed, _others), drop = y - lower;
            if (drop <= Drops) return false;
            _raised[h] = lower > _footing.GroundUnder(h.Node, pos, h.Rot) + Footing<T>.Settle ? lower : 0;
            var with = new Stack<HeldPiece<N>>([h]);
            while (with.TryPop(out var o))
            {
                if (o != h) _raised[o] = Math.Max(0, _raised[o] - drop);
                landed[o.Node] = new Landed(_landed[o].pos, o.Rot, BaseOf(o));
                foreach (var child in fixedTo[o]) with.Push(child);
            }
            return true;
        }
    }

    const double Drops = 0.005;

    public MovePiece Move(HeldPiece<N> h)
    {
        if (_raised.Count == 0) Settle();
        var (pos, y) = (_landed[h].pos, _raised[h]);
        return new MovePiece { Layer = h.Node.Layer, Id = h.Node.Piece.Id, Pos = pos, RotDeg = Angles.Norm360(h.Rot), Stack = 0, Y = y };
    }
}

public sealed class Landing<T>(Footing<T> footing, List<HeldPiece<T>> held, Vec2 cursor, int slideAtMost, HashSet<T>? moving = null, LandedPieces? landed = null)
    : Landing<T, T>(footing, held, cursor, slideAtMost, moving ?? held.Select(h => h.Node).ToHashSet(), landed) where T : class, ITablePiece
{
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
