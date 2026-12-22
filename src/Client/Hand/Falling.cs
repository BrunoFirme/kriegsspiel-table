using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public sealed class Falling<T> where T : class, ITablePiece
{
    const double Drops = 0.005;

    readonly Footing<T> _footing;
    readonly Func<Vec2, double, IEnumerable<T>> _around;
    readonly Func<string, string, T?> _node;
    readonly Func<string, bool> _interactive;
    readonly Func<IEnumerable<T>> _raised;

    readonly record struct Leaving(T Node, Vec2? To, double Rot, double Y = 0, ITablePiece? As = null, bool Stays = false);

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
        if (raised.Count == 0 && !leaving.Any(l => l.Y > 0)) return c;
        var left = new Dictionary<T, Leaving>();
        foreach (var l in leaving) left[l.Node] = l with { As = l.As ?? left.GetValueOrDefault(l.Node).As };
        var ride = new Ride(this, left);
        foreach (var n in ByDepth(left.Keys)) ride.Carry(n);
        ride.Join(raised);
        List<Command> sent = [.. ByDepth(ride.Sent).Select(ride.Move), .. Falls(raised, ride)];
        if (sent.Count == 0) return c;
        var items = c is Batch b ? new List<Command>(b.Items) : new List<Command> { c };
        items.AddRange(sent);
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
            case SetScale z when _node(z.Layer, z.Id) is { } n:
                into.Add(InPlace(n, into) with { As = Reshaped.Sized(n, z) });
                break;
            case TiltPiece t when _node(t.Layer, t.Id) is { } n:
                into.Add(InPlace(n, into) with { As = Reshaped.Tilted(n, t) });
                break;
            case DeletePiece d when _node(d.Layer, d.Id) is { } n:
                into.Add(new Leaving(n, null, 0));
                break;
            case Stow s when _node(s.Layer, s.Id) is { } n:
                into.Add(new Leaving(n, null, 0));
                break;
        }
    }

    static Leaving InPlace(T n, List<Leaving> before)
    {
        int at = before.FindLastIndex(l => l.Node == n);
        return at >= 0 ? before[at] : new Leaving(n, n.Piece.Pos, n.Piece.RotDeg, n.Piece.Y, Stays: true);
    }

    static double Grew(T under, ITablePiece now, T on)
    {
        var p = under.Piece;
        var middle = Footing<T>.Middle(on, on.Piece.Pos, on.Piece.RotDeg);
        return middle.Max(q => now.RiseAt(q, p.Pos, p.RotDeg)) - middle.Max(q => under.RiseAt(q, p.Pos, p.RotDeg)) ?? now.Thickness - under.Thickness;
    }

    sealed class Ride(Falling<T> falling, Dictionary<T, Leaving> left)
    {
        public Dictionary<T, Leaving> Moving { get; } = new(left);
        public HashSet<T> Sent { get; } = new();
        readonly Dictionary<T, double> _grown = new();
        Waiting? _waiting;

        public bool Away(T n) => Moving.TryGetValue(n, out var went) && went.To == null;

        public MovePiece Move(T n) => Moving[n] is var by && by.Node == n ? Now(n, by.To!.Value, by.Rot, by.Y) : falling.Along(n, by, _grown.GetValueOrDefault(n));

        public void Carry(T carrier)
        {
            if (Away(carrier)) return;
            falling.WithAttached(carrier, n => n == carrier || Take(n, carrier, told: left[carrier].As != null));
        }

        public void Join(List<T> raised)
        {
            _waiting = new Waiting(Numbered(raised.Where(n => falling.Free(n) && n.Piece.Timed == null)), n => n.Piece.Y);
            _waiting.AskAround(Moving.Keys, falling._around);
            while (_waiting.Next() is { } n)
            {
                if (Moving.TryGetValue(n, out var own) && !(own.Stays && own.Node == n)) continue;
                var on = falling._around(n.Piece.Pos, n.SurfaceReach).Where(u => u != n && Moving.TryGetValue(u, out var by) && by.To != null && (!u.Piece.NotSticky || by.As != null)).ToList();
                var under = on.FirstOrDefault(u => falling._footing.RestsOn(n, u)) ?? (on.Count > 1 && falling._footing.HeldBy(n, on) ? on.First(u => falling._footing.Against(n, u)) : null);
                if (under == null) continue;
                double grew = Grew(under, n);
                falling.WithAttached(n, r => Take(r, under, told: r == n, grew));
            }
        }

        double Grew(T under, T on) => _grown.GetValueOrDefault(under) + (Moving[under] is { As: { } now } by && by.Node == under ? Falling<T>.Grew(under, now, on) : 0);

        bool Take(T n, T with, bool told, double? grew = null)
        {
            var by = Moving[with];
            double higher = grew ?? Grew(with, n);
            if (!Moving.TryGetValue(n, out var own))
            {
                Moving[n] = by;
                _grown[n] = higher;
                _waiting?.AskAround([n], falling._around);
            }
            else if (own.Node != n || own.To == null) return false;
            else if (own.Stays)
            {
                var to = falling.Along(n, by, higher);
                var rode = own with { To = to.Pos, Rot = to.RotDeg, Y = to.Y, Stays = false };
                foreach (var r in Moving.Where(m => m.Value.Node == n).Select(m => m.Key).ToList()) Moving[r] = rode;
            }
            if (told || own.Node != null) Sent.Add(n);
            return own.Node == null || own.Stays;
        }
    }

    MovePiece Along(T n, Leaving by, double grew)
    {
        var (from, to, turned) = (by.Node.Piece.Pos, by.To!.Value, by.Rot - by.Node.Piece.RotDeg);
        double rose = _footing.AbsoluteY(by.Node, to, by.Rot, by.Y) - _footing.AbsoluteY(by.Node, from, by.Node.Piece.RotDeg, by.Node.Piece.Y);
        return new MovePiece
        {
            Layer = n.Layer, Id = n.Piece.Id, Pos = Riders.Along(n.Piece.Pos, from, to, turned), RotDeg = n.Piece.NoTurn ? n.Piece.RotDeg : Angles.Norm360(n.Piece.RotDeg + turned),
            Stack = n.Piece.Stack, Y = Math.Max(0, n.Piece.Y + rose + grew),
        };
    }

    sealed class Waiting(Dictionary<T, int> order, Func<T, double> height)
    {
        readonly PriorityQueue<T, (double, int)> _queue = new();
        readonly Dictionary<T, (double, int)> _places = new();
        readonly HashSet<T> _asked = new();
        (double, int) _reached = (double.NegativeInfinity, -1);
        bool _all;

        public void AskAround(IReadOnlyCollection<T> moved, Func<Vec2, double, IEnumerable<T>> around)
        {
            if (_all) return;
            if (_all = moved.Count > order.Count)
            {
                foreach (var n in order.Keys) Ask(n);
                return;
            }
            foreach (var u in moved)
                foreach (var n in around(u.Piece.Pos, u.SurfaceReach)) if (Footing<T>.Reaches(n, u)) Ask(n);
        }

        public void Ask(T n)
        {
            if (!order.ContainsKey(n) || !_asked.Add(n)) return;
            var place = PlaceOf(n);
            if (place.CompareTo(_reached) > 0) _queue.Enqueue(n, place);
        }

        public (double, int) PlaceOf(T n)
        {
            if (!_places.TryGetValue(n, out var place)) _places[n] = place = (height(n), order.GetValueOrDefault(n));
            return place;
        }

        public T? Next() => _queue.TryDequeue(out var n, out _reached) ? n : null;
    }

    static Dictionary<T, int> Numbered(IEnumerable<T> nodes)
    {
        var order = new Dictionary<T, int>();
        foreach (var n in nodes) order.TryAdd(n, order.Count);
        return order;
    }

    IEnumerable<Command> Falls(List<T> raised, Ride ride)
    {
        var moving = ride.Moving;
        var at = new Dictionary<T, MovePiece>();
        var gone = moving.Keys.ToHashSet();
        var landed = new LandedPieces();
        var lowered = moving.Where(m => m.Key == m.Value.Node && m.Value.As != null).Select(m => m.Key).ToHashSet();
        var rode = new List<T>();
        foreach (var (n, by) in moving)
        {
            if (by.To == null) continue;
            var to = at[n] = ride.Move(n);
            var form = n == by.Node ? by.As : null;
            double y = _footing.AbsoluteY(form ?? n, to.Pos, to.RotDeg, to.Y);
            landed[n] = new Landed(to.Pos, to.RotDeg, y, form);
            if (to.Y > 0 && Free(n)) rode.Add(n);
        }
        var order = Numbered(raised.Where(n => !moving.ContainsKey(n) && Free(n)).Concat(rode));
        var fell = new HashSet<T>();
        var let = moving.Keys.Where(ride.Away).SelectMany(Children).ToHashSet();
        MovePiece At(T n) => at.GetValueOrDefault(n) ?? Now(n);
        double Height(T n)
        {
            var m = At(n);
            return _footing.AbsoluteY(n, m.Pos, m.RotDeg, m.Y);
        }
        bool Left(T n, List<T> near) => moving.TryGetValue(n, out var by)
            ? by.Node != n || near.Any(u => lowered.Contains(u) || RodeFromUnder(n, u))
            : let.Contains(n) || near.Any(u => gone.Contains(u) && LeftBy(n, u));
        var waiting = new Waiting(order, Height);
        for (int again = 0; again < Footing<T>.MostPasses; again++)
        {
            var last = lowered.ToHashSet();
            if (again > 0) lowered.Clear();
            waiting = new Waiting(order, Height);
            foreach (var n in again == 0 ? rode.Concat(let) : rode) waiting.Ask(n);
            waiting.AskAround(again == 0 ? gone.ToHashSet() : last, _around);
            while (waiting.Next() is { } n)
            {
                var near = _around(At(n).Pos, n.SurfaceReach).Concat(landed.Near(At(n).Pos, n.SurfaceReach).Select(l => (T)l.Piece)).Distinct().ToList();
                if (!(again == 0 ? Left(n, near) : near.Any(u => last.Contains(u) || lowered.Contains(u))) || near.Any(u => !ride.Away(u) && Carries(u, n))) continue;
                Settle(n);
            }
            if (lowered.Count == 0) break;
        }
        foreach (var n in fell.ToList()) WithLoose(n, false);
        return ByDepth(fell).Select(At);

        bool RodeFromUnder(T n, T u) =>
            moving.TryGetValue(u, out var by) && by.Node != u && by.Node != n && _footing.Bears(u, n, at[n].Pos, at[n].RotDeg, at[n].Y);

        void Settle(T n)
        {
            var to = At(n);
            var form = landed.Of(n)?.As ?? n;
            double y = _footing.AbsoluteY(form, to.Pos, to.RotDeg, to.Y);
            double stored = _footing.Stored(form, to.Pos, to.RotDeg, _footing.Settled(form, to.Pos, to.RotDeg, y, gone, landed), gone, landed);
            double drop = y - _footing.AbsoluteY(form, to.Pos, to.RotDeg, stored);
            if (drop <= Drops) return;
            Lower(n, drop);
            at[n] = Now(n, to.Pos, to.RotDeg, stored);
            fell.Add(n);
        }

        bool Carries(T carrier, T n) => moving.ContainsKey(carrier) == moving.ContainsKey(n) && Holds(carrier, n);

        void WithLoose(T n, bool loose)
        {
            foreach (var child in Children(n))
            {
                if (ride.Away(child)) continue;
                bool apart = loose || !Carries(n, child);
                if (apart) fell.Add(child);
                WithLoose(child, apart);
            }
        }

        void Lower(T n, double by)
        {
            waiting.PlaceOf(n);
            var was = landed.Of(n) ?? new Landed(n.Piece.Pos, n.Piece.RotDeg, _footing.Own(n));
            landed[n] = was with { Base = was.Base - by };
            gone.Add(n);
            lowered.Add(n);
            at[n] = At(n) is var to && (at.ContainsKey(n) || order.ContainsKey(n)) ? Now(n, to.Pos, to.RotDeg, Math.Max(0, to.Y - by)) : to;
            waiting.AskAround([n], _around);
            foreach (var child in Children(n)) if (!ride.Away(child) && Carries(n, child)) Lower(child, by);
        }
    }

    IEnumerable<T> Children(T n)
    {
        foreach (var id in n.Piece.Attached ?? []) if (id != null && _node(n.Layer, id) is { } child) yield return child;
    }

    static MovePiece Now(T n) => Now(n, n.Piece.Pos, n.Piece.RotDeg, n.Piece.Y);

    static MovePiece Now(T n, Vec2 pos, double rot, double y) => new() { Layer = n.Layer, Id = n.Piece.Id, Pos = pos, RotDeg = rot, Stack = n.Piece.Stack, Y = y };

    bool Holds(T carrier, T n) => n.Piece.Id is var id && carrier.Piece.Attached?.Contains(id) == true && _footing.Own(n) > _footing.Own(carrier) - Drops;

    bool LeftBy(T n, T under) =>
        _footing.Meets(n, under) && (_footing.Own(under) < _footing.Own(n) || _footing.Against(n, under));

    IEnumerable<T> ByDepth(IReadOnlyCollection<T> nodes)
    {
        var under = new Dictionary<T, int>();
        foreach (var n in nodes) Depth(n, 0);
        return nodes.OrderBy(n => under[n]);

        void Depth(T n, int at)
        {
            if (under.TryGetValue(n, out int was) && was >= at) return;
            under[n] = at;
            foreach (var id in n.Piece.Attached ?? [])
                if (id != null && _node(n.Layer, id) is { } child) Depth(child, at + 1);
        }
    }

    void WithAttached(T n, Func<T, bool> take)
    {
        if (!take(n)) return;
        foreach (var id in n.Piece.Attached ?? [])
            if (id != null && _node(n.Layer, id) is { } child) WithAttached(child, take);
    }

    bool Free(T n) => !n.Piece.Locked && !n.Piece.PassesThrough && !n.IsDie && !n.IsEffect && !n.Away && _interactive(n.Layer);
}
