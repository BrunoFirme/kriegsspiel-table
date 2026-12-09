namespace KTable.Core.Model;

public sealed record ContourLine(IReadOnlyList<(double u, double v)> Points, double Height);

public static class ReliefContours
{
    const int LeastMargin = 8, Coarsest = 33, Sweeps = 48, BeyondBand = 2;
    const double MarginShare = 0.25, StepsPerCell = 2, Eagerness = 1.6;
    const float Diagonal = 1.41421f, Knight = 2.23607f;

    public static CellBox Raise(ReliefGrid g, IReadOnlyList<ContourLine> lines)
    {
        var drawn = lines.Where(l => l.Points.Count >= 2).ToList();
        if (drawn.Count == 0) return CellBox.None;
        var cells = drawn.SelectMany(l => l.Points).Select(p => (X: p.u * (g.Cols - 1), Y: p.v * (g.Rows - 1))).ToList();
        double x0 = cells.Min(c => c.X), x1 = cells.Max(c => c.X), y0 = cells.Min(c => c.Y), y1 = cells.Max(c => c.Y);
        int margin = Math.Max(LeastMargin, (int)Math.Ceiling(Math.Max(x1 - x0, y1 - y0) * MarginShare));
        int room = margin + BeyondBand;
        var box = new CellBox((int)Math.Floor(x0) - room, (int)Math.Floor(y0) - room, (int)Math.Ceiling(x1) + room, (int)Math.Ceiling(y1) + room).Clip(g.Cols, g.Rows);
        int w = box.Width, h = box.Height;
        var value = new float[w * h];
        var held = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int gx = box.X0 + x, gy = box.Y0 + y;
                value[y * w + x] = g.H[gy * g.Cols + gx];
                bool rim = x == 0 || y == 0 || x == w - 1 || y == h - 1, sheetEdge = gx == 0 || gy == 0 || gx == g.Cols - 1 || gy == g.Rows - 1;
                held[y * w + x] = rim && !sheetEdge;
            }
        var edge = (bool[])held.Clone();
        foreach (var line in drawn) Trace(g, line, box, value, held);
        var near = Distance(held.Select((on, i) => on && !edge[i]).ToArray(), w, h);
        var within = new bool[w * h];
        if (Hull(drawn.SelectMany(l => l.Points).Select(p => new Spot(p.u * (g.Cols - 1) - box.X0, p.v * (g.Rows - 1) - box.Y0))) is { Count: >= 3 } spanned) Fill(spanned, within, w, h);
        for (int i = 0; i < w * h; i++)
            if (near[i] > margin && !within[i]) held[i] = true;
        Solve(value, held, w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) g.H[(box.Y0 + y) * g.Cols + box.X0 + x] = Math.Max(0, value[y * w + x]);
        return box;
    }

    static List<Spot> Hull(IEnumerable<Spot> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted;
        var hull = new List<Spot>();
        foreach (var pass in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            int start = hull.Count;
            foreach (var p in pass)
            {
                while (hull.Count >= start + 2 && Turn(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }

    static double Turn(Spot o, Spot a, Spot b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    static void Fill(List<Spot> ring, bool[] within, int w, int h)
    {
        var crossings = new List<double>();
        for (int y = 0; y < h; y++)
        {
            crossings.Clear();
            for (int i = 0; i < ring.Count; i++)
            {
                Spot a = ring[i], b = ring[(i + 1) % ring.Count];
                if (a.Y > y != b.Y > y) crossings.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            crossings.Sort();
            for (int k = 0; k + 1 < crossings.Count; k += 2)
                for (int x = Math.Max(0, (int)Math.Ceiling(crossings[k])); x <= Math.Min(w - 1, (int)Math.Floor(crossings[k + 1])); x++) within[y * w + x] = true;
        }
    }

    static float[] Distance(bool[] from, int w, int h)
    {
        var d = from.Select(on => on ? 0f : float.MaxValue).ToArray();
        (int X, int Y, float Cost)[] ahead = [(-1, 0, 1), (-1, -1, Diagonal), (0, -1, 1), (1, -1, Diagonal), (-2, -1, Knight), (-1, -2, Knight), (1, -2, Knight), (2, -1, Knight)];
        void Pass(int x, int y, int sign)
        {
            int i = y * w + x;
            foreach (var (dx, dy, cost) in ahead)
            {
                int nx = x + dx * sign, ny = y + dy * sign;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && d[ny * w + nx] + cost < d[i]) d[i] = d[ny * w + nx] + cost;
            }
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) Pass(x, y, 1);
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--) Pass(x, y, -1);
        return d;
    }

    static void Trace(ReliefGrid g, ContourLine line, CellBox box, float[] value, bool[] held)
    {
        int w = box.Width;
        for (int i = 0; i + 1 < line.Points.Count; i++)
        {
            double ax = line.Points[i].u * (g.Cols - 1), ay = line.Points[i].v * (g.Rows - 1), bx = line.Points[i + 1].u * (g.Cols - 1), by = line.Points[i + 1].v * (g.Rows - 1);
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) * StepsPerCell));
            for (int s = 0; s <= steps; s++)
            {
                int x = (int)Math.Round(ax + (bx - ax) * s / steps) - box.X0, y = (int)Math.Round(ay + (by - ay) * s / steps) - box.Y0;
                if (x < 0 || y < 0 || x >= w || y >= box.Height) continue;
                value[y * w + x] = (float)line.Height;
                held[y * w + x] = true;
            }
        }
    }

    static void Solve(float[] value, bool[] held, int w, int h)
    {
        if (Math.Min(w, h) > Coarsest) Seed(value, held, w, h);
        for (int sweep = 0; sweep < Sweeps; sweep++)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (held[i]) continue;
                    float sum = 0;
                    int n = 0;
                    if (x > 0) { sum += value[i - 1]; n++; }
                    if (x < w - 1) { sum += value[i + 1]; n++; }
                    if (y > 0) { sum += value[i - w]; n++; }
                    if (y < h - 1) { sum += value[i + w]; n++; }
                    value[i] += (float)((sum / n - value[i]) * Eagerness);
                }
    }

    static void Seed(float[] value, bool[] held, int w, int h)
    {
        int cw = (w + 1) / 2, ch = (h + 1) / 2;
        var sums = new double[cw * ch];
        var counts = new int[cw * ch];
        var coarse = new float[cw * ch];
        var coarseHeld = new bool[cw * ch];
        for (int pass = 0; pass < 2; pass++)
        {
            Array.Clear(sums);
            Array.Clear(counts);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int c = y / 2 * cw + x / 2;
                    if (held[y * w + x] != (pass == 0) || (pass == 1 && coarseHeld[c])) continue;
                    sums[c] += value[y * w + x];
                    counts[c]++;
                }
            for (int c = 0; c < coarse.Length; c++)
            {
                if (counts[c] == 0) continue;
                coarse[c] = (float)(sums[c] / counts[c]);
                if (pass == 0) coarseHeld[c] = true;
            }
        }
        Solve(coarse, coarseHeld, cw, ch);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!held[y * w + x]) value[y * w + x] = coarse[y / 2 * cw + x / 2];
    }
}
