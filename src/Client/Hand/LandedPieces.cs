using KTable.Core.Model;

namespace KTable.Client.Hand;

public readonly record struct Landed(Vec2 Pos, double Rot, double Base, ITablePiece? As = null);

public sealed class LandedPieces
{
    const double Cell = 8;
    const int CellsAcross = 5;

    readonly Dictionary<ITablePiece, Landed> _at = new();
    readonly Dictionary<(long, long), HashSet<ITablePiece>> _cells = new();
    readonly HashSet<ITablePiece> _wide = new();

    public bool Has(ITablePiece n) => _at.ContainsKey(n);

    public Landed? Of(ITablePiece n) => _at.TryGetValue(n, out var l) ? l : null;

    public Landed this[ITablePiece n]
    {
        set
        {
            if (_at.TryGetValue(n, out var was))
            {
                if (was.Pos == value.Pos && was.As == value.As)
                {
                    _at[n] = value;
                    return;
                }
                File(n, was, there => there.Remove(n));
            }
            _at[n] = value;
            File(n, value, there => there.Add(n));
        }
    }

    public static double ReachOf(ITablePiece n, Landed l) => (l.As ?? n).SurfaceReach;

    static long CellOf(double at) => (long)Math.Floor(at / Cell);

    void File(ITablePiece n, Landed l, Action<HashSet<ITablePiece>> into)
    {
        double reach = ReachOf(n, l);
        if (!(reach * 2 <= Cell * (CellsAcross - 1)))
        {
            into(_wide);
            return;
        }
        for (long x = CellOf(l.Pos.X - reach); x <= CellOf(l.Pos.X + reach); x++)
            for (long z = CellOf(l.Pos.Z - reach); z <= CellOf(l.Pos.Z + reach); z++)
            {
                if (!_cells.TryGetValue((x, z), out var there)) _cells[(x, z)] = there = new();
                into(there);
            }
    }

    public IEnumerable<(ITablePiece Piece, Landed At)> Near(Vec2 at, double radius)
    {
        double across = radius * 2 / Cell;
        if (across * across > _at.Count) return _at.Select(x => (x.Key, x.Value));
        var found = new HashSet<ITablePiece>(_wide);
        for (long x = CellOf(at.X - radius); x <= CellOf(at.X + radius); x++)
            for (long z = CellOf(at.Z - radius); z <= CellOf(at.Z + radius); z++)
                if (_cells.TryGetValue((x, z), out var there)) found.UnionWith(there);
        return found.Select(n => (n, _at[n]));
    }
}
