namespace KTable.Core.Model;

public static class DrawnEdge
{
    const int Across = 4, Before = 1, WidenReach = 2;
    const double Fall = 1, Reach = 2, Tie = 1e-9, Steepness = 0.88;

    readonly record struct Painted(GroundCells Cells, int Cols, int Rows)
    {
        public int At(int x, int y) => Math.Clamp(y, 0, Rows - 1) * Cols + Math.Clamp(x, 0, Cols - 1);

        public byte Kind(int x, int y) => Cells.Kind[At(x, y)];

        public void Set(int at, GroundCells from, int own, byte hold) =>
            (Cells.Kind[at], Cells.Salt[at], Cells.Detail[at], Cells.Hold[at]) = (from.Kind[own], from.Salt[own], from.Detail[own], hold);
    }

    public static double Share(double off)
    {
        double inside = Math.Max(0, Reach * Reach - off * off) * Fall;
        return Math.Exp(-Reach * Reach * Fall) * (Math.Exp(inside) - 1 - inside);
    }

    static double[] Weights(int times)
    {
        var weights = new double[times * times * Across * Across];
        for (int py = 0; py < times; py++)
            for (int px = 0; px < times; px++)
                for (int j = 0; j < Across; j++)
                    for (int i = 0; i < Across; i++)
                    {
                        double dx = px / (double)times - (i - Before), dy = py / (double)times - (j - Before);
                        weights[((py * times + px) * Across + j) * Across + i] = Share(dx) * Share(dy);
                    }
        return weights;
    }

    public static void Refine(GroundCells cells, int cols, int rows, GroundCells into, int fineCols, int fineRows, int times, CellBox box)
    {
        var reach = box.Grow(WidenReach).Clip(fineCols, fineRows);
        if (reach.Empty) return;
        var coarse = new Painted(cells, cols, rows);
        var fine = new Painted(new GroundCells(reach.Width * reach.Height), reach.Width, reach.Height);
        var weights = Weights(times);
        for (int by = reach.Y0 / times; by <= reach.Y1 / times; by++)
            for (int bx = reach.X0 / times; bx <= reach.X1 / times; bx++)
            {
                bool one = OneKind(coarse, bx, by);
                for (int y = Math.Max(reach.Y0, by * times); y <= Math.Min(reach.Y1, by * times + times - 1); y++)
                    for (int x = Math.Max(reach.X0, bx * times); x <= Math.Min(reach.X1, bx * times + times - 1); x++)
                    {
                        int nearest = coarse.At((x + times / 2) / times, (y + times / 2) / times);
                        var (own, hold) = one ? (nearest, GroundHold.Whole) : Source(coarse, x, y, times, weights, nearest);
                        fine.Set((y - reach.Y0) * reach.Width + x - reach.X0, cells, own, hold);
                    }
            }
        Widen(cells, cols, rows, fine.Cells, reach, times);
        for (int y = box.Y0; y <= box.Y1; y++)
            for (int x = box.X0; x <= box.X1; x++)
            {
                int own = (y - reach.Y0) * reach.Width + x - reach.X0;
                new Painted(into, fineCols, fineRows).Set(y * fineCols + x, fine.Cells, own, fine.Cells.Hold[own]);
            }
    }

    static bool OneKind(Painted coarse, int bx, int by)
    {
        byte kind = coarse.Kind(bx, by);
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
                if (coarse.Kind(bx - Before + i, by - Before + j) != kind) return false;
        return true;
    }

    static (int Own, byte Hold) Source(Painted coarse, int x, int y, int times, double[] weights, int nearest)
    {
        int bx = x / times, by = y / times, phase = (y % times * times + x % times) * Across * Across;
        Span<byte> seen = stackalloc byte[Across * Across];
        Span<double> score = stackalloc double[Across * Across];
        int found = 0;
        double all = 0;
        bool measured = false;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
            {
                int cell = coarse.At(bx - Before + i, by - Before + j);
                byte kind = coarse.Cells.Kind[cell], hold = coarse.Cells.Hold[cell];
                int at = 0;
                while (at < found && seen[at] != kind) at++;
                if (at == found)
                {
                    seen[found] = kind;
                    score[found++] = 0;
                }
                double weight = weights[phase + j * Across + i];
                all += weight;
                score[at] += weight * GroundHold.Share(hold);
                measured |= hold != GroundHold.Whole;
            }
        byte near = coarse.Cells.Kind[nearest];
        int best = seen[..found].IndexOf(near);
        for (int at = 0; at < found; at++)
            if (score[at] > score[best] + Tie) best = at;
        double next = 0;
        for (int at = 0; at < found; at++)
            if (at != best) next = Math.Max(next, score[at]);
        var held = measured ? GroundHold.Of((score[best] - next) / all / Steepness * times) : GroundHold.Whole;
        return (seen[best] == near ? nearest : Closest(coarse, x / (double)times, y / (double)times, seen[best], nearest), held);
    }

    public static void Widen(GroundCells cells, int cols, int rows, GroundCells into, CellBox reach, int times)
    {
        var (coarse, fine, weights) = (new Painted(cells, cols, rows), new Painted(into, reach.Width, reach.Height), Weights(times));
        var narrow = new List<(int X, int Y, byte Kind, byte Salt, byte Detail)>();
        for (int y = 0; y < fine.Rows; y++)
            for (int x = 0; x < fine.Cols; x++)
            {
                int at = y * fine.Cols + x;
                if (fine.Cells.Hold[at] == GroundHold.Whole && Narrow(fine, x, y)) narrow.Add((x, y, fine.Cells.Kind[at], fine.Cells.Salt[at], fine.Cells.Detail[at]));
            }
        foreach (var (x, y, kind, salt, detail) in narrow)
        {
            int towardX = 0, towardY = 0, cx = x + reach.X0, cy = y + reach.Y0;
            double most = -1;
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    if (x + sx < 0 || x + sx >= fine.Cols || y + sy < 0 || y + sy >= fine.Rows) continue;
                    double share = Share(coarse, cx + sx, cy, times, weights, kind) + Share(coarse, cx, cy + sy, times, weights, kind) + Share(coarse, cx + sx, cy + sy, times, weights, kind);
                    if (share <= most + Tie) continue;
                    (most, towardX, towardY) = (share, sx, sy);
                }
            if (most < 0) continue;
            foreach (int at in new[] { fine.At(x + towardX, y), fine.At(x, y + towardY), fine.At(x + towardX, y + towardY) })
                (fine.Cells.Kind[at], fine.Cells.Salt[at], fine.Cells.Detail[at], fine.Cells.Hold[at]) = (kind, salt, detail, GroundHold.Whole);
        }
    }

    static bool Narrow(Painted fine, int x, int y)
    {
        byte kind = fine.Kind(x, y);
        for (int sy = -1; sy <= 1; sy += 2)
            for (int sx = -1; sx <= 1; sx += 2)
                if (fine.Kind(x + sx, y) == kind && fine.Kind(x, y + sy) == kind && fine.Kind(x + sx, y + sy) == kind) return false;
        return true;
    }

    static double Share(Painted coarse, int x, int y, int times, double[] weights, byte kind)
    {
        int bx = x / times, by = y / times, phase = (y % times * times + x % times) * Across * Across;
        double share = 0;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
                if (coarse.Kind(bx - Before + i, by - Before + j) == kind) share += weights[phase + j * Across + i];
        return share;
    }

    static int Closest(Painted coarse, double x, double y, byte kind, int otherwise)
    {
        int from = otherwise, bx = (int)x, by = (int)y;
        double least = double.MaxValue;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
            {
                int at = coarse.At(bx - Before + i, by - Before + j);
                double dx = x - bx - (i - Before), dy = y - by - (j - Before), far = dx * dx + dy * dy;
                if (coarse.Cells.Kind[at] != kind || far >= least) continue;
                least = far;
                from = at;
            }
        return from;
    }
}
