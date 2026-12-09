using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace KTable.Core.Model;

public sealed class FortGrounds(long mostCells = FortGrounds.MostCells)
{
    public const long MostCells = 6_000_000;
    const int KeyBytes = 16, DigestBytes = 32;

    sealed record Kept(Guid Key, float[] Raised, float[] Cut);

    readonly List<Kept> _kept = new();
    readonly object _gate = new();

    public long Recalled { get; private set; }

    public int Count
    {
        get { lock (_gate) return _kept.Count; }
    }

    internal static Guid Key(ReliefGrid grid, Forts.Body body, float[] raised, float[] cut, int cols, int rows, CellBox box, ReadOnlySpan<double> fitted)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Numbers(ReadOnlySpan<double> values) => hash.AppendData(MemoryMarshal.AsBytes(values));
        void Ring(IReadOnlyList<Spot> ring)
        {
            Numbers([ring.Count]);
            foreach (var at in ring) Numbers([at.X, at.Y]);
        }
        Numbers(fitted);
        Numbers([cols, rows, box.X0, box.Y0, box.X1, box.Y1, grid.Cols, grid.Rows]);
        var p = body.P;
        Numbers([p.Crest, p.Talus, p.Scarp, p.Wide, p.Way, p.Glacis, p.High, p.Deep, p.Lip, p.Outwork, body.Blend, body.GateHalf, body.Level ? 1 : 0, body.Whole ? 1 : 0, body.Crag ? 1 : 0]);
        Ring(body.Trace);
        Numbers([body.Ravelins.Count]);
        foreach (var ravelin in body.Ravelins) Ring(ravelin);
        Numbers([body.Gates.Count]);
        foreach (var (from, to) in body.Gates) Numbers([from.X, from.Y, to.X, to.Y]);
        double acrossPerCell = (grid.Cols - 1) / (double)Math.Max(1, cols - 1), downPerCell = (grid.Rows - 1) / (double)Math.Max(1, rows - 1);
        int left = Math.Max(0, (int)(box.X0 * acrossPerCell) - 1), right = Math.Min(grid.Cols - 1, (int)Math.Ceiling(box.X1 * acrossPerCell) + 1);
        int top = Math.Max(0, (int)(box.Y0 * downPerCell) - 1), bottom = Math.Min(grid.Rows - 1, (int)Math.Ceiling(box.Y1 * downPerCell) + 1);
        for (int y = top; y <= bottom; y++) hash.AppendData(MemoryMarshal.AsBytes(grid.H.AsSpan(y * grid.Cols + left, right - left + 1)));
        for (int y = box.Y0; y <= box.Y1; y++)
        {
            hash.AppendData(MemoryMarshal.AsBytes(raised.AsSpan(y * cols + box.X0, box.Width)));
            hash.AppendData(MemoryMarshal.AsBytes(cut.AsSpan(y * cols + box.X0, box.Width)));
        }
        Span<byte> digest = stackalloc byte[DigestBytes];
        hash.GetHashAndReset(digest);
        return new Guid(digest[..KeyBytes]);
    }

    internal bool Recall(Guid key, float[] raised, float[] cut, int cols, CellBox box)
    {
        Kept? found;
        lock (_gate)
        {
            int at = _kept.FindIndex(k => k.Key == key);
            if (at < 0 || _kept[at].Raised.Length != box.Width * box.Height) return false;
            found = _kept[at];
            _kept.RemoveAt(at);
            _kept.Add(found);
            Recalled++;
        }
        for (int y = box.Y0; y <= box.Y1; y++)
        {
            Array.Copy(found.Raised, (y - box.Y0) * box.Width, raised, y * cols + box.X0, box.Width);
            Array.Copy(found.Cut, (y - box.Y0) * box.Width, cut, y * cols + box.X0, box.Width);
        }
        return true;
    }

    internal void Keep(Guid key, float[] raised, float[] cut, int cols, CellBox box)
    {
        long cells = (long)box.Width * box.Height;
        if (cells > mostCells) return;
        var (up, down) = (new float[cells], new float[cells]);
        for (int y = box.Y0; y <= box.Y1; y++)
        {
            Array.Copy(raised, y * cols + box.X0, up, (y - box.Y0) * box.Width, box.Width);
            Array.Copy(cut, y * cols + box.X0, down, (y - box.Y0) * box.Width, box.Width);
        }
        lock (_gate)
        {
            _kept.RemoveAll(k => k.Key == key);
            _kept.Add(new Kept(key, up, down));
            long held = _kept.Sum(k => (long)k.Raised.Length);
            while (held > mostCells && _kept.Count > 1)
            {
                held -= _kept[0].Raised.Length;
                _kept.RemoveAt(0);
            }
        }
    }
}
