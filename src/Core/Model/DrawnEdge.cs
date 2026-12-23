namespace KTable.Core.Model;

public static class DrawnEdge
{
    public const int FromTimes = 2;
    const int Across = 4, Before = 1;
    const double Fall = 1, Reach = 2, Tie = 1e-9;

    public static double Share(double off)
    {
        double inside = Math.Max(0, Reach * Reach - off * off) * Fall;
        return Math.Exp(-Reach * Reach * Fall) * (Math.Exp(inside) - 1 - inside);
    }

    public static double[] Weights(int times)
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

    public static int Source(byte[] kinds, int cols, int rows, int x, int y, int times, double[] weights, int nearest)
    {
        int bx = x / times, by = y / times, phase = (y % times * times + x % times) * Across * Across;
        Span<byte> seen = stackalloc byte[Across * Across];
        Span<double> score = stackalloc double[Across * Across];
        int found = 0;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
            {
                byte kind = At(kinds, cols, rows, bx - Before + i, by - Before + j);
                int at = 0;
                while (at < found && seen[at] != kind) at++;
                if (at == found)
                {
                    seen[found] = kind;
                    score[found++] = 0;
                }
                score[at] += weights[phase + j * Across + i];
            }
        byte near = kinds[nearest];
        if (found == 1) return nearest;
        byte best = near;
        double most = 0;
        for (int at = 0; at < found; at++)
            if (seen[at] == near) most = score[at] + Tie;
        for (int at = 0; at < found; at++)
            if (score[at] > most)
            {
                most = score[at];
                best = seen[at];
            }
        return best == near ? nearest : Closest(kinds, cols, rows, bx, by, x % times / (double)times, y % times / (double)times, best, nearest);
    }

    public static void Widen(byte[] kinds, int cols, int rows, GroundCells fine, int fineCols, int fineRows, int times, double[] weights)
    {
        var narrow = new List<(int At, byte Kind, byte Salt, byte Detail)>();
        for (int y = 0; y < fineRows; y++)
            for (int x = 0; x < fineCols; x++)
                if (Narrow(fine.Kind, fineCols, fineRows, x, y)) narrow.Add((y * fineCols + x, fine.Kind[y * fineCols + x], fine.Salt[y * fineCols + x], fine.Detail[y * fineCols + x]));
        foreach (var cell in narrow)
        {
            int x = cell.At % fineCols, y = cell.At / fineCols, towardX = 0, towardY = 0;
            double most = -1;
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    if (x + sx < 0 || x + sx >= fineCols || y + sy < 0 || y + sy >= fineRows) continue;
                    double share = Share(kinds, cols, rows, x + sx, y, times, weights, cell.Kind) + Share(kinds, cols, rows, x, y + sy, times, weights, cell.Kind)
                        + Share(kinds, cols, rows, x + sx, y + sy, times, weights, cell.Kind);
                    if (share <= most + Tie) continue;
                    (most, towardX, towardY) = (share, sx, sy);
                }
            if (most < 0) continue;
            Set(fine, cell.At + towardX, cell);
            Set(fine, cell.At + towardY * fineCols, cell);
            Set(fine, cell.At + towardY * fineCols + towardX, cell);
        }
    }

    static void Set(GroundCells fine, int at, (int At, byte Kind, byte Salt, byte Detail) cell) => (fine.Kind[at], fine.Salt[at], fine.Detail[at]) = (cell.Kind, cell.Salt, cell.Detail);

    static bool Narrow(byte[] kinds, int cols, int rows, int x, int y)
    {
        byte kind = kinds[y * cols + x];
        for (int sy = -1; sy <= 1; sy += 2)
            for (int sx = -1; sx <= 1; sx += 2)
                if (At(kinds, cols, rows, x + sx, y) == kind && At(kinds, cols, rows, x, y + sy) == kind && At(kinds, cols, rows, x + sx, y + sy) == kind) return false;
        return true;
    }

    static double Share(byte[] kinds, int cols, int rows, int x, int y, int times, double[] weights, byte kind)
    {
        int bx = x / times, by = y / times, phase = (y % times * times + x % times) * Across * Across;
        double share = 0;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
                if (At(kinds, cols, rows, bx - Before + i, by - Before + j) == kind) share += weights[phase + j * Across + i];
        return share;
    }

    static byte At(byte[] kinds, int cols, int rows, int x, int y) => kinds[Math.Clamp(y, 0, rows - 1) * cols + Math.Clamp(x, 0, cols - 1)];

    static int Closest(byte[] kinds, int cols, int rows, int bx, int by, double fx, double fy, byte kind, int otherwise)
    {
        int from = otherwise;
        double least = double.MaxValue;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
            {
                int at = Math.Clamp(by - Before + j, 0, rows - 1) * cols + Math.Clamp(bx - Before + i, 0, cols - 1);
                double dx = fx - (i - Before), dy = fy - (j - Before), far = dx * dx + dy * dy;
                if (kinds[at] != kind || far >= least) continue;
                least = far;
                from = at;
            }
        return from;
    }
}
