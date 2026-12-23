using System.Buffers;

namespace KTable.Core.Model;

public static class GroundStroke
{
    const double FlowStepOfWidth = 0.5;
    const int Directions = 16, Halvings = 8;

    public static CellBox Lay(ReliefGrid g, IReadOnlyList<(double u, double v)> points, double halfCells, Brush b)
    {
        if (points.Count == 0) return CellBox.None;
        var line = points.Select(p => (X: p.u * (g.Cols - 1), Y: p.v * (g.Rows - 1))).ToArray();
        double half = GroundHold.Laid(halfCells), reach = half + 1;
        var box = Around(line.Min(p => p.X), line.Min(p => p.Y), line.Max(p => p.X), line.Max(p => p.Y), reach, g);
        if (box.Empty) return CellBox.None;
        var (away, ran) = (ArrayPool<float>.Shared.Rent(box.Width * box.Height), ArrayPool<float>.Shared.Rent(box.Width * box.Height));
        try
        {
            away.AsSpan(0, box.Width * box.Height).Fill(float.PositiveInfinity);
            double run = b.Run;
            for (int s = 0; s < Math.Max(1, line.Length - 1); s++)
            {
                var (from, to) = (line[s], line[Math.Min(s + 1, line.Length - 1)]);
                Near(from, to, reach, b.Tip, run, box, Around(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y), reach, g), away, ran);
                run += Length(to.X - from.X, to.Y - from.Y);
            }
            return Laid(g, box, away, ran, half, b);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(away);
            ArrayPool<float>.Shared.Return(ran);
        }
    }

    static CellBox Around(double x0, double y0, double x1, double y1, double by, ReliefGrid g)
    {
        var whole = new CellBox(0, 0, g.Cols - 1, g.Rows - 1);
        if (x1 + by < 0 || y1 + by < 0 || x0 - by > whole.X1 || y0 - by > whole.Y1) return CellBox.None;
        int left = (int)Math.Max(0, Math.Floor(x0 - by)), top = (int)Math.Max(0, Math.Floor(y0 - by));
        return new CellBox(left, top, (int)Math.Min(whole.X1, Math.Ceiling(x1 + by)), (int)Math.Min(whole.Y1, Math.Ceiling(y1 + by)));
    }

    static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    static void Near((double X, double Y) from, (double X, double Y) to, double reach, BrushTip tip, double run, CellBox box, CellBox part, float[] away, float[] ran)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, length = Length(dx, dy);
        for (int y = part.Y0; y <= part.Y1; y++)
            for (int x = part.X0; x <= part.X1; x++)
            {
                double px = x - from.X, py = y - from.Y, t = Nearest(tip, px, py, dx, dy, length), off = ReliefBrush.Off(tip, px - dx * t, py - dy * t);
                int at = (y - box.Y0) * box.Width + x - box.X0;
                if (off > reach || off >= away[at]) continue;
                (away[at], ran[at]) = ((float)off, (float)(run + length * t));
            }
    }

    static double Nearest(BrushTip tip, double px, double py, double dx, double dy, double length)
    {
        if (length <= 0) return 0;
        if (tip == BrushTip.Round) return Math.Clamp((px * dx + py * dy) / (length * length), 0, 1);
        double best = 0, least = ReliefBrush.Off(tip, px, py);
        foreach (double turn in (ReadOnlySpan<double>)[1, px / dx, py / dy, (px - py) / (dx - dy), (px + py) / (dx + dy)])
        {
            if (!double.IsFinite(turn)) continue;
            double t = Math.Clamp(turn, 0, 1), off = ReliefBrush.Off(tip, px - dx * t, py - dy * t);
            if (off < least) (best, least) = (t, off);
        }
        return best;
    }

    static CellBox Laid(ReliefGrid g, CellBox box, float[] away, float[] ran, double half, Brush b)
    {
        bool flows = b.Kind == GroundKinds.Water && !GroundKinds.IsSea(b.Detail);
        double flowStep = Math.Max(1, half * 2 * FlowStepOfWidth);
        var laid = CellBox.None;
        for (int y = box.Y0; y <= box.Y1; y++)
            for (int x = box.X0; x <= box.X1; x++)
            {
                int at = (y - box.Y0) * box.Width + x - box.X0;
                if (float.IsPositiveInfinity(away[at])) continue;
                var with = flows ? b with { Detail = GroundKinds.Flowing(b.Detail, (int)(ran[at] / flowStep)) } : b;
                if (Cell(g, x, y, with, half - away[at])) laid = laid.Union(new CellBox(x, y, x, y));
            }
        return laid;
    }

    public static CellBox Shape(ReliefGrid g, IReadOnlyList<(double u, double v)> outline, Brush b)
    {
        const double Nudge = 1e-6;
        if (outline.Count < 3) return CellBox.None;
        var pts = outline.Select(p => (X: p.u * (g.Cols - 1), Y: p.v * (g.Rows - 1))).ToArray();
        double top = pts.Min(p => p.Y), bottom = pts.Max(p => p.Y);
        if (bottom - top <= 2 * Nudge) return CellBox.None;
        var box = Around(pts.Min(p => p.X), top, pts.Max(p => p.X), bottom, 1, g);
        if (box.Empty) return CellBox.None;
        var edge = EdgeOf(pts, box, g);
        var inside = new bool[box.Width];
        var cross = new List<double>();
        var laid = CellBox.None;
        for (int y = box.Y0; y <= box.Y1; y++)
        {
            Array.Clear(inside);
            cross.Clear();
            if (y >= top - Nudge && y <= bottom + Nudge) Crossings(pts, Math.Clamp(y, top + Nudge, bottom - Nudge), cross);
            for (int k = 0; k + 1 < cross.Count; k += 2)
                for (int x = Math.Max(box.X0, (int)Math.Ceiling(cross[k] - Nudge)); x <= Math.Min(box.X1, (int)Math.Floor(cross[k + 1] + Nudge)); x++) inside[x - box.X0] = true;
            for (int x = box.X0; x <= box.X1; x++)
            {
                double off = edge.GetValueOrDefault(y * g.Cols + x, 1);
                if ((inside[x - box.X0] || off < 1) && Cell(g, x, y, b, inside[x - box.X0] ? off : -off)) laid = laid.Union(new CellBox(x, y, x, y));
            }
        }
        return laid;
    }

    static void Crossings((double X, double Y)[] pts, double y, List<double> cross)
    {
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            if (pts[j].Y > y != pts[i].Y > y) cross.Add(pts[j].X + (y - pts[j].Y) / (pts[i].Y - pts[j].Y) * (pts[i].X - pts[j].X));
        cross.Sort();
    }

    static Dictionary<int, double> EdgeOf((double X, double Y)[] pts, CellBox box, ReliefGrid g)
    {
        var edge = new Dictionary<int, double>();
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            double dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y, length = Length(dx, dy);
            for (int y = Math.Max(box.Y0, (int)Math.Floor(Math.Min(pts[i].Y, pts[j].Y) - 1)); y <= Math.Min(box.Y1, Math.Ceiling(Math.Max(pts[i].Y, pts[j].Y) + 1)); y++)
            {
                var (from, to) = Span(pts[j], dx, dy, length, y);
                for (int x = Math.Max(box.X0, (int)Math.Floor(from)); x <= Math.Min(box.X1, Math.Ceiling(to)); x++)
                {
                    double px = x - pts[j].X, py = y - pts[j].Y, t = Nearest(BrushTip.Round, px, py, dx, dy, length), off = Length(px - dx * t, py - dy * t);
                    int at = y * g.Cols + x;
                    if (off < 1 && off < edge.GetValueOrDefault(at, 1)) edge[at] = off;
                }
            }
        }
        return edge;
    }

    static (double From, double To) Span((double X, double Y) start, double dx, double dy, double length, int y)
    {
        double low = Math.Min(start.X, start.X + dx) - 1, high = Math.Max(start.X, start.X + dx) + 1;
        if (Math.Abs(dy) * length <= 1e-9) return (low, high);
        double at = start.X + (y - start.Y) / dy * dx, by = length / Math.Abs(dy) + 1;
        return (Math.Max(low, at - by), Math.Min(high, at + by));
    }

    static bool Cell(ReliefGrid g, int x, int y, Brush b, double inside)
    {
        int i = y * g.Cols + x;
        bool whole = b.Density >= 1;
        if (inside < 0) return whole && Beside(g, i, b.Kind, -inside);
        return GroundScatter.Takes(x, y, b.Kind, b.Density) && Mark(g, i, b, whole ? GroundHold.Of(inside) : GroundHold.Whole);
    }

    static bool Beside(ReliefGrid g, int i, byte kind, double away)
    {
        var held = g.Held;
        byte hold = GroundHold.Least(held.Hold[i], GroundHold.Of(away));
        if (held.Kind[i] == kind || held.Hold[i] == hold) return false;
        held.Hold[i] = hold;
        if (g.Painting != null) g.ComposeCell(i);
        return true;
    }

    static bool Mark(ReliefGrid g, int i, Brush b, byte hold)
    {
        byte laid = GroundKinds.Laid(g.Kind[i], b.Kind);
        if (laid != b.Kind && laid != GroundKinds.Bridge) return false;
        var held = g.Held;
        var had = (held.Kind[i], held.Salt[i], held.Detail[i], held.Hold[i]);
        bool bare = laid == GroundKinds.None;
        var now = (laid, bare ? (byte)0 : b.Salt, bare ? (byte)0 : b.Detail, held.Kind[i] == laid ? GroundHold.Most(held.Hold[i], hold) : hold);
        if (had == now) return false;
        (held.Kind[i], held.Salt[i], held.Detail[i], held.Hold[i]) = now;
        if (g.Painting != null) g.ComposeCell(i);
        return true;
    }

    public static CellBox Fill(ReliefGrid g, double u, double v, Brush b, Func<double, double, bool>? within = null)
    {
        int start = (int)Math.Round(Math.Clamp(v, 0, 1) * (g.Rows - 1)) * g.Cols + (int)Math.Round(Math.Clamp(u, 0, 1) * (g.Cols - 1));
        byte from = g.Kind[start];
        var seen = new bool[g.Kind.Length];
        var todo = new Stack<int>([start]);
        var beside = new List<int>();
        seen[start] = true;
        var box = CellBox.None;
        while (todo.TryPop(out int i))
        {
            int x = i % g.Cols, y = i / g.Cols;
            byte hold = b.Density < 1 ? GroundHold.Whole : within == null ? g.Hold[i] : GroundHold.Least(g.Hold[i], GroundHold.Of(ToEdge(g, x, y, within)));
            if (GroundScatter.Takes(x, y, b.Kind, b.Density) && Mark(g, i, b, hold)) box = box.Union(new CellBox(x, y, x, y));
            if (x > 0) Visit(i - 1);
            if (x < g.Cols - 1) Visit(i + 1);
            if (y > 0) Visit(i - g.Cols);
            if (y < g.Rows - 1) Visit(i + g.Cols);
        }
        if (b.Density < 1) return box;
        foreach (int i in beside)
            if (Beside(g, i, b.Kind, ToEdge(g, i % g.Cols, i / g.Cols, within!))) box = box.Union(new CellBox(i % g.Cols, i / g.Cols, i % g.Cols, i / g.Cols));
        return box;

        void Visit(int n)
        {
            if (seen[n] || g.Kind[n] != from) return;
            seen[n] = true;
            if (within == null || within(n % g.Cols / (g.Cols - 1.0), n / g.Cols / (g.Rows - 1.0))) todo.Push(n);
            else beside.Add(n);
        }
    }

    static double ToEdge(ReliefGrid g, int x, int y, Func<double, double, bool> within)
    {
        bool At(double cx, double cy) => within(cx / (g.Cols - 1.0), cy / (g.Rows - 1.0));
        bool own = At(x, y);
        double least = 1;
        for (int d = 0; d < Directions; d++)
        {
            var (sin, cos) = Math.SinCos(d * Math.Tau / Directions);
            if (At(x + cos * least, y + sin * least) == own) continue;
            double near = 0;
            for (double step = least / 2, k = 0; k < Halvings; k++, step /= 2)
                if (At(x + cos * (near + step), y + sin * (near + step)) == own) near += step;
            least = near;
        }
        return least;
    }
}
