using System;
using System.Collections.Generic;
using System.Linq;
using KTable.Core.Model;

namespace KTable.App;

static class SheetPlan
{
    public readonly record struct Sheet(TileIndex Index, bool Alpha, int? Sought, float Far)
    {
        public int Coarsest => Index.Levels.Count - 1;
        public long At(int level) => SheetPicture.BytesAt(Index, level, Alpha);
    }

    public static int[] Levels(IReadOnlyList<Sheet> sheets, long budget)
    {
        var level = new int[sheets.Count];
        long used = 0;
        for (int i = 0; i < level.Length; i++)
        {
            level[i] = sheets[i].Coarsest;
            used += sheets[i].At(level[i]);
        }
        var nearest = Enumerable.Range(0, level.Length).OrderBy(i => sheets[i].Far).ToArray();
        int deepest = level.Length == 0 ? 0 : level.Max();
        for (int to = deepest - 1; to >= 0; to--)
            foreach (int i in nearest)
                if (sheets[i].Sought is { } sought) Sharpen(i, Math.Max(to, sought));
        for (int to = deepest - 1; to >= 0; to--)
            foreach (int i in nearest) Sharpen(i, to);
        return level;

        void Sharpen(int i, int to)
        {
            if (level[i] <= to) return;
            long more = sheets[i].At(to) - sheets[i].At(level[i]);
            if (used + more > budget) return;
            used += more;
            level[i] = to;
        }
    }
}
