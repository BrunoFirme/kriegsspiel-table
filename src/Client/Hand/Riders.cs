namespace KTable.Client.Hand;

public static class Riders
{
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
