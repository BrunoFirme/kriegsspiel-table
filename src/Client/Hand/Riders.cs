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

    public static void Seat<T>(List<HeldPiece<T>> held, Footing<T> footing) where T : class, ITablePiece
    {
        var holders = new Dictionary<string, HeldPiece<T>>();
        foreach (var u in held)
            foreach (var id in u.Node.Piece.Attached) holders.TryAdd(id, u);
        HeldByPlace<T>? places = null;
        foreach (var h in held)
        {
            if (h.Parent != null) continue;
            var under = holders.TryGetValue(h.Node.Piece.Id, out var a) && !Carries(h, a) ? a
                : h.Node.Piece.Y > 0 ? (places ??= new HeldByPlace<T>(held)).FirstReaching(h, u => !Carries(h, u) && footing.RestsOn(h.Node, u.Node)) : null;
            if (under == null) continue;
            h.Parent = under;
            h.Lift = (float)Math.Max(0, BaseY(footing, h.Node) - BaseY(footing, under.Node));
        }
    }

    public static void Join<T>(List<HeldPiece<T>> held, Footing<T> footing) where T : class, ITablePiece
    {
        var raised = held.Where(h => h.Node.Piece.Y > 0 && !h.Node.Piece.Flies).ToList();
        if (held.Count < 2 || raised.Count == 0) return;
        var places = new HeldByPlace<T>(held);
        var nodes = held.Select(h => h.Node).ToHashSet();
        var low = held.ToDictionary(h => h, h => BaseY(footing, h.Node));
        foreach (var h in raised.OrderBy(h => low[h]))
        {
            HeldPiece<T>? under = null, on = null;
            double top = double.MinValue;
            var carriers = new List<HeldPiece<T>>();
            foreach (var u in places.Near(h))
            {
                if (low[u] > low[h] - Below || u.Node.Piece.Flies || footing.Beneath(h.Node, u.Node) is not { } t) continue;
                if (footing.Touches(h.Node, t)) carriers.Add(u);
                if (t > top) (top, under) = (t, u);
            }
            if (h.Parent == null && h.Lead == null) on = carriers.FirstOrDefault() ?? (under != null && !footing.StandsOnAnother(h.Node, nodes) ? under : null);
            if (on != null && on.Whole != h) (h.Parent, h.Lift) = (on, (float)Math.Max(0, low[h] - low[on]));
            foreach (var u in carriers)
                if (u.Whole is var there && h.Whole is var here && there != here) here.Lead = there;
        }
        Level(held, low, footing);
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
        foreach (var h in held.Where(h => h.Parent == null)) (h.Lead, h.Lift) = (null, 0);
    }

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

    static double BaseY<T>(Footing<T> footing, T n) where T : class, ITablePiece =>
        footing.AbsoluteY(n, n.Piece.Pos, n.Piece.RotDeg, n.Piece.Y);
}
