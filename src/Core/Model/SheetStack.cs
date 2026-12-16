namespace KTable.Core.Model;

public static class SheetStack
{
    const double Touching = 1e-3, Sliver = 0.002;

    public static List<SheetDef> TopDown(IEnumerable<SheetDef> sheets) => sheets.OrderByDescending(s => s.Z).ToList();

    public static int Above(IEnumerable<SheetDef> sheets) => sheets.Select(s => s.Z).DefaultIfEmpty(-1).Max() + 1;

    public static Dictionary<string, int> Levels(IEnumerable<SheetDef> sheets)
    {
        var rising = TopDown(sheets);
        rising.Reverse();
        var boxes = rising.ConvertAll(BoxOf);
        var near = Near(boxes);
        var levels = new Dictionary<string, int>();
        for (int i = 0; i < boxes.Count; i++)
        {
            int level = 0;
            foreach (int under in near[i])
                if (under < i && boxes[under].Overlaps(boxes[i])) level = Math.Max(level, levels[rising[under].Id] + 1);
            levels[rising[i].Id] = level;
        }
        return levels;
    }

    public static Dictionary<string, List<SheetDef>> Slivers(IEnumerable<SheetDef> sheets)
    {
        var stack = TopDown(sheets);
        var over = stack.ToDictionary(s => s.Id, _ => new List<SheetDef>());
        var boxes = stack.ConvertAll(BoxOf);
        var near = Near(boxes);
        for (int i = 0; i < boxes.Count; i++)
            foreach (int j in near[i])
                if (j > i && boxes[i].Meets(boxes[j]) && !boxes[i].Overlaps(boxes[j])) over[stack[j].Id].Add(stack[i]);
        return over;
    }

    static List<int>[] Near(List<Box> boxes)
    {
        var near = new List<int>[boxes.Count];
        var spans = new (double Left, double Right, double Low, double High)[boxes.Count];
        var across = new List<int>();
        var anywhere = new List<int>();
        for (int i = 0; i < boxes.Count; i++)
        {
            near[i] = new();
            var (left, right) = boxes[i].Along(1, 0);
            var (low, high) = boxes[i].Along(0, 1);
            spans[i] = (left, right, low, high);
            (double.IsFinite(left) && double.IsFinite(right) && double.IsFinite(low) && double.IsFinite(high) ? across : anywhere).Add(i);
        }
        across.Sort((a, b) => spans[a].Left.CompareTo(spans[b].Left));
        for (int at = 0; at < across.Count; at++)
        {
            int i = across[at];
            for (int next = at + 1; next < across.Count && spans[across[next]].Left <= spans[i].Right; next++)
            {
                int j = across[next];
                if (spans[j].Low > spans[i].High || spans[i].Low > spans[j].High) continue;
                near[i].Add(j);
                near[j].Add(i);
            }
        }
        foreach (int wild in anywhere)
            for (int i = 0; i < boxes.Count; i++)
            {
                if (i == wild || near[wild].Contains(i)) continue;
                near[wild].Add(i);
                near[i].Add(wild);
            }
        return near;
    }

    public static List<(SheetDef Sheet, int Z)> Placed(IEnumerable<SheetDef> sheets, string id, int place)
    {
        var stack = TopDown(sheets);
        int from = stack.FindIndex(s => s.Id == id);
        if (from < 0) return new();
        var moved = stack[from];
        stack.RemoveAt(from);
        stack.Insert(Math.Clamp(place, 0, stack.Count), moved);
        return stack.Select((s, i) => (Sheet: s, Z: stack.Count - 1 - i)).Where(x => x.Sheet.Z != x.Z).ToList();
    }

    readonly record struct Box(double X, double Z, double HalfW, double HalfH, double Cos, double Sin)
    {
        public (double Low, double High) Along(double ax, double az)
        {
            double mid = X * ax + Z * az, reach = HalfW * Math.Abs(Cos * ax + Sin * az) + HalfH * Math.Abs(-Sin * ax + Cos * az);
            return (mid - reach, mid + reach);
        }

        public bool Overlaps(Box o) => Over(o, Math.Max(Touching, Sliver * 2 * Math.Min(Math.Min(HalfW, HalfH), Math.Min(o.HalfW, o.HalfH))));

        public bool Meets(Box o) => Over(o, Touching);

        bool Over(Box o, double least) => !(Apart(o, Cos, Sin, least) || Apart(o, -Sin, Cos, least) || Apart(o, o.Cos, o.Sin, least) || Apart(o, -o.Sin, o.Cos, least));

        bool Apart(Box o, double ax, double az, double least)
        {
            var (mine, theirs) = (Along(ax, az), o.Along(ax, az));
            return Math.Min(mine.High, theirs.High) - Math.Max(mine.Low, theirs.Low) <= least;
        }
    }

    static Box BoxOf(SheetDef s)
    {
        double turn = s.RotDeg * Math.PI / 180;
        return new Box(s.Pos.X, s.Pos.Z, s.Size.W / 2, s.Size.H / 2, Math.Cos(turn), Math.Sin(turn));
    }
}
