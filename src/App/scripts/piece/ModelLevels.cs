using System;
using System.Collections.Generic;
using Godot;

namespace KTable.App;

sealed class ModelLevels
{
    const float MergeAngle = 25, SplitAngle = 60, EdgeShare = 0.5f, MostStretch = 3, SameNormal = 0.9999f, Slack = 1e-6f, OnEdge = 1e-7f, NoArea = 1e-12f;
    const int Corners = 3, TangentWidth = 4, CellsAcrossPerTriangle = 2, FewestCells = 8, MostCells = 512, MostWedges = 64, MostTried = 64, Word = 32;
    static readonly float Crease = Mathf.Cos(Mathf.DegToRad(SplitAngle));
    static readonly Mesh.ArrayType[] Taken =
        [Mesh.ArrayType.Vertex, Mesh.ArrayType.Normal, Mesh.ArrayType.Tangent, Mesh.ArrayType.Color, Mesh.ArrayType.TexUV, Mesh.ArrayType.Index];
    static readonly Vector3[] Probes =
    [
        new(1 / 3f, 1 / 3f, 1 / 3f), new(0.5f, 0.5f, 0), new(0, 0.5f, 0.5f), new(0.5f, 0, 0.5f),
        new(2 / 3f, 1 / 6f, 1 / 6f), new(1 / 6f, 2 / 3f, 1 / 6f), new(1 / 6f, 1 / 6f, 2 / 3f),
    ];

    readonly record struct Wedge(int Island, int Vertex, int Triangle);

    readonly Vector3[] _points, _normals;
    readonly Vector2[] _coords;
    readonly bool _mapped;
    readonly Color[]? _colours;
    readonly float[]? _tangents;
    readonly int[] _index, _place, _group, _island;
    readonly float[] _weight, _density;
    readonly List<Vector3> _placed = new(), _facing = new();
    readonly Vector3[] _smooth;
    readonly (int From, int Count)[] _groups;
    readonly List<Wedge>[] _wedges;
    readonly Dictionary<long, int> _far = new();
    readonly List<(int Place, int Group, int Vertex)> _added = new();
    int[] _cellFrom = [], _cellHeld = [];
    Vector2 _from, _step;
    int _across;

    ModelLevels(Godot.Collections.Array arrays)
    {
        _points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        _normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        _mapped = Held(arrays, Mesh.ArrayType.TexUV);
        _coords = _mapped ? arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() : new Vector2[_points.Length];
        _colours = Held(arrays, Mesh.ArrayType.Color) ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : null;
        _tangents = Held(arrays, Mesh.ArrayType.Tangent) ? arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array() : null;
        _index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        _place = new int[_points.Length];
        var seen = new Dictionary<Vector3, int>();
        for (int v = 0; v < _points.Length; v++)
        {
            if (!seen.TryGetValue(_points[v], out int at))
            {
                seen[_points[v]] = at = _placed.Count;
                _placed.Add(_points[v]);
            }
            _place[v] = at;
        }
        _group = new int[_points.Length];
        _weight = new float[_points.Length];
        _density = new float[_index.Length / Corners];
        _island = new int[_density.Length];
        _smooth = new Vector3[_placed.Count];
        _groups = new (int, int)[_placed.Count];
        _wedges = new List<Wedge>[_placed.Count];
    }

    static bool Held(Godot.Collections.Array arrays, Mesh.ArrayType kind) => arrays[(int)kind].VariantType != Variant.Type.Nil;

    public static Godot.Collections.Dictionary Of(Godot.Collections.Array arrays)
    {
        var none = new Godot.Collections.Dictionary();
        for (int kind = 0; kind < (int)Mesh.ArrayType.Max; kind++)
            if (Held(arrays, (Mesh.ArrayType)kind) && Array.IndexOf(Taken, (Mesh.ArrayType)kind) < 0) return none;
        if (!Held(arrays, Mesh.ArrayType.Vertex) || !Held(arrays, Mesh.ArrayType.Normal) || !Held(arrays, Mesh.ArrayType.Index)) return none;
        var levels = new ModelLevels(arrays);
        bool whole = levels._index.Length >= Corners && levels._normals.Length == levels._points.Length && levels._coords.Length == levels._points.Length;
        return whole ? levels.Made(arrays) : none;
    }

    Godot.Collections.Dictionary Made(Godot.Collections.Array arrays)
    {
        var lods = new Godot.Collections.Dictionary();
        var shape = new List<int>(_index.Length);
        double edges = 0;
        for (int t = 0; t < _density.Length; t++)
        {
            int a = _index[t * Corners], b = _index[t * Corners + 1], c = _index[t * Corners + 2];
            float area = (_points[b] - _points[a]).Cross(_points[c] - _points[a]).Length();
            edges += _points[a].DistanceTo(_points[b]) + _points[b].DistanceTo(_points[c]) + _points[c].DistanceTo(_points[a]);
            _weight[a] += area;
            _weight[b] += area;
            _weight[c] += area;
            _density[t] = area <= 0 ? 0 : Mathf.Sqrt(Mathf.Abs((_coords[b] - _coords[a]).Cross(_coords[c] - _coords[a])) / area);
            if (_place[a] != _place[b] && _place[b] != _place[c] && _place[c] != _place[a]) shape.AddRange([_place[a], _place[b], _place[c]]);
        }
        Group();
        float gate = (float)(edges / _index.Length) * EdgeShare;
        var kept = new List<(float Error, int[] Level)>();
        foreach (var (error, level) in Lighter(shape))
        {
            float from = Math.Max(error, gate);
            while (kept.Count > 0 && from <= kept[^1].Error) kept.RemoveAt(kept.Count - 1);
            kept.Add((from, level));
        }
        if (kept.Count == 0) return lods;
        Islands();
        Wedges();
        Chart();
        foreach (var (error, level) in kept) lods[error] = Drawn(level);
        Added(arrays);
        return lods;
    }

    void Group()
    {
        var at = new List<int>[_placed.Count];
        for (int v = 0; v < _points.Length; v++) (at[_place[v]] ??= new()).Add(v);
        var seeds = new List<Vector3>();
        var sums = new List<Vector3>();
        for (int p = 0; p < at.Length; p++)
        {
            int from = seeds.Count;
            foreach (int v in at[p])
            {
                int g = from;
                while (g < seeds.Count && seeds[g].Dot(_normals[v]) < Crease) g++;
                if (g == seeds.Count)
                {
                    seeds.Add(_normals[v]);
                    sums.Add(Vector3.Zero);
                }
                sums[g] += _normals[v] * _weight[v];
                _smooth[p] += _normals[v] * _weight[v];
                _group[v] = g;
            }
            _groups[p] = (from, seeds.Count - from);
            _smooth[p] = _smooth[p].LengthSquared() > 0 ? _smooth[p].Normalized() : seeds[from];
        }
        for (int g = 0; g < seeds.Count; g++) _facing.Add(sums[g].LengthSquared() > 0 ? sums[g].Normalized() : seeds[g]);
    }

    void Islands()
    {
        for (int t = 0; t < _island.Length; t++) _island[t] = t;
        int Find(int t)
        {
            while (_island[t] != t) t = _island[t] = _island[_island[t]];
            return t;
        }
        var across = new Dictionary<(int, int, Vector2, Vector2), int>();
        for (int t = 0; t < _island.Length; t++)
            for (int e = 0; e < Corners; e++)
            {
                int u = _index[t * Corners + e], v = _index[t * Corners + (e + 1) % Corners];
                if (_place[u] > _place[v]) (u, v) = (v, u);
                var edge = (_place[u], _place[v], _coords[u], _coords[v]);
                if (across.TryGetValue(edge, out int other)) _island[Find(other)] = Find(t);
                else across[edge] = t;
            }
        for (int t = 0; t < _island.Length; t++) _island[t] = Find(t);
    }

    void Wedges()
    {
        for (int t = 0; t < _island.Length; t++)
            for (int e = 0; e < Corners; e++)
            {
                int v = _index[t * Corners + e];
                var held = _wedges[_place[v]] ??= new();
                bool had = held.Count >= MostWedges;
                for (int i = 0; i < held.Count && !had; i++)
                    had = held[i].Island == _island[t] && _coords[held[i].Vertex] == _coords[v] && (_colours == null || _colours[held[i].Vertex] == _colours[v]);
                if (!had) held.Add(new Wedge(_island[t], v, t));
            }
    }

    void Chart()
    {
        if (!_mapped) return;
        var box = new Rect2(_coords[_index[0]], Vector2.Zero);
        foreach (int v in _index) box = box.Expand(_coords[v]);
        _across = Math.Clamp((int)Math.Sqrt(_density.Length) * CellsAcrossPerTriangle, FewestCells, MostCells);
        _from = box.Position;
        _step = new Vector2(Math.Max(box.Size.X, Slack), Math.Max(box.Size.Y, Slack)) / _across;
        _cellFrom = new int[_across * _across + 1];
        Cells((cell, _) => _cellFrom[cell + 1]++);
        for (int i = 1; i < _cellFrom.Length; i++) _cellFrom[i] += _cellFrom[i - 1];
        _cellHeld = new int[_cellFrom[^1]];
        var next = (int[])_cellFrom.Clone();
        Cells((cell, t) => _cellHeld[next[cell]++] = t);
    }

    void Cells(Action<int, int> each)
    {
        for (int t = 0; t < _density.Length; t++)
        {
            Vector2 a = _coords[_index[t * Corners]], b = _coords[_index[t * Corners + 1]], c = _coords[_index[t * Corners + 2]];
            Vector2I low = Cell(a.Min(b).Min(c)), high = Cell(a.Max(b).Max(c));
            for (int y = low.Y; y <= high.Y; y++)
                for (int x = low.X; x <= high.X; x++) each(y * _across + x, t);
        }
    }

    Vector2I Cell(Vector2 at) =>
        new(Math.Clamp((int)((at.X - _from.X) / _step.X), 0, _across - 1), Math.Clamp((int)((at.Y - _from.Y) / _step.Y), 0, _across - 1));

    IEnumerable<(float Error, int[] Index)> Lighter(List<int> shape)
    {
        if (shape.Count < Corners) yield break;
        var proxy = new Godot.Collections.Array();
        proxy.Resize((int)Mesh.ArrayType.Max);
        proxy[(int)Mesh.ArrayType.Vertex] = _placed.ToArray();
        proxy[(int)Mesh.ArrayType.Normal] = _smooth;
        proxy[(int)Mesh.ArrayType.Index] = shape.ToArray();
        var engine = new ImporterMesh();
        engine.AddSurface(Mesh.PrimitiveType.Triangles, proxy);
        engine.GenerateLods(MergeAngle, SplitAngle, new Godot.Collections.Array());
        GC.KeepAlive(proxy);
        int least = shape.Count;
        for (int l = 0; l < engine.GetSurfaceLodCount(0); l++)
        {
            var index = engine.GetSurfaceLodIndices(0, l);
            if (index.Length < Corners || index.Length >= least) continue;
            least = index.Length;
            yield return (engine.GetSurfaceLodSize(0, l), index);
        }
    }

    int[] Drawn(int[] level)
    {
        var drawn = new int[level.Length];
        for (int i = 0; i < level.Length; i += Corners)
        {
            int a = level[i], b = level[i + 1], c = level[i + 2];
            var faces = (_placed[c] - _placed[a]).Cross(_placed[b] - _placed[a]);
            var (va, vb, vc) = Mapped(a, b, c, faces) ?? Lent(a, b, c, faces);
            (drawn[i], drawn[i + 1], drawn[i + 2]) = (Far(a, faces, va), Far(b, faces, vb), Far(c, faces, vc));
        }
        return drawn;
    }

    (int, int, int)? Mapped(int a, int b, int c, Vector3 faces)
    {
        foreach (var wa in _wedges[a])
            if (Near(b, wa, faces) is { } wb && Near(c, wa, faces) is { } wc && Fits(a, b, wa, wb) && Fits(b, c, wb, wc) && Fits(c, a, wc, wa) && Covered(wa, wb, wc))
                return (wa.Vertex, wb.Vertex, wc.Vertex);
        return null;
    }

    Wedge? Near(int place, Wedge to, Vector3 faces)
    {
        Wedge? best = null;
        float least = float.MaxValue, most = float.MinValue;
        foreach (var w in _wedges[place])
        {
            if (w.Island != to.Island) continue;
            float apart = _coords[w.Vertex].DistanceSquaredTo(_coords[to.Vertex]), along = _normals[w.Vertex].Dot(faces);
            if (apart < least || (apart == least && along > most)) (best, least, most) = (w, apart, along);
        }
        return best;
    }

    bool Fits(int p, int q, Wedge wp, Wedge wq)
    {
        float most = MostStretch * Math.Max(_density[wp.Triangle], _density[wq.Triangle]) * _placed[p].DistanceTo(_placed[q]);
        return _coords[wp.Vertex].DistanceTo(_coords[wq.Vertex]) <= most + Slack;
    }

    bool Covered(Wedge wa, Wedge wb, Wedge wc)
    {
        Vector2 a = _coords[wa.Vertex], b = _coords[wb.Vertex], c = _coords[wc.Vertex];
        if (a.DistanceSquaredTo(b) <= NoArea && a.DistanceSquaredTo(c) <= NoArea) return true;
        foreach (var probe in Probes)
            if (!Inside(wa.Island, a * probe.X + b * probe.Y + c * probe.Z)) return false;
        return true;
    }

    bool Inside(int island, Vector2 at)
    {
        var cell = Cell(at);
        int from = _cellFrom[cell.Y * _across + cell.X], until = Math.Min(_cellFrom[cell.Y * _across + cell.X + 1], from + MostTried);
        for (int i = from; i < until; i++)
        {
            int t = _cellHeld[i];
            if (_island[t] != island) continue;
            Vector2 a = _coords[_index[t * Corners]], b = _coords[_index[t * Corners + 1]], c = _coords[_index[t * Corners + 2]];
            float ab = (b - a).Cross(at - a), bc = (c - b).Cross(at - b), ca = (a - c).Cross(at - c);
            bool within = (ab >= -OnEdge && bc >= -OnEdge && ca >= -OnEdge) || (ab <= OnEdge && bc <= OnEdge && ca <= OnEdge);
            if (within && Mathf.Abs((b - a).Cross(c - a)) > NoArea) return true;
        }
        return false;
    }

    (int, int, int) Lent(int a, int b, int c, Vector3 faces)
    {
        var best = _wedges[a][0];
        float most = float.MinValue;
        foreach (int p in (ReadOnlySpan<int>)[a, b, c])
            foreach (var w in _wedges[p])
            {
                float along = _normals[w.Vertex].Dot(faces);
                if (along > most) (best, most) = (w, along);
            }
        int first = best.Triangle * Corners;
        return (_index[first], _index[first + 1], _index[first + 2]);
    }

    int Far(int place, Vector3 faces, int vertex)
    {
        var (first, count) = _groups[place];
        int group = first;
        for (int g = first + 1; g < first + count; g++)
            if (_facing[g].Dot(faces) > _facing[group].Dot(faces)) group = g;
        if (_place[vertex] == place && _group[vertex] == group && _facing[group].Dot(_normals[vertex]) >= SameNormal) return vertex;
        long key = ((long)group << Word) | (uint)vertex;
        if (_far.TryGetValue(key, out int had)) return had;
        _added.Add((place, group, vertex));
        return _far[key] = _points.Length + _added.Count - 1;
    }

    void Added(Godot.Collections.Array arrays)
    {
        if (_added.Count == 0) return;
        int was = _points.Length, now = was + _added.Count;
        var points = new Vector3[now];
        var normals = new Vector3[now];
        var coords = _mapped ? new Vector2[now] : null;
        var colours = _colours == null ? null : new Color[now];
        var tangents = _tangents == null ? null : new float[now * TangentWidth];
        _points.CopyTo(points, 0);
        _normals.CopyTo(normals, 0);
        if (coords != null) _coords.CopyTo(coords, 0);
        _colours?.CopyTo(colours!, 0);
        _tangents?.CopyTo(tangents!, 0);
        for (int i = 0; i < _added.Count; i++)
        {
            var (place, group, vertex) = _added[i];
            points[was + i] = _placed[place];
            normals[was + i] = _facing[group];
            if (coords != null) coords[was + i] = _coords[vertex];
            if (colours != null) colours[was + i] = _colours![vertex];
            if (tangents != null) Array.Copy(_tangents!, vertex * TangentWidth, tangents, (was + i) * TangentWidth, TangentWidth);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (coords != null) arrays[(int)Mesh.ArrayType.TexUV] = coords;
        if (colours != null) arrays[(int)Mesh.ArrayType.Color] = colours;
        if (tangents != null) arrays[(int)Mesh.ArrayType.Tangent] = tangents;
    }
}
