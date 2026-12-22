using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public sealed class Falling<T> where T : class, ITablePiece
{
    const double Drops = 0.005, Above = 0.005;

    readonly Footing<T> _footing;
    readonly Func<Vec2, double, IEnumerable<T>> _around;
    readonly Func<string, string, T?> _node;
    readonly Func<string, bool> _interactive;
    readonly Func<IEnumerable<T>> _raised;

    readonly record struct Leaving(T Node, Vec2? To, double Rot, double Y = 0);

    public Falling(Footing<T> footing, Func<Vec2, double, IEnumerable<T>> around, Func<string, string, T?> node, Func<string, bool> interactive, Func<IEnumerable<T>> raised)
    {
        _footing = footing;
        _around = around;
        _node = node;
        _interactive = interactive;
        _raised = raised;
    }

    public Command With(Command c)
    {
        var leaving = new List<Leaving>();
        Collect(c, leaving);
        if (leaving.Count == 0) return c;
        var raised = _raised().ToList();
        if (raised.Count == 0) return c;
        var left = new Dictionary<T, Leaving>();
        foreach (var l in leaving) left.TryAdd(l.Node, l);
        var moving = new HashSet<T>();
        foreach (var l in leaving) WithAttached(l.Node, moving);
        var falls = Riding(raised, left, moving);
        falls.AddRange(Falls(raised, left, moving));
        if (falls.Count == 0) return c;
        var items = c is Batch b ? new List<Command>(b.Items) : new List<Command> { c };
        items.AddRange(falls);
        return new Batch { Items = items };
    }

    void Collect(Command c, List<Leaving> into)
    {
        switch (c)
        {
            case Batch b:
                foreach (var i in b.Items) if (i != null) Collect(i, into);
                break;
            case MovePiece m when _node(m.Layer, m.Id) is { } n:
                into.Add(new Leaving(n, m.Pos, m.RotDeg, m.Y));
                break;
            case DeletePiece d when _node(d.Layer, d.Id) is { } n:
                into.Add(new Leaving(n, null, 0));
                break;
            case Stow s when _node(s.Layer, s.Id) is { } n:
                into.Add(new Leaving(n, null, 0));
                break;
        }
    }

    List<Command> Riding(List<T> raised, Dictionary<T, Leaving> left, HashSet<T> moving)
    {
        var rides = new List<Command>();
        var loose = raised.Where(n => !moving.Contains(n) && !n.Placed && n.Piece.Timed == null && _interactive(n.Layer)).OrderBy(n => n.Piece.Y).ToList();
        if (loose.Count == 0) return rides;
        var with = new Dictionary<T, Leaving>();
        foreach (var l in left.Values)
        {
            var load = new HashSet<T>();
            WithAttached(l.Node, load);
            foreach (var n in load) if (n == l.Node || !left.ContainsKey(n)) with.TryAdd(n, l);
        }
        foreach (var n in loose)
        {
            if (moving.Contains(n)) continue;
            var under = _around(n.Piece.Pos, n.SurfaceReach).FirstOrDefault(u => with.TryGetValue(u, out var by) && by.To != null && !u.Piece.NotSticky && _footing.RestsOn(n, u));
            if (under == null) continue;
            var by = with[under];
            rides.Add(Along(n, by));
            var load = new HashSet<T>();
            WithAttached(n, load);
            foreach (var r in load) if (moving.Add(r)) with[r] = by;
        }
        return rides;
    }

    MovePiece Along(T n, Leaving by)
    {
        var (from, to, turned) = (by.Node.Piece.Pos, by.To!.Value, by.Rot - by.Node.Piece.RotDeg);
        double rose = _footing.AbsoluteY(by.Node, to, by.Rot, by.Y) - _footing.AbsoluteY(by.Node, from, by.Node.Piece.RotDeg, by.Node.Piece.Y);
        return new MovePiece
        {
            Layer = n.Layer, Id = n.Piece.Id, Pos = Riders.Along(n.Piece.Pos, from, to, turned), RotDeg = n.Piece.NoTurn ? n.Piece.RotDeg : Angles.Norm360(n.Piece.RotDeg + turned),
            Stack = n.Piece.Stack, Y = Math.Max(0, n.Piece.Y + rose),
        };
    }

    List<Command> Falls(List<T> raised, Dictionary<T, Leaving> left, HashSet<T> moving)
    {
        var falls = new List<Command>();
        var aside = new List<T>();
        foreach (var n in raised)
        {
            if (moving.Contains(n) || !LeftInTheAir(n, left)) continue;
            aside.Clear();
            aside.Add(n);
            moving.Add(n);
            foreach (var o in _around(n.Piece.Pos, n.SurfaceReach))
                if (o.Piece.Y >= n.Piece.Y - Above && moving.Add(o)) aside.Add(o);
            var (_, y) = _footing.Rest(n, n.Piece.Pos, n.Piece.RotDeg, moving, slide: false);
            double stored = _footing.Stored(n, n.Piece.Pos, n.Piece.RotDeg, y, moving);
            foreach (var o in aside) moving.Remove(o);
            double drop = n.Piece.Y - _footing.AbsoluteY(n, n.Piece.Pos, n.Piece.RotDeg, stored);
            if (drop <= Drops) continue;
            Lower(n, stored, drop, moving, falls);
        }
        return falls;
    }

    bool LeftInTheAir(T n, Dictionary<T, Leaving> left)
    {
        foreach (var under in _around(n.Piece.Pos, n.SurfaceReach))
        {
            if (!left.TryGetValue(under, out var l) || !CanFall(n, under)) continue;
            if (n.Piece.Y <= _footing.AbsoluteY(under, under.Piece.Pos, under.Piece.RotDeg, under.Piece.Y) + Above) continue;
            if ((n.Piece.Pos - under.Piece.Pos).Length > under.SurfaceReach + n.SurfaceReach) continue;
            if (l.To is { } to && under.ContainsAt(n.Piece.Pos, to, l.Rot)) continue;
            return true;
        }
        return false;
    }

    void Lower(T n, double y, double drop, HashSet<T> moving, List<Command> falls)
    {
        var riders = _footing.RestingOn(n, _around(n.Piece.Pos, n.SurfaceReach), _interactive);
        WithAttached(n, moving);
        falls.Add(new MovePiece { Layer = n.Layer, Id = n.Piece.Id, Pos = n.Piece.Pos, RotDeg = n.Piece.RotDeg, Stack = n.Piece.Stack, Y = Math.Max(0, y) });
        foreach (var r in riders)
            if (!moving.Contains(r) && CanFall(r, n)) Lower(r, r.Piece.Y - drop, drop, moving, falls);
    }

    void WithAttached(T n, HashSet<T> moving)
    {
        if (!moving.Add(n)) return;
        foreach (var id in n.Piece.Attached ?? [])
            if (id != null && _node(n.Layer, id) is { } child) WithAttached(child, moving);
    }

    bool CanFall(T n, T under) =>
        n.Layer == under.Layer && n.Piece.Y > 0 && !n.Piece.Locked && !n.Piece.PassesThrough && !n.IsDie && !n.IsEffect && !n.Placed && _interactive(n.Layer);
}
