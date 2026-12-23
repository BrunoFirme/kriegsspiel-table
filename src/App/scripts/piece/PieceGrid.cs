using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

sealed class PieceGrid
{
    const float CellSize = 8f;
    readonly Dictionary<(int x, int z), List<PieceNode>> _grid = new();
    readonly Dictionary<(int x, int z), float> _cellReach = new();
    readonly List<PieceNode> _loose = new();
    public int Filings { get; private set; }
    public float LetterReach { get; private set; }

    static (int x, int z) CellAt(double x, double z) => ((int)Math.Floor(x / CellSize), (int)Math.Floor(z / CellSize));
    static readonly (int x, int z) Loose = (int.MinValue, int.MinValue);

    public void Index(PieceNode n)
    {
        var cell = n.IsDie || n.Footprint.Length() > CellSize ? Loose : CellAt(n.Piece.Pos.X, n.Piece.Pos.Z);
        if (n.Cell == cell)
        {
            if (cell != Loose) Reach(cell, n);
            return;
        }
        Deindex(n);
        n.Cell = cell;
        Filings++;
        if (cell == Loose) _loose.Add(n);
        else
        {
            if (!_grid.TryGetValue(cell, out var l)) _grid[cell] = l = new List<PieceNode>();
            l.Add(n);
            Reach(cell, n);
        }
    }

    void Reach((int x, int z) cell, PieceNode n)
    {
        float reach = n.LetteringRange();
        if (reach <= _cellReach.GetValueOrDefault(cell)) return;
        _cellReach[cell] = reach;
        LetterReach = Mathf.Max(LetterReach, reach);
        Filings++;
    }

    public void Forget(PieceNode n) => Deindex(n);

    void Deindex(PieceNode n)
    {
        if (n.Cell is not { } was) return;
        if (was == Loose) _loose.Remove(n);
        else if (_grid.TryGetValue(was, out var l)) l.Remove(n);
        n.Cell = null;
    }

    static IEnumerable<PieceNode> Filed(List<PieceNode> l)
    {
        for (int i = l.Count - 1; i >= 0; i--)
        {
            var n = l[i];
            if (!GodotObject.IsInstanceValid(n))
            {
                l.RemoveAt(i);
                n.Cell = null;
                continue;
            }
            yield return n;
        }
    }

    public IEnumerable<PieceNode> Near(Vec2 p) => Around(p, 0);

    public IEnumerable<PieceNode> Around(Vec2 p, double radius)
    {
        var (x0, z0) = CellAt(p.X - radius, p.Z - radius);
        var (x1, z1) = CellAt(p.X + radius, p.Z + radius);
        for (int x = x0 - 1; x <= x1 + 1; x++)
            for (int z = z0 - 1; z <= z1 + 1; z++)
                if (_grid.TryGetValue((x, z), out var l))
                    foreach (var n in Filed(l)) yield return n;
        foreach (var n in Filed(_loose)) yield return n;
    }

    public IEnumerable<PieceNode> Along(Vec2 from, Vec2 to)
    {
        foreach (var (cell, filed) in _grid)
            if (Crossed(cell, from, to))
                foreach (var n in Filed(filed)) yield return n;
        foreach (var n in Filed(_loose)) yield return n;
    }

    static bool Crossed((int x, int z) cell, Vec2 a, Vec2 b)
    {
        double enters = 0, leaves = 1;
        bool Within(double step, double room)
        {
            if (step == 0) return room >= 0;
            double at = room / step;
            if (step < 0) enters = Math.Max(enters, at);
            else leaves = Math.Min(leaves, at);
            return enters <= leaves;
        }
        double x0 = (cell.x - 1) * CellSize, z0 = (cell.z - 1) * CellSize, x1 = (cell.x + 2) * CellSize, z1 = (cell.z + 2) * CellSize, dx = b.X - a.X, dz = b.Z - a.Z;
        return Within(-dx, a.X - x0) && Within(dx, x1 - a.X) && Within(-dz, a.Z - z0) && Within(dz, z1 - a.Z);
    }

    public IEnumerable<PieceNode> NearAny(IEnumerable<Vector3> places, float radius)
    {
        var cells = new HashSet<(int x, int z)>();
        int r = Mathf.CeilToInt(radius / CellSize) + 1;
        foreach (var w in places)
        {
            var p = Coords.FromWorld(w);
            var (cx, cz) = CellAt(p.X, p.Z);
            for (int x = cx - r; x <= cx + r; x++)
                for (int z = cz - r; z <= cz + r; z++) cells.Add((x, z));
        }
        foreach (var c in cells)
            if (_grid.TryGetValue(c, out var l))
                foreach (var n in Filed(l)) yield return n;
        foreach (var n in Filed(_loose)) yield return n;
    }

    public void InLetteringReach(Vector3 eye, Vec2 ground, Action<PieceNode> look)
    {
        foreach (var ((x, z), l) in _grid)
        {
            if (l.Count == 0) continue;
            float reach = _cellReach.GetValueOrDefault((x, z)) * 1.15f;
            float dx = Mathf.Max(0, Mathf.Max(x * CellSize - (float)ground.X, (float)ground.X - (x + 1) * CellSize));
            float dz = Mathf.Max(0, Mathf.Max(z * CellSize - (float)ground.Z, (float)ground.Z - (z + 1) * CellSize));
            if (dx * dx + dz * dz + eye.Y * eye.Y > reach * reach) continue;
            foreach (var n in Filed(l)) look(n);
        }
        foreach (var n in Filed(_loose)) look(n);
    }

    public void RefileReach()
    {
        _cellReach.Clear();
        LetterReach = 0;
        foreach (var (cell, l) in _grid)
            foreach (var n in Filed(l))
            {
                _cellReach[cell] = Mathf.Max(_cellReach.GetValueOrDefault(cell), n.LetteringRange());
                LetterReach = Mathf.Max(LetterReach, n.LetteringRange());
            }
        Filings++;
    }

    public void Clear()
    {
        _grid.Clear();
        _cellReach.Clear();
        _loose.Clear();
        LetterReach = 0;
        Filings++;
    }

    public string Debug() => $"{_grid.Count} cells, {_grid.Values.Sum(l => l.Count)} filed, {_loose.Count} loose, busiest cell {(_grid.Count > 0 ? _grid.Values.Max(l => l.Count) : 0)}";
}
