namespace KTable.Core.Model;

public enum BrushMode { Raise, Lower, Smooth, Flatten, Paint }

public readonly record struct CellBox(int X0, int Y0, int X1, int Y1)
{
    public bool Empty => X1 < X0 || Y1 < Y0;
    public CellBox Union(CellBox o) => Empty ? o : o.Empty ? this : new(Math.Min(X0, o.X0), Math.Min(Y0, o.Y0), Math.Max(X1, o.X1), Math.Max(Y1, o.Y1));
    public CellBox Grow(int by) => new(X0 - by, Y0 - by, X1 + by, Y1 + by);
    public CellBox Clip(int cols, int rows) => new(Math.Max(0, X0), Math.Max(0, Y0), Math.Min(cols - 1, X1), Math.Min(rows - 1, Y1));
    public int Width => X1 - X0 + 1;
    public int Height => Y1 - Y0 + 1;
    public static readonly CellBox None = new(0, 0, -1, -1);
}

public enum BrushTip { Round, Square, Diamond }

public sealed record Brush(BrushMode Mode, double Radius, double Strength, byte Kind = GroundKinds.None, double? Level = null, double Density = 1, byte Salt = 0, byte Detail = 0,
    double? Rise = null, double? Limit = null, double Hardness = 0, BrushTip Tip = BrushTip.Round, double Run = 0);

public static class ReliefBrush
{
    public const double RisePerRadius = 0.15;
    const double PaintEdge = 0.85;
    const double SmoothReach = 0.25, HardestBrush = 0.95;

    public static readonly string[] Tips = ["round", "square", "diamond"];

    public static BrushTip TipOf(string? name) => (BrushTip)Math.Max(0, Array.IndexOf(Tips, name));

    public static double Off(BrushTip tip, double dx, double dy) => tip switch
    {
        BrushTip.Square => Math.Max(Math.Abs(dx), Math.Abs(dy)),
        BrushTip.Diamond => Math.Abs(dx) + Math.Abs(dy),
        _ => Math.Sqrt(dx * dx + dy * dy),
    };

    public static CellBox Dab(ReliefGrid g, double u, double v, double radiusCells, Brush b)
    {
        if (b.Mode == BrushMode.Paint) return GroundStroke.Lay(g, [(u, v)], HalfPainted(radiusCells), b);
        double cx = u * (g.Cols - 1), cy = v * (g.Rows - 1);
        double r = Math.Max(0.75, radiusCells);
        int x0 = Math.Max(0, (int)Math.Floor(cx - r)), x1 = Math.Min(g.Cols - 1, (int)Math.Ceiling(cx + r));
        int y0 = Math.Max(0, (int)Math.Floor(cy - r)), y1 = Math.Min(g.Rows - 1, (int)Math.Ceiling(cy + r));
        if (x1 < x0 || y1 < y0) return CellBox.None;
        float rise = (float)(b.Rise ?? Math.Clamp(b.Strength, 0, 1) * RisePerRadius * r / Math.Max(1, g.Cols - 1));
        float level = (float)(b.Level ?? g.HeightAt(u, v));
        int reach = Math.Max(1, (int)Math.Round(r * SmoothReach));
        var before = b.Mode == BrushMode.Smooth ? Window.Of(g, x0, y0, x1, y1, reach) : null;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double d = Off(b.Tip, x - cx, y - cy) / r;
                if (d > 1) continue;
                float fall = (float)Falloff(d, b.Hardness);
                int i = y * g.Cols + x;
                switch (b.Mode)
                {
                    case BrushMode.Raise:
                        g.H[i] = Raised(g.H[i], rise * fall, b.Limit);
                        break;
                    case BrushMode.Lower:
                        g.H[i] = Lowered(g.H[i], rise * fall, b.Limit);
                        break;
                    case BrushMode.Flatten:
                        g.H[i] += (level - g.H[i]) * Math.Min(1, fall * (float)Math.Clamp(b.Strength * 2, 0, 1));
                        break;
                    case BrushMode.Smooth:
                        g.H[i] += (before!.Mean(x, y) - g.H[i]) * fall * (float)Math.Clamp(b.Strength * 2, 0, 1);
                        break;
                }
            }
        return new CellBox(x0, y0, x1, y1);
    }

    static float Raised(float h, float by, double? upTo) => upTo is not { } top ? h + by : h >= top ? h : (float)Math.Min(top, h + by);

    static float Lowered(float h, float by, double? downTo) => Math.Max(0, downTo is not { } floor ? h - by : h <= floor ? h : (float)Math.Max(floor, h - by));

    const double SpacingOfARadius = 0.35;

    static double Spacing(double radiusCells) => Math.Max(0.5, radiusCells * SpacingOfARadius);

    public static double Overlap(double hardness)
    {
        double dabs = Falloff(0, hardness);
        for (double away = SpacingOfARadius; away <= 1; away += SpacingOfARadius) dabs += 2 * Falloff(away, hardness);
        return dabs;
    }

    public static int Dabs(ReliefGrid g, (double u, double v) from, (double u, double v) to, double radiusCells)
    {
        double du = (to.u - from.u) * (g.Cols - 1), dv = (to.v - from.v) * (g.Rows - 1);
        return 1 + Math.Max(1, (int)Math.Ceiling(Math.Sqrt(du * du + dv * dv) / Spacing(radiusCells)));
    }

    public static CellBox Fill(ReliefGrid g, double u, double v, byte kind, double density) => Fill(g, u, v, new Brush(BrushMode.Paint, 0, 1, kind, Density: density));

    public static CellBox Fill(ReliefGrid g, double u, double v, Brush b, Func<double, double, bool>? within = null) => GroundStroke.Fill(g, u, v, b, within);

    public static CellBox Shape(ReliefGrid g, IReadOnlyList<(double u, double v)> outline, byte kind, double density) =>
        Shape(g, outline, new Brush(BrushMode.Paint, 0, 1, kind, Density: density));

    public static CellBox Shape(ReliefGrid g, IReadOnlyList<(double u, double v)> outline, Brush b) => GroundStroke.Shape(g, outline, b);

    public static double Falloff(double d, double hardness = 0)
    {
        double hard = Math.Clamp(hardness, 0, HardestBrush);
        if (d <= hard) return 1;
        double t = 1 - (d - hard) / (1 - hard);
        return t * t * (3 - 2 * t);
    }

    sealed class Window
    {
        int _x0, _y0, _w, _h, _reach;
        double[] _sums = Array.Empty<double>();

        public static Window Of(ReliefGrid g, int x0, int y0, int x1, int y1, int reach)
        {
            var w = new Window { _x0 = Math.Max(0, x0 - reach), _y0 = Math.Max(0, y0 - reach), _reach = reach };
            w._w = Math.Min(g.Cols - 1, x1 + reach) - w._x0 + 1;
            w._h = Math.Min(g.Rows - 1, y1 + reach) - w._y0 + 1;
            w._sums = new double[(w._w + 1) * (w._h + 1)];
            for (int y = 0; y < w._h; y++)
            {
                double row = 0;
                for (int x = 0; x < w._w; x++)
                {
                    row += g.H[(w._y0 + y) * g.Cols + w._x0 + x];
                    w._sums[(y + 1) * (w._w + 1) + x + 1] = w._sums[y * (w._w + 1) + x + 1] + row;
                }
            }
            return w;
        }

        public float Mean(int x, int y)
        {
            int ax = Math.Max(0, x - _reach - _x0), ay = Math.Max(0, y - _reach - _y0), bx = Math.Min(_w, x + _reach + 1 - _x0), by = Math.Min(_h, y + _reach + 1 - _y0);
            int across = _w + 1;
            double sum = _sums[by * across + bx] - _sums[ay * across + bx] - _sums[by * across + ax] + _sums[ay * across + ax];
            return (float)(sum / ((bx - ax) * (by - ay)));
        }
    }

    public static CellBox Stroke(ReliefGrid g, IReadOnlyList<(double u, double v)> points, double radiusCells, Brush b)
    {
        var box = CellBox.None;
        if (points.Count == 0) return box;
        if (b.Mode == BrushMode.Paint) return GroundStroke.Lay(g, points, HalfPainted(radiusCells), b);
        var level = b.Mode == BrushMode.Flatten && b.Level == null ? b with { Level = g.HeightAt(points[0].u, points[0].v) } : b;
        double spacing = Spacing(radiusCells);
        var last = points[0];
        box = box.Union(Dab(g, last.u, last.v, radiusCells, level));
        for (int i = 1; i < points.Count; i++)
        {
            var p = points[i];
            int steps = Math.Max(1, (int)Math.Ceiling(Run(g, last, p) / spacing));
            for (int k = 1; k <= steps; k++)
            {
                double t = k / (double)steps;
                box = box.Union(Dab(g, last.u + (p.u - last.u) * t, last.v + (p.v - last.v) * t, radiusCells, level));
            }
            last = p;
        }
        return box;
    }

    public const double LeastBandCells = 1;

    public static int TimesFiner(ReliefGrid g, double halfBandCells)
    {
        int times = 1;
        while (g.CanBeFiner(times * 2) && halfBandCells * times < LeastBandCells) times *= 2;
        return times;
    }

    public static CellBox Band(ReliefGrid g, IReadOnlyList<(double u, double v)> points, double halfCells, Brush b) => GroundStroke.Lay(g, points, halfCells, b with { Tip = BrushTip.Round });

    public static double HalfPainted(double radiusCells) => radiusCells * PaintEdge;

    public static double Run(ReliefGrid g, (double u, double v) from, (double u, double v) to)
    {
        double du = (to.u - from.u) * (g.Cols - 1), dv = (to.v - from.v) * (g.Rows - 1);
        return Math.Sqrt(du * du + dv * dv);
    }
}
