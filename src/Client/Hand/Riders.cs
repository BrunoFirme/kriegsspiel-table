using KTable.Core.Model;

namespace KTable.Client.Hand;

public static class Riders
{
    public static Vec2 Along(Vec2 at, Vec2 from, Vec2 to, double turnedDeg)
    {
        var off = at - from;
        double rad = -turnedDeg * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        return to + new Vec2(off.X * cos - off.Z * sin, off.X * sin + off.Z * cos);
    }

    public static List<(T Piece, T Under)> With<T>(IEnumerable<T> taken, Footing<T> footing, Func<T, IEnumerable<T>> near, Func<string, string, T?> node, Func<T, bool> may, bool stacked)
        where T : class, ITablePiece
    {
        var with = new List<(T, T)>();
        var all = taken.ToHashSet();
        var bearing = new HashSet<T>();
        var next = new Queue<T>(all);
        void Take(T n, T under)
        {
            if (!all.Add(n)) return;
            with.Add((n, under));
            next.Enqueue(n);
        }
        while (next.TryDequeue(out var u))
        {
            foreach (var id in u.Piece.Attached ?? [])
                if (id != null && node(u.Layer, id) is { } child && may(child)) Take(child, u);
            if (!stacked || u.Piece.NotSticky) continue;
            bearing.Add(u);
            foreach (var n in near(u).Where(n => n.Piece.Y > 0 && !all.Contains(n) && !n.Piece.Locked && may(n)).OrderBy(n => n.Piece.Y).ToList())
                if (footing.RestsOn(n, u) || footing.Against(n, u) && footing.HeldBy(n, bearing)) Take(n, u);
        }
        return with;
    }

    public static void Seat<T>(List<HeldPiece<T>> held, Footing<T> footing) where T : class, ITablePiece
    {
        var holders = new Dictionary<string, HeldPiece<T>>();
        foreach (var u in held)
            foreach (var id in u.Node.Piece.Attached) holders.TryAdd(id, u);
        HeldByPlace<T>? places = null;
        foreach (var h in held)
        {
            if (h.Parent != null) continue;
            var under = holders.TryGetValue(h.Node.Piece.Id, out var a) && !Carries(h, a) && footing.Own(h.Node) > footing.Own(a.Node) - Below ? a
                : h.Node.Piece.Y > 0 ? (places ??= new HeldByPlace<T>(held)).FirstReaching(h, u => !Carries(h, u) && footing.RestsOn(h.Node, u.Node)) : null;
            if (under == null) continue;
            h.Parent = under;
            h.Lift = (float)Math.Max(0, footing.Own(h.Node) - footing.Own(under.Node));
        }
    }

    public static void Join<T>(List<HeldPiece<T>> held, Footing<T> footing) where T : class, ITablePiece
    {
        if (held.Count < 2 || !held.Any(h => h.Node.Piece.Y > 0 || Leans(h))) return;
        var places = new HeldByPlace<T>(held);
        var low = held.ToDictionary(h => h, h => footing.Own(h.Node));
        foreach (var h in held.Where(h => !h.Node.Piece.Flies && (h.Node.Piece.Y > 0 || Leans(h))).OrderBy(h => low[h]))
        {
            var beneath = new List<(HeldPiece<T> On, double Level)>();
            foreach (var u in places.Near(h))
            {
                if (u.Node.Piece.Flies || footing.Beneath(h.Node, u.Node) is not { } level) continue;
                if (low[u] <= low[h] - Below) beneath.Add((u, level));
                else if ((Leans(u) || Leans(h)) && footing.Touches(h.Node, level)) Tie(h, u);
            }
            if (h.Node.Piece.Y > 0) Stand(h, beneath, low, footing);
        }
        Level(held, low, footing);
    }

    static bool Leans<T>(HeldPiece<T> h) where T : class, ITablePiece => h.Node.Leans(h.Node.Piece.RotDeg) != null;

    static void Stand<T>(HeldPiece<T> h, List<(HeldPiece<T> On, double Level)> beneath, Dictionary<HeldPiece<T>, double> low, Footing<T> footing) where T : class, ITablePiece
    {
        var borne = beneath.Where(b => footing.Touches(h.Node, b.Level)).ToList();
        if (borne.Count == 0) borne = beneath.Where(b => b.Level > low[h]).ToList();
        foreach (var (on, _) in borne) h.Stands.Add((on, (float)(low[h] - low[on])));
        if (borne.Count == 0 && footing.SettledOn(h.Node, beneath.Select(b => b.On.Node)) is { } level)
        {
            borne = beneath.Where(b => Footing<T>.Touching(level, b.Level)).ToList();
            foreach (var (on, at) in borne) h.Stands.Add((on, (float)(at - low[on])));
        }
        if (h.Parent == null && h.Lead == null && borne.Select(b => b.On).FirstOrDefault(on => on.Whole != h) is { } first) (h.Parent, h.Lift) = (first, h.Stands.First(s => s.On == first).Lift);
        foreach (var (on, _) in borne) Tie(h, on);
    }

    static void Tie<T>(HeldPiece<T> h, HeldPiece<T> on) where T : class, ITablePiece
    {
        if (on.Whole is var there && h.Whole is var here && there != here) here.Lead = there;
    }

    const double Below = 0.005;

    static void Level<T>(List<HeldPiece<T>> held, Dictionary<HeldPiece<T>, double> low, Footing<T> footing) where T : class, ITablePiece
    {
        foreach (var whole in held.Where(h => h.Parent == null).GroupBy(h => h.Whole))
        {
            var bases = whole.ToList();
            if (bases.Count < 2) continue;
            var over = bases.Select(b => low[b] - footing.GroundUnder(b.Node, b.Node.Piece.Pos, b.Node.Piece.RotDeg)).ToList();
            for (int i = 0; i < bases.Count; i++) bases[i].Lift = (float)(over[i] - over.Min());
        }
    }

    public static void Part<T>(IEnumerable<HeldPiece<T>> held) where T : class
    {
        foreach (var h in held)
        {
            h.Stands = h.Parent == null ? [] : [(h.Parent, h.Lift)];
            if (h.Parent == null) (h.Lead, h.Lift) = (null, 0);
        }
    }

    public static List<HeldPiece<ITablePiece>> As<T>(List<HeldPiece<T>> held, Func<T, ITablePiece> form) where T : class, ITablePiece
    {
        var now = held.ToDictionary(h => h, h => new HeldPiece<ITablePiece> { Node = form(h.Node), Layer = h.Layer, Id = h.Id, Offset = h.Offset, Rot = h.Rot });
        float Grown(HeldPiece<T> on, float lift)
        {
            if (now[on].Node is not Reshaped shape) return lift;
            float was = High(on.Node), high = High(shape);
            return lift > was ? high + lift - was : was > 0 ? lift * high / was : lift;
        }
        foreach (var (h, to) in now)
        {
            if (h.Parent is { } on && now.TryGetValue(on, out var parent)) (to.Parent, to.Lift) = (parent, Grown(on, h.Lift));
            if (h.Lead is { } lead && now.TryGetValue(lead, out var before)) to.Lead = before;
            foreach (var (under, lift) in h.Stands) if (now.TryGetValue(under, out var there)) to.Stands.Add((there, Grown(under, lift)));
        }
        return held.ConvertAll(h => now[h]);
    }

    static float High(ITablePiece n) => n.Leans(n.Piece.RotDeg) is { } lean ? lean.Rise * 2 : n.Thickness;

    sealed class HeldByPlace<T> where T : class, ITablePiece
    {
        const double Cell = 8, FiledWithin = 4 * Cell;
        readonly List<HeldPiece<T>> _held;
        readonly Dictionary<(long, long), List<int>> _cells = new();
        readonly List<int> _wide = new();

        static long CellOf(double at) => (long)Math.Floor(at / Cell);

        public HeldByPlace(List<HeldPiece<T>> held)
        {
            _held = held;
            for (int i = 0; i < held.Count; i++)
            {
                var at = held[i].Node.Piece.Pos;
                double reach = held[i].Node.SurfaceReach;
                if (!(reach <= FiledWithin))
                {
                    _wide.Add(i);
                    continue;
                }
                for (long x = CellOf(at.X - reach); x <= CellOf(at.X + reach); x++)
                    for (long z = CellOf(at.Z - reach); z <= CellOf(at.Z + reach); z++)
                    {
                        if (!_cells.TryGetValue((x, z), out var there)) _cells[(x, z)] = there = new();
                        there.Add(i);
                    }
            }
        }

        public IEnumerable<HeldPiece<T>> Near(HeldPiece<T> h)
        {
            var at = h.Node.Piece.Pos;
            double reach = h.Node.SurfaceReach;
            var found = new SortedSet<int>(_wide);
            if (reach <= FiledWithin)
                for (long x = CellOf(at.X - reach); x <= CellOf(at.X + reach); x++)
                    for (long z = CellOf(at.Z - reach); z <= CellOf(at.Z + reach); z++)
                        found.UnionWith(_cells.GetValueOrDefault((x, z)) ?? []);
            else found.UnionWith(Enumerable.Range(0, _held.Count));
            return found.Select(i => _held[i]).Where(u => u != h && (at - u.Node.Piece.Pos).Length <= reach + u.Node.SurfaceReach);
        }

        public HeldPiece<T>? FirstReaching(HeldPiece<T> h, Func<HeldPiece<T>, bool> holds)
        {
            var at = h.Node.Piece.Pos;
            var here = _cells.GetValueOrDefault((CellOf(at.X), CellOf(at.Z))) ?? [];
            int i = 0, j = 0;
            while (i < here.Count || j < _wide.Count)
            {
                var u = _held[j >= _wide.Count || i < here.Count && here[i] < _wide[j] ? here[i++] : _wide[j++]];
                if ((at - u.Node.Piece.Pos).Length <= u.Node.SurfaceReach && holds(u)) return u;
            }
            return null;
        }
    }

    static bool Carries<T>(HeldPiece<T> h, HeldPiece<T> u) where T : class
    {
        for (var p = u; p != null; p = p.Parent)
            if (p == h) return true;
        return false;
    }
}
