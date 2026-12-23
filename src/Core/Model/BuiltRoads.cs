namespace KTable.Core.Model;

[Flags]
public enum RoadEnds { None = 0, Start = 1, End = 2, Both = Start | End }

public static class BuiltRoads
{
    public const string FindsWay = "findsWay", Joins = "joins";
    public static readonly IReadOnlyList<string> Roads = ["track", "lane", "street", "road", "chaussee", "highway", "railway", "trench", "wire"];
    const double BayM = 7, TraverseM = 3.5, StepM = 2.6;

    static bool Wayless(string cls) => cls is "railway" or "trench" or "wire";
    const double MouthLong = 8, MouthWide = 3.2;
    public static readonly IReadOnlyList<string> Waters = ["stream", "river"];
    const int Rounds = 2, MostWanders = 4000, MostSamples = 40000, MostAvenueTrees = 2000;
    const double Corner = 0.25, KeepWithinCells = 0.35, DrawnWithinM = 1, FordWithinM = 25, SampleEveryM = 4, JoinWithinM = 30, EndWithinM = 60, DeadEndM = 6;
    const double WanderEveryM = 90, TrackWanderM = 7, RoadWanderM = 3.5, StreamWanderM = 12, RiverWanderM = 20;
    const double WaysideM = 7, WaysideShare = 0.6, AvenueM = 9, AvenueOffM = 4.6, AvenueClearM = 1.5;
    const double TrackHalfM = 3, RoadHalfM = 5, ChausseeHalfM = 8, StreamHalfM = 3, RiverHalfM = 12, ClearM = 3;

    public static bool IsWater(string cls) => Waters.Contains(cls);

    public static double HalfWidthM(string cls) => cls switch { "track" or "lane" or "trench" or "wire" => TrackHalfM, "chaussee" or "highway" => ChausseeHalfM, "stream" => StreamHalfM, "river" => RiverHalfM, _ => RoadHalfM } + ClearM;

    public static RoadEnds JoinsOf(BuiltThing road) => (RoadEnds)(int)road.Setting(Joins, (int)RoadEnds.Both) & RoadEnds.Both;

    public static BuiltThing Lay(BuiltSite site, string sheet, IReadOnlyList<Spot> waypoints, string cls, bool findsWay, string? surface, RoadEnds joins = RoadEnds.Both)
    {
        var laid = Lay(site, sheet, waypoints, cls, findsWay, joins);
        foreach (var line in laid.Parts.Where(p => p.Kind == PartKinds.Line && p.Class == cls)) line.Surface = Looks.Surface(surface);
        if (!IsWater(cls))
            foreach (var bridge in laid.Parts.Where(p => p.Kind == PartKinds.Sign && p.Class == "bridge")) bridge.Surface = BuiltSite.BridgeSurface(site.Manner, cls, Looks.Surface(surface));
        return laid;
    }

    public static BuiltThing? Extended(BuiltSite site, BuiltThing old, IReadOnlyList<Spot> asked, string cls, bool findsWay, string? surface, RoadEnds joins = RoadEnds.Both)
    {
        if (old.Kind != BuiltKinds.Road || asked.Count < 2 || old.Parts.Any(p => p.Kept) || old.Parts.FirstOrDefault(p => p.Kind == PartKinds.Line && p.Class == cls) is not { } line) return null;
        var was = BuiltGeometry.Points(old.Outline).Select(Spot.Of).ToList();
        var run = BuiltGeometry.Points(line.At).Select(Spot.Of).ToList();
        if (was.Count < 2 || run.Count < 2) return null;
        bool Ends(Spot at, Spot end) => (at - end).Length < site.M(EndWithinM) && (site.NearestRoad(end) is not var (_, reach) || reach > site.M(DeadEndM));
        bool starts = joins.HasFlag(RoadEnds.Start), ends = joins.HasFlag(RoadEnds.End), started = JoinsOf(old).HasFlag(RoadEnds.Start), ended = JoinsOf(old).HasFlag(RoadEnds.End);
        (List<Spot> Course, bool Start, bool End)? whole = starts && Ends(asked[0], run[^1]) ? ([.. was, .. asked.Skip(1)], started, ends)
            : starts && Ends(asked[0], run[0]) ? ([.. asked.Skip(1).Reverse(), .. was], ends, ended)
            : ends && Ends(asked[^1], run[0]) ? ([.. asked.Take(asked.Count - 1), .. was], starts, ended)
            : ends && Ends(asked[^1], run[^1]) ? ([.. was, .. asked.Take(asked.Count - 1).Reverse()], started, starts) : null;
        if (whole is not var (course, start, end)) return null;
        var joined = (start ? RoadEnds.Start : RoadEnds.None) | (end ? RoadEnds.End : RoadEnds.None);
        var longer = Lay(site, old.Sheet, course, cls, findsWay || old.Setting(FindsWay, 0) > 0, surface ?? line.Surface, joined);
        if (longer.Parts.Count == 0) return null;
        longer.Id = old.Id;
        longer.Name = old.Name;
        foreach (var (name, value) in old.Settings.Where(setting => setting.Key != Joins)) longer.Settings.TryAdd(name, value);
        return longer;
    }

    public static BuiltThing Lay(BuiltSite site, string sheet, IReadOnlyList<Spot> waypoints, string cls, bool findsWay, RoadEnds joins = RoadEnds.Both)
    {
        var thing = new BuiltThing
        {
            Sheet = sheet, Kind = IsWater(cls) ? BuiltKinds.Water : BuiltKinds.Road, Settings = { [FindsWay] = findsWay ? 1 : 0 },
            Outline = BuiltGeometry.Flat(waypoints.Select(w => w.Stored)),
        };
        if (joins != RoadEnds.Both) thing.Settings[Joins] = (int)joins;
        if (!IsWater(cls)) Footings.Marking(thing).Settings[Manners.Setting] = site.Manner;
        if (waypoints.Count < (IsWater(cls) && findsWay ? 1 : 2)) return thing;
        var through = IsWater(cls) || Wayless(cls) ? waypoints : Joined(site, waypoints, joins);
        var path = findsWay && site.Grid != null ? Found(site, through, cls) : through.ToList();
        if (path.Count < 2 && through.Count >= 2) path = through.ToList();
        if (path.Count < 2) return thing;
        if (cls is "trench" or "wire")
        {
            thing.Parts.Add(BuiltSite.Line(cls, cls == "trench" ? Defences.Crenellated(path, site.M(BayM), site.M(TraverseM), site.M(StepM)) : path));
            return thing;
        }
        double within = site.Grid == null ? 0 : site.Width / Math.Max(1, site.Grid.Cols - 1) * KeepWithinCells;
        if (!findsWay) within = Math.Min(within, site.M(DrawnWithinM));
        path = within > 0 ? Works.Straightened(Rounded(path), within) : Rounded(path);
        double wander = site.M(cls switch { "track" => TrackWanderM, "road" or "lane" => RoadWanderM, "stream" => StreamWanderM, "river" => RiverWanderM, _ => 0 });
        if (wander > 0 && !(findsWay && IsWater(cls))) path = Rounded(Wandering(site, path, wander, !IsWater(cls)));
        if (IsWater(cls) && RunsUp(site, path)) path.Reverse();
        if (findsWay && Hairpins.Climbs(cls)) path = Hairpins.Laid(site, path, Grades.Of(site.Manner, cls));
        thing.Parts.AddRange(Grades.Engineered(cls) ? Railworks.Laid(site, path, cls) : [BuiltSite.Line(cls, path)]);
        if (cls == "chaussee") thing.Parts.AddRange(Avenue(site, path, cls));
        thing.Parts.AddRange(WayClimbs.Holloways(site, path, cls));
        if (IsWater(cls) && Mouth(site, path, cls) is { } mouth) thing.Parts.Add(mouth);
        if (!IsWater(cls) && !Wayless(cls) && cls != "highway") thing.Parts.AddRange(Wayside(site, waypoints, through));
        thing.Parts.AddRange(IsWater(cls) ? RoadsCrossed(site, path, cls) : Crossings(site, path, cls));
        return thing;
    }

    static IEnumerable<BuiltPart> Avenue(BuiltSite site, List<Spot> path, string cls)
    {
        double off = site.M(Grades.HalfM(cls) + AvenueOffM), step = Every(site, AvenueM, path, MostAvenueTrees), on = step / 2;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var leg = path[i + 1] - path[i];
            for (; on < leg.Length; on += step)
                foreach (int side in new[] { 1, -1 })
                {
                    var at = path[i] + leg.Unit * on + leg.Unit.Left * (off * side);
                    if (site.Free(at, 0) && !(site.NearestRoad(at) is var (_, reach) && reach < off - site.M(AvenueClearM))) yield return BuiltSite.Sign("tree", at);
                }
            on -= leg.Length;
        }
    }

    static bool RunsUp(BuiltSite site, List<Spot> path) =>
        site.Sea(path[0]) != site.Sea(path[^1]) ? site.Sea(path[0]) : site.HeightAt(path[0]) < site.HeightAt(path[^1]);

    static BuiltPart? Mouth(BuiltSite site, List<Spot> path, string cls)
    {
        var flow = (path[^1] - path[^2]).Unit;
        double half = site.M(BuiltSite.WaterHalfM(cls));
        if (half <= 0 || !site.Sea(path[^1] + flow * half) && !site.Sea(path[^1])) return null;
        Spot back = path[^1] - flow * (half * MouthLong), wide = flow.Left * (half * MouthWide), narrow = flow.Left * half;
        return BuiltSite.Area("pond", [back - narrow, path[^1] - wide, path[^1] + flow * (half * 2), path[^1] + wide, back + narrow]);
    }

    static List<Spot> Joined(BuiltSite site, IReadOnlyList<Spot> waypoints, RoadEnds joins)
    {
        var joined = waypoints.ToList();
        var ends = site.Others.SelectMany(o => o.Parts).Where(BuiltSite.IsRoad).Select(p => BuiltGeometry.Points(p.At)).Where(p => p.Count >= 2)
            .SelectMany(p => new[] { Spot.Of(p[0]), Spot.Of(p[^1]) }).ToList();
        foreach (var (end, which) in new[] { (0, RoadEnds.Start), (joined.Count - 1, RoadEnds.End) })
        {
            if (!joins.HasFlag(which)) continue;
            var asked = joined[end];
            if (ends.Where(e => (e - asked).Length < site.M(EndWithinM)).OrderBy(e => (e - asked).Length).Select(e => (Spot?)e).FirstOrDefault() is { } met) joined[end] = met;
            else if (site.NearestRoad(asked) is var (at, reach) && reach < site.M(JoinWithinM)) joined[end] = at;
        }
        return joined;
    }

    static IEnumerable<BuiltPart> Wayside(BuiltSite site, IReadOnlyList<Spot> asked, IReadOnlyList<Spot> through)
    {
        foreach (int end in new[] { 0, asked.Count - 1 })
        {
            if (asked[end] == through[end] || through.Count < 2) continue;
            var along = (through[end] - through[end == 0 ? 1 : end - 1]).Unit;
            var dice = new Dice(through[end].Stored.X, through[end].Stored.Y);
            var at = through[end] - along * site.M(WaysideM) + along.Left * (site.M(WaysideM) * (dice.Chance(0.5) ? 1 : -1));
            if (dice.Chance(WaysideShare) && site.Free(at, 0)) yield return BuiltSite.Sign("shrine", at);
        }
    }

    static List<Spot> Wandering(BuiltSite site, List<Spot> path, double most, bool onLand)
    {
        double every = Every(site, WanderEveryM, path, MostWanders);
        var wandering = new List<Spot> { path[0] };
        for (int i = 0; i + 1 < path.Count; i++)
        {
            Spot a = path[i], b = path[i + 1];
            int steps = (int)((b - a).Length / every);
            var dice = new Dice(a.Stored.X ^ b.Stored.Y, a.Stored.Y ^ b.Stored.X);
            double swing = dice.Between(-1, 1);
            for (int s = 1; s < steps; s++)
            {
                double t = s / (double)steps;
                swing = Math.Clamp(swing + dice.Between(-0.6, 0.6), -1, 1);
                var at = a + (b - a) * t + (b - a).Unit.Left * (most * swing * Math.Sin(Math.PI * t));
                if (!onLand || site.Buildable(at)) wandering.Add(at);
            }
            wandering.Add(b);
        }
        return wandering;
    }

    static List<Spot> Found(BuiltSite site, IReadOnlyList<Spot> waypoints, string cls)
    {
        var grid = site.Grid!;
        var uv = waypoints.Select(w => (Math.Clamp(w.X / site.Width, 0, 1), Math.Clamp(w.Y / site.Height, 0, 1))).ToList();
        double cell = site.Width / Math.Max(1, grid.Cols - 1);
        var path = IsWater(cls) ? GroundRoute.River(grid, grid.H, uv[0], out _, 0) : GroundRoute.Road(grid, grid.H, cell / Math.Max(1e-9, site.HeightUnit), uv);
        return path.Select(p => new Spot(p.u * site.Width, p.v * site.Height)).ToList();
    }

    static double Every(BuiltSite site, double metres, IReadOnlyList<Spot> path, int most) =>
        Math.Max(site.M(metres), path.Zip(path.Skip(1), (a, b) => (b - a).Length).Sum() / most);

    static List<Spot> Rounded(List<Spot> path)
    {
        for (int round = 0; round < Rounds && path.Count > 2; round++)
        {
            var next = new List<Spot> { path[0] };
            for (int i = 0; i + 1 < path.Count; i++)
            {
                if (i > 0) next.Add(path[i] + (path[i + 1] - path[i]) * Corner);
                if (i + 2 < path.Count) next.Add(path[i] + (path[i + 1] - path[i]) * (1 - Corner));
            }
            next.Add(path[^1]);
            path = next;
        }
        return path;
    }

    static BuiltPart Over(BuiltSite site, string road, string water, Spot at, Spot along, Spot flow) =>
        road == "track" && water is "stream" or "ditch" ? BuiltSite.Sign("ford", at, Math.Atan2(along.Y, along.X)) : site.Bridge(at, along, flow, water, road, null);

    static IEnumerable<BuiltPart> RoadsCrossed(BuiltSite site, List<Spot> path, string cls)
    {
        for (int i = 0; i + 1 < path.Count; i++)
            foreach (var (a, b, road) in site.RoadsAlong(path[i], path[i + 1]))
                if (BuiltSite.Crossing(path[i], path[i + 1], a, b) is { } at) yield return Over(site, road, cls, at, b - a, path[i + 1] - path[i]);
    }

    static IEnumerable<BuiltPart> Crossings(BuiltSite site, List<Spot> path, string cls)
    {
        double step = Every(site, SampleEveryM, path, MostSamples);
        Spot? entered = null;
        Spot shore = path[0], landed = path[0];
        for (int i = 0; i + 1 < path.Count; i++)
        {
            foreach (var (a, b, water) in site.WatersAlong(path[i], path[i + 1]))
                if (BuiltSite.Crossing(path[i], path[i + 1], a, b) is { } over) yield return Over(site, cls, water, over, path[i + 1] - path[i], b - a);
            for (int s = 1, samples = Math.Max(1, (int)Math.Ceiling((path[i + 1] - path[i]).Length / step)); s <= samples; s++)
            {
                var at = path[i] + (path[i + 1] - path[i]) * (s / (double)samples);
                bool water = site.KindAt(at) == GroundKinds.Water;
                if (water && entered == null) (entered, landed) = (at, shore);
                else if (!water && entered is { } from)
                {
                    var across = at - from;
                    bool ford = cls == "track" && across.Length <= site.M(FordWithinM);
                    if (!site.Sea(from + across * 0.5)) yield return ford ? BuiltSite.Sign("ford", from + across * 0.5, Math.Atan2(across.Y, across.X)) : site.Bridge(landed, at, cls, null);
                    entered = null;
                }
                if (!water) shore = at;
            }
        }
    }

    internal static double Reach(BuiltPart part, IReadOnlyList<Spot> path)
    {
        var points = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
        var middle = new Spot(points.Average(p => p.X), points.Average(p => p.Y));
        double least = double.MaxValue;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            least = Math.Min(least, middle.FromSegment(path[i], path[i + 1]));
            for (int k = 0; k < points.Count && part.Kind != PartKinds.Sign; k++)
                if (BuiltSite.Crossing(path[i], path[i + 1], points[k], points[(k + 1) % points.Count]) != null) return 0;
        }
        return least;
    }

    public static BuiltThing? MadeWay(BuiltThing place, BuiltThing line, double unitsPerMetre)
    {
        if (place.Kind is not (BuiltKinds.Settlement or BuiltKinds.Details) || line.Parts.FirstOrDefault(p => p.Kind == PartKinds.Line) is not { } laid) return null;
        return Cleared(place, [BuiltGeometry.Points(laid.At).Select(Spot.Of).ToList()], HalfWidthM(laid.Class) * unitsPerMetre, true);
    }

    static readonly string[] Gapped = ["hedge", "ditch", "palisade", "fence", Settlements.GardenWall];

    public static BuiltThing? Cleared(BuiltThing place, IReadOnlyList<List<Spot>> paths, double half, bool cuts)
    {
        bool Near(BuiltPart part, double within) => paths.Any(path => Reach(part, path) < within);
        bool InTheWay(BuiltPart part) => part.Kind switch
        {
            PartKinds.Block => part.Class != "gatehouse" && Near(part, half),
            PartKinds.Area => part.Class is "garden" or "orchard" or "pond" or "yard" or "churchyard" && Near(part, half),
            PartKinds.Sign => part.Class is not ("bridge" or BuiltSite.Drawbridge or "ford" or "tower" or "cross" or "flag" or "gun") && Near(part, half),
            _ => part.Class == "fence" && Ringed(part) && paths.Any(path => Reach(part, path) <= 0),
        };
        bool Hedged(BuiltPart part) => cuts && part.Kind == PartKinds.Line && Array.IndexOf(Gapped, part.Class) >= 0
            && Legs(part).Any(leg => paths.Any(path => Across(leg.A, leg.B, path) != null));
        if (!place.Parts.Any(p => InTheWay(p) || Hedged(p))) return null;
        var cleared = place.Clone();
        cleared.Parts.RemoveAll(InTheWay);
        for (int i = cleared.Parts.Count - 1; i >= 0; i--)
        {
            if (!Hedged(cleared.Parts[i])) continue;
            var cut = paths.Aggregate(new List<BuiltPart> { cleared.Parts[i] }, (parts, path) => parts.SelectMany(part => Cut(part, path, half)).ToList());
            cleared.Parts.RemoveAt(i);
            cleared.Parts.InsertRange(i, cut);
        }
        return cleared;
    }

    static bool Ringed(BuiltPart part) => BuiltGeometry.Points(part.At) is { Count: > 2 } points && points[0] == points[^1];

    static IEnumerable<(Spot A, Spot B)> Legs(BuiltPart part)
    {
        var points = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
        for (int k = 0; k + 1 < points.Count; k++) yield return (points[k], points[k + 1]);
    }

    static Spot? Across(Spot a, Spot b, IReadOnlyList<Spot> path)
    {
        for (int i = 0; i + 1 < path.Count; i++)
            if (BuiltSite.Crossing(a, b, path[i], path[i + 1]) is { } at) return at;
        return null;
    }

    static IEnumerable<Spot> Crossings(Spot a, Spot b, IReadOnlyList<Spot> path)
    {
        for (int i = 0; i + 1 < path.Count; i++)
            if (BuiltSite.Crossing(a, b, path[i], path[i + 1]) is { } at) yield return at;
    }

    static IEnumerable<BuiltPart> Cut(BuiltPart hedge, IReadOnlyList<Spot> path, double half)
    {
        var points = BuiltGeometry.Points(hedge.At).Select(Spot.Of).ToList();
        var run = new List<Spot> { points[0] };
        BuiltPart Piece()
        {
            var piece = hedge.Clone();
            piece.At = BuiltSite.Line(hedge.Class, run).At;
            return piece;
        }
        for (int k = 1; k < points.Count; k++)
        {
            Spot from = points[k - 1], to = points[k], along = (to - from).Unit;
            foreach (var at in Crossings(from, to, path).OrderBy(c => (c - from).Length))
            {
                var stop = at - along * half;
                if (run.Count > 0 && (stop - run[^1]).Dot(along) > 0) run.Add(stop);
                if (run.Count > 1) yield return Piece();
                run = (to - at).Length > half ? [at + along * half] : [];
            }
            run.Add(to);
        }
        if (run.Count > 1) yield return Piece();
    }
}
