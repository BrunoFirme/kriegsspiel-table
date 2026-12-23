using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class RaisedForest
{
    const float OpenApartM = 16, CloseApartM = 9, CrownShare = 0.3f, Jitter = 0.55f, StandM = 250, HouseClearM = 5, WayClearM = 2.5f, FelledM = 12, FelledShare = 0.55f;
    const float SaltLift = 3.3f, TownTreeM = 3.4f, OpenKept = 0.6f, CloseKept = 0.97f;

    public const int MostTrees = 1_500_000;
    const double ThinStep = 0.8;
    const int WholePercent = 100;

    public static double Expected(SheetDef sheet, ReliefGrid? grid, float upm)
    {
        if (grid == null || !grid.Painted || upm <= 0) return 0;
        double cellM2 = Ground.FullWidth(sheet) * BuiltGeometry.FullHeight(sheet) / ((double)grid.Cols * grid.Rows) / ((double)upm * upm), trees = 0;
        for (int i = 0; i < grid.Kind.Length; i++)
        {
            if (grid.Kind[i] != GroundKinds.Wood) continue;
            float closed = (grid.Detail[i] & GroundKinds.LevelSteps) / (float)GroundKinds.LevelSteps, apart = Mathf.Lerp(OpenApartM, CloseApartM, closed);
            trees += cellM2 * Mathf.Lerp(OpenKept, CloseKept, closed) / (apart * apart);
        }
        return trees;
    }

    public static float Thinned(double expected, int most = MostTrees) =>
        expected <= most ? 1 : (float)System.Math.Pow(ThinStep, System.Math.Ceiling(System.Math.Log(expected / most) / System.Math.Log(1 / ThinStep)));

    public static string ThinnedLine(float share, int most = MostTrees) => $"Woods thinned to {Mathf.RoundToInt(share * WholePercent)}%: over {most:#,0} trees";

    public static IEnumerable<bool> Plant(SheetDef sheet, Ground ground, float top, float upm, float chunk, Dictionary<(int, int), RaisedChunk> chunks, IReadOnlyList<BuiltPainter.Shape> shapes,
        int culture = Manners.Continental, IReadOnlySet<(int, int)>? only = null, float thinned = 1)
    {
        var grid = ground.GridOf(sheet.Id);
        if (grid == null || !grid.Painted || upm <= 0) yield break;
        double fullWidth = Ground.FullWidth(sheet), fullHeight = BuiltGeometry.FullHeight(sheet);
        var near = BuiltNear.Of(shapes, (float)fullWidth, (float)fullHeight, upm);
        int cols = grid.Cols, rows = grid.Rows;
        for (int cy = 0; cy < rows; cy++)
        {
            for (int cx = 0; cx < cols; cx++)
            {
                int first = Woods(grid, cx, cy, null);
                if (first >= 0) Cell(sheet, ground, top, upm, chunk, chunks, near, grid, cx, cy, first, null, culture, only, thinned);
                else if (first == Mixed)
                {
                    var sources = Sources(grid, cx, cy);
                    foreach (int source in sources) Cell(sheet, ground, top, upm, chunk, chunks, near, grid, cx, cy, source, sources, culture, only, thinned);
                }
            }
            yield return true;
        }
    }

    static bool Wood(ReliefGrid grid, int x, int y) =>
        grid.Kind[Mathf.Clamp(y, 0, grid.Rows - 1) * grid.Cols + Mathf.Clamp(x, 0, grid.Cols - 1)] == GroundKinds.Wood;

    static float Closed(ReliefGrid grid, int x, int y)
    {
        int at = Mathf.Clamp(y, 0, grid.Rows - 1) * grid.Cols + Mathf.Clamp(x, 0, grid.Cols - 1);
        float held = (float)GroundHold.Share(grid.Hold[at]) * 0.5f;
        return grid.Kind[at] == GroundKinds.Wood ? 0.5f + held : 0.5f - held;
    }

    const int Bare = -1, Mixed = -2;

    static bool Alike(ReliefGrid grid, int a, int b) => grid.Salt[a] == grid.Salt[b] && grid.Detail[a] == grid.Detail[b];

    static int Woods(ReliefGrid grid, int cx, int cy, List<int>? kinds)
    {
        int first = Bare;
        for (int y = System.Math.Max(0, cy - 1); y <= System.Math.Min(grid.Rows - 1, cy + 1); y++)
            for (int x = System.Math.Max(0, cx - 1); x <= System.Math.Min(grid.Cols - 1, cx + 1); x++)
            {
                int i = y * grid.Cols + x;
                if (grid.Kind[i] != GroundKinds.Wood) continue;
                if (kinds?.Exists(had => Alike(grid, had, i)) == false) kinds.Add(i);
                if (first == Bare) first = i;
                else if (kinds == null && !Alike(grid, first, i)) return Mixed;
            }
        return first;
    }

    static List<int> Sources(ReliefGrid grid, int cx, int cy)
    {
        var sources = new List<int>();
        Woods(grid, cx, cy, sources);
        return sources;
    }

    static bool Drawn(ReliefGrid grid, List<int> sources, int source, double x, double y)
    {
        double Share(int of)
        {
            double share = 0;
            for (int wy = System.Math.Max(0, (int)System.Math.Floor(y) - 1); wy <= System.Math.Min(grid.Rows - 1, (int)System.Math.Floor(y) + 2); wy++)
                for (int wx = System.Math.Max(0, (int)System.Math.Floor(x) - 1); wx <= System.Math.Min(grid.Cols - 1, (int)System.Math.Floor(x) + 2); wx++)
                    if (Wood(grid, wx, wy) && Alike(grid, of, wy * grid.Cols + wx)) share += DrawnEdge.Share(x - wx) * DrawnEdge.Share(y - wy);
            return share;
        }
        return sources.MaxBy(Share) == source;
    }

    static float Woodness(ReliefGrid grid, double u, double v)
    {
        float x = (float)(u * grid.Cols - 0.5), y = (float)(v * grid.Rows - 0.5);
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        float W(int dx, int dy) => Closed(grid, x0 + dx, y0 + dy);
        return Mathf.Lerp(Mathf.Lerp(W(0, 0), W(1, 0), fx), Mathf.Lerp(W(0, 1), W(1, 1), fx), fy);
    }

    static void Cell(SheetDef sheet, Ground ground, float top, float upm, float chunk, Dictionary<(int, int), RaisedChunk> chunks, BuiltNear.Field near, ReliefGrid grid, int cx, int cy,
        int source, List<int>? sources, int culture, IReadOnlySet<(int, int)>? only, float thinned)
    {
        int cols = grid.Cols, rows = grid.Rows, forest = GroundKinds.ForestOf(grid.Detail[source]);
        float salt = grid.Salt[source] + SaltLift, trees = (grid.Detail[source] & GroundKinds.LevelSteps) / (float)GroundKinds.LevelSteps;
        float apart = Mathf.Lerp(OpenApartM, CloseApartM, trees) * upm, keep = Mathf.Lerp(OpenKept, CloseKept, trees) * thinned;
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        foreach (var (u, v) in new[] { (cx, cy), (cx + 1, cy), (cx, cy + 1), (cx + 1, cy + 1) })
        {
            var w = Coords.ToWorld(Ground.FromUv(sheet, u / (double)cols, v / (double)rows));
            x0 = Mathf.Min(x0, w.X);
            x1 = Mathf.Max(x1, w.X);
            z0 = Mathf.Min(z0, w.Z);
            z1 = Mathf.Max(z1, w.Z);
        }
        if (only != null && !Touches(only, chunk, x0, x1, z0, z1)) return;
        for (int row = Mathf.FloorToInt(z0 / apart) - 1; row <= Mathf.FloorToInt(z1 / apart) + 1; row++)
        {
            float shift = Mod(row, 2) * 0.5f;
            for (int col = Mathf.FloorToInt(x0 / apart - shift) - 1; col <= Mathf.FloorToInt(x1 / apart - shift) + 1; col++)
            {
                var id = new Vector2(col + salt * 13.71f, row + salt * 7.33f);
                var o = (new Vector2(col + shift, row) + Vector2.One * 0.5f + (Hash2(id) - Vector2.One * 0.5f) * Jitter) * apart;
                if (o.X < x0 || o.X > x1 || o.Y < z0 || o.Y > z1) continue;
                var on = Coords.FromWorld(new Vector3(o.X, 0, o.Y));
                var (uu, vv) = Ground.UvOf(sheet, on);
                if ((int)System.Math.Floor(uu * cols) != cx || (int)System.Math.Floor(vv * rows) != cy || Woodness(grid, uu, vv) < 0.5f) continue;
                if (sources != null && !Drawn(grid, sources, source, uu * cols - 0.5, vv * rows - 0.5)) continue;
                if (Hash(id + Vector2.One * 2.9f) < 1 - keep) continue;
                float size = 0.6f + 0.8f * Hash(id + Vector2.One * 3.7f), crownM = apart / upm * CrownShare * size;
                if (Felled(near, (float)uu, (float)vv, crownM, Hash(id + Vector2.One * 7.7f))) continue;
                bool conifer = Hash(id + Vector2.One * 6.1f) <= ConiferShare(o, salt, upm);
                var at = new Vector3(o.X, top + (float)ground.DrawnAt(on), o.Y);
                Add(chunks, chunk, at, Kind(forest, culture, conifer, Hash(id + Vector2.One * 5.3f)), crownM * upm, Hash(id + Vector2.One * 9.1f), only);
            }
        }
    }

    static bool Touches(IReadOnlySet<(int, int)> only, float chunk, float x0, float x1, float z0, float z1)
    {
        for (int x = Mathf.FloorToInt(x0 / chunk); x <= Mathf.FloorToInt(x1 / chunk); x++)
            for (int z = Mathf.FloorToInt(z0 / chunk); z <= Mathf.FloorToInt(z1 / chunk); z++)
                if (only.Contains((x, z))) return true;
        return false;
    }

    public static void Add(Dictionary<(int, int), RaisedChunk> chunks, float chunk, Vector3 at, TreeKind kind, float crown, float pick, IReadOnlySet<(int, int)>? only = null)
    {
        var key = ((int)Mathf.Floor(at.X / chunk), (int)Mathf.Floor(at.Z / chunk));
        if (only != null && !only.Contains(key)) return;
        if (!chunks.TryGetValue(key, out var into)) chunks[key] = into = new RaisedChunk(new Vector3((key.Item1 + 0.5f) * chunk, 0, (key.Item2 + 0.5f) * chunk));
        into.Tree(at, kind, crown, pick);
    }

    public static TreeKind TownKind(int culture, float pick) =>
        culture is Manners.Egyptian or Manners.NorthAfrican or Manners.Pacific && pick < 0.8f || culture == Manners.Saracen && pick < 0.4f ? TreeKind.Palm
        : Manners.Kin(culture) == Manners.Northern && pick < 0.5f ? TreeKind.Conifer
        : Manners.Kin(culture) == Manners.Roman && pick < 0.35f || culture == Manners.Persian && pick < 0.6f || culture == Manners.Ottoman && pick < 0.7f
            || culture == Manners.Byzantine && pick < 0.45f || culture == Manners.Saracen && pick < 0.75f ? TreeKind.Cypress : TreeKind.Broad;

    public static TreeKind Kind(int forest, int culture, bool conifer, float pick) => forest switch
    {
        GroundKinds.Broadleaf => TreeKind.Broad,
        GroundKinds.Conifer => TreeKind.Conifer,
        GroundKinds.Mixed => pick < MixedConifers ? TreeKind.Conifer : TreeKind.Broad,
        GroundKinds.Birch => pick < BirchShare ? TreeKind.Birch : TreeKind.Conifer,
        GroundKinds.PalmAndOlive => pick < PalmShare ? TreeKind.Palm : TreeKind.Olive,
        _ => Regional(culture, conifer, pick),
    };

    const float MixedConifers = 0.5f, BirchShare = 0.8f, PalmShare = 0.5f;

    public static TreeKind Regional(int culture, bool conifer, float pick)
    {
        int kin = Manners.Kin(culture), seat = Manners.Named(culture).Seat;
        if (culture is Manners.Egyptian or Manners.NorthAfrican or Manners.Pacific) return pick < 0.55f ? TreeKind.Palm : conifer ? TreeKind.Cypress : TreeKind.Olive;
        if (seat is Manners.South or Manners.NearEast || kin == Manners.Roman)
            return conifer ? pick < 0.5f ? TreeKind.Cypress : TreeKind.Conifer : pick < 0.3f ? TreeKind.Olive : TreeKind.Broad;
        if (seat == Manners.North || kin is Manners.Northern or Manners.Rus or Manners.Soviet) return conifer ? TreeKind.Conifer : pick < 0.45f ? TreeKind.Birch : TreeKind.Broad;
        return conifer ? TreeKind.Conifer : TreeKind.Broad;
    }

    public static float TownCrownM(float pick) => TownTreeM * (0.8f + 0.4f * pick);

    static bool Felled(BuiltNear.Field near, float u, float v, float crownM, float pick)
    {
        if (near.WideM <= 0) return false;
        int x = Mathf.Clamp((int)(u * near.Cols), 0, near.Cols - 1), y = Mathf.Clamp((int)(v * near.Rows), 0, near.Rows - 1);
        float house = near.Texels[(y * near.Cols + x) * 2] / 255f * BuiltNear.ReachM, way = near.Texels[(y * near.Cols + x) * 2 + 1] / 255f * BuiltNear.ReachM;
        float room = Mathf.Min(house - HouseClearM, way - WayClearM) - crownM;
        return room < 0 || room < FelledM && pick < FelledShare;
    }

    static float ConiferShare(Vector2 o, float salt, float upm)
    {
        float n = Noise(o / Mathf.Max(StandM * upm, 1e-3f) + Vector2.One * (salt * 0.37f));
        return Mathf.SmoothStep(0.42f, 0.58f, n);
    }

    static float Mod(int a, int b) => (a % b + b) % b;

    static float Fract(float x) => x - Mathf.Floor(x);

    static float Hash(Vector2 p)
    {
        var q = new Vector3(Fract(p.X * 0.1031f), Fract(p.Y * 0.1031f), Fract(p.X * 0.1031f));
        float d = q.Dot(new Vector3(q.Y + 33.33f, q.Z + 33.33f, q.X + 33.33f));
        q += Vector3.One * d;
        return Fract((q.X + q.Y) * q.Z);
    }

    static Vector2 Hash2(Vector2 p) => new(Hash(p), Hash(p + new Vector2(17.31f, 41.97f)));

    static float Noise(Vector2 p)
    {
        var i = new Vector2(Mathf.Floor(p.X), Mathf.Floor(p.Y));
        var f = p - i;
        var u = f * f * (Vector2.One * 3 - f * 2);
        float a = Hash(i), b = Hash(i + new Vector2(1, 0)), c = Hash(i + new Vector2(0, 1)), d = Hash(i + Vector2.One);
        return Mathf.Lerp(Mathf.Lerp(a, b, u.X), Mathf.Lerp(c, d, u.X), u.Y);
    }
}
