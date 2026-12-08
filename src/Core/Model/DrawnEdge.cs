namespace KTable.Core.Model;

public static class DrawnEdge
{
    public const int FromTimes = 4;
    const int Across = 4, Before = 1;
    const double Fall = 1;

    public static double[] Weights(int times)
    {
        var weights = new double[times * times * Across * Across];
        for (int py = 0; py < times; py++)
            for (int px = 0; px < times; px++)
                for (int j = 0; j < Across; j++)
                    for (int i = 0; i < Across; i++)
                    {
                        double dx = px / (double)times - (i - Before), dy = py / (double)times - (j - Before);
                        weights[((py * times + px) * Across + j) * Across + i] = Math.Exp(-(dx * dx + dy * dy) * Fall);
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
                byte kind = kinds[Math.Clamp(by - Before + j, 0, rows - 1) * cols + Math.Clamp(bx - Before + i, 0, cols - 1)];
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
            if (seen[at] == near) most = score[at];
        for (int at = 0; at < found; at++)
            if (score[at] > most)
            {
                most = score[at];
                best = seen[at];
            }
        return best == near ? nearest : Closest(kinds, cols, rows, bx, by, x % times / (double)times, y % times / (double)times, best, nearest);
    }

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
