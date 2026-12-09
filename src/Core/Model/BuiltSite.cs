namespace KTable.Core.Model;

public readonly record struct Spot(double X, double Y)
{
    public static Spot operator +(Spot a, Spot b) => new(a.X + b.X, a.Y + b.Y);
    public static Spot operator -(Spot a, Spot b) => new(a.X - b.X, a.Y - b.Y);
    public static Spot operator *(Spot a, double k) => new(a.X * k, a.Y * k);
    public override string ToString() => FormattableString.Invariant($"({X:0.###}, {Y:0.###})");
    public double Length => Math.Sqrt(X * X + Y * Y);
    public Spot Unit => Length > 1e-12 ? this * (1 / Length) : new(1, 0);
    public Spot Left => new(Y, -X);
    public double Dot(Spot o) => X * o.X + Y * o.Y;
    public Spot Turned(double radians) => new(X * Math.Cos(radians) - Y * Math.Sin(radians), X * Math.Sin(radians) + Y * Math.Cos(radians));
    public static Spot Toward(double radians) => new(Math.Cos(radians), Math.Sin(radians));
    public SheetPoint Stored => new(BuiltGeometry.Stored(X), BuiltGeometry.Stored(Y));
    public static Spot Of(SheetPoint p) => new(p.X / (double)BuiltGeometry.PerUnit, p.Y / (double)BuiltGeometry.PerUnit);

    public double FromSegment(Spot a, Spot b)
    {
        var ab = b - a;
        double t = Math.Clamp((this - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-18), 0, 1);
        return (this - (a + ab * t)).Length;
    }
}

public sealed class Dice
{
    ulong _state;

    public Dice(int seed, int stream = 0)
    {
        _state = unchecked((ulong)seed * 6364136223846793005UL + (ulong)stream * 1442695040888963407UL + 0x9E3779B97F4A7C15UL);
        Next();
    }

    public double Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 7;
        _state ^= _state << 17;
        return (_state >> 11) / (double)(1UL << 53);
    }

    public double Between(double low, double high) => low + (high - low) * Next();

    public bool Chance(double share) => Next() < share;

    public int Below(int count) => Math.Min(count - 1, (int)(Next() * count));
}

public sealed class BuiltSite
{
    public const double SteepestBuilt = 0.577;
    const double WaterRoomM = 6, DryRoom = 1.15, WayRoom = 0.5;
    const double DryStride = 0.7;
    const int DryBearings = 16, DryRings = 5, MostDrySteps = 24;
    static readonly string[] RoadClasses = ["track", "lane", "street", "road", "chaussee", "highway"];
    static readonly string[] WaterClasses = ["stream", "river", "moat", "ditch"];
    List<(Spot A, Spot B, string Class)>? _waters, _roads, _defences;
    List<(Spot At, double Reach)>? _stands, _standing;
    List<(Spot At, double Reach, List<Spot>? Ring)>? _places;
    List<(Spot A, Spot B, double Half)>? _ways;
    List<(List<Spot> Ring, Spot Low, Spot High)>? _banks;
    Indexed? _pathIndex, _standIndex;

    public required double Width { get; init; }
    public required double Height { get; init; }
    public required double UnitsPerMetre { get; init; }
    public ReliefGrid? Grid { get; init; }
    public double HeightUnit { get; init; } = 1;
    public IReadOnlyList<BuiltThing> Others { get; init; } = [];
    public IReadOnlyList<BuiltThing> Elders { get; init; } = [];
    public int Manner { get; init; }
    public int Kin => Manners.Kin(Manner);
    public double Farming { get; init; } = 1;
    public double Town { get; init; }
    public Ways Ways => Ways.Of(Manner);
    public int Epoch => Manners.Named(Manner).Epoch;
    public bool Modern => Epoch == Manners.Modern;

    BuiltSite Again(ReliefGrid? grid, IReadOnlyList<BuiltThing> others, int manner, double farming, double town, Wealth? means = null) => new()
    {
        Width = Width, Height = Height, UnitsPerMetre = UnitsPerMetre, Grid = grid, HeightUnit = HeightUnit, Others = others, Elders = Elders, Manner = manner, Farming = farming, Town = town,
        Means = means ?? Means, Bounds = Bounds, BoundRoom = BoundRoom,
    };

    public IReadOnlyList<Spot>? Bounds { get; init; }
    public double BoundRoom { get; init; }

    public BuiltSite Bounded(IReadOnlyList<Spot>? ring, double room) => new()
    {
        Width = Width, Height = Height, UnitsPerMetre = UnitsPerMetre, Grid = Grid, HeightUnit = HeightUnit, Others = Others, Elders = Elders, Manner = Manner, Farming = Farming, Town = Town,
        Means = Means, Bounds = ring, BoundRoom = room,
    };

    bool Bound(Spot p) => Bounds == null || (BoundRoom > 0 ? Outlines.Depth(Bounds, p) >= BoundRoom : Outlines.Inside(Bounds, p));

    public Wealth? Means { get; init; }

    public double WealthAt(Spot p) => Means?.At(p, this) ?? (Wealth.RichFrom + Wealth.PoorBelow) / 2;

    public BuiltSite Moneyed(Wealth means) => Again(Grid, Others, Manner, Farming, Town, means);

    public BuiltSite With(ReliefGrid? grid, IReadOnlyList<BuiltThing> others) => Again(grid, others, Manner, Farming, Town);

    public BuiltSite In(int manner) => manner == Manner ? this : Again(Grid, Others, manner, Farming, Town);

    public BuiltSite Near(Spot centre, double reach)
    {
        double x0 = centre.X - reach, y0 = centre.Y - reach, x1 = centre.X + reach, y1 = centre.Y + reach;
        bool In(Spot p) => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1;
        if (Others.All(t => t.Parts.All(p => BuiltGeometry.Points(p.At).All(q => In(Spot.Of(q)))))) return this;
        var near = new List<BuiltThing>();
        foreach (var thing in Others)
        {
            var kept = new List<BuiltPart>();
            foreach (var part in thing.Parts)
            {
                var points = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
                if (part.Kind != PartKinds.Line) { if (points.Any(In)) kept.Add(part); continue; }
                var run = new List<Spot>();
                void Close()
                {
                    if (run.Count >= 2) kept.Add(Cut(part, run));
                    run = [];
                }
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    if (Clipped(points[i], points[i + 1], x0, y0, x1, y1) is not var (a, b)) { Close(); continue; }
                    if (run.Count == 0 || run[^1] != a) { Close(); run.Add(a); }
                    run.Add(b);
                }
                Close();
            }
            if (kept.Count == 0) continue;
            var copy = thing.Clone();
            copy.Parts = kept;
            near.Add(copy);
        }
        return Again(Grid, near, Manner, Farming, Town);
    }

    static BuiltPart Cut(BuiltPart part, List<Spot> run)
    {
        var cut = part.Clone();
        cut.At = BuiltGeometry.Flat(run.Select(s => s.Stored));
        return cut;
    }

    static (Spot, Spot)? Clipped(Spot a, Spot b, double x0, double y0, double x1, double y1)
    {
        double t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
        foreach (var (p, q) in new[] { (-dx, a.X - x0), (dx, x1 - a.X), (-dy, a.Y - y0), (dy, y1 - a.Y) })
        {
            if (p == 0) { if (q < 0) return null; continue; }
            double r = q / p;
            if (p < 0) { if (r > t1) return null; t0 = Math.Max(t0, r); }
            else { if (r < t0) return null; t1 = Math.Min(t1, r); }
        }
        return (t0 == 0 ? a : a + (b - a) * t0, t1 == 1 ? b : a + (b - a) * t1);
    }

    public BuiltSite Farmed(double farming) => Again(Grid, Others, Manner, Math.Clamp(farming, 0, 1), Town);

    public BuiltSite Settled(double radius, double houses)
    {
        double town = UnitsPerMetre > 0 ? Ways.Town(radius / UnitsPerMetre, houses, Modern) : 0;
        return Again(Grid, Others, Manner, Ways.Farming(town), town);
    }

    public bool Does(Spot at, int salt, double share) => Roll(at, salt).Chance(share);

    public double M(double metres) => metres * UnitsPerMetre;

    public static Dice Roll(Spot at, int salt) => new(unchecked((int)Math.Round(at.X * 1000) * 73856093 ^ (int)Math.Round(at.Y * 1000) * 19349663), salt);

    public bool Inside(Spot p) => p.X >= 0 && p.Y >= 0 && p.X <= Width && p.Y <= Height;

    public byte KindAt(Spot p) => Grid == null || !Inside(p) ? GroundKinds.None : Grid.KindAt(p.X / Width, p.Y / Height);

    public double HeightAt(Spot p) => Grid == null ? 0 : Grid.HeightAt(p.X / Width, p.Y / Height) * HeightUnit;

    public Spot Downhill(Spot p)
    {
        double step = Grid == null ? 1 : Width / Math.Max(1, Grid.Cols - 1);
        return new((HeightAt(p - new Spot(step, 0)) - HeightAt(p + new Spot(step, 0))) / (2 * step), (HeightAt(p - new Spot(0, step)) - HeightAt(p + new Spot(0, step))) / (2 * step));
    }

    public bool Wet(Spot p) => KindAt(p) is GroundKinds.Water or GroundKinds.Marsh;

    public bool Sea(Spot p) => Grid != null && Inside(p) && KindAt(p) == GroundKinds.Water && GroundKinds.IsSea(Grid.DetailAt(p.X / Width, p.Y / Height));

    public bool Buildable(Spot p, double steepest = SteepestBuilt) => Inside(p) && !Wet(p) && Downhill(p).Length < steepest && Bound(p);

    public static bool IsRoad(BuiltPart part) => part.Kind == PartKinds.Line && Array.IndexOf(RoadClasses, part.Class) >= 0;

    public static bool IsWater(BuiltPart part) => part.Kind == PartKinds.Line && Array.IndexOf(WaterClasses, part.Class) >= 0;

    static IEnumerable<(Spot A, Spot B, string Class)> Legs(BuiltPart part)
    {
        var points = BuiltGeometry.Points(part.At);
        for (int i = 0; i + 1 < points.Count; i++) yield return (Spot.Of(points[i]), Spot.Of(points[i + 1]), part.Class);
    }

    IEnumerable<BuiltPart> Parts => Others.SelectMany(t => t.Parts);

    public IReadOnlyList<(Spot A, Spot B, string Class)> RoadLegs => _roads ??= Parts.Where(IsRoad).SelectMany(Legs).ToList();

    public IEnumerable<(Spot A, Spot B)> RoadSegments() => RoadLegs.Where(leg => leg.Class != "highway").Select(leg => (leg.A, leg.B));

    public IEnumerable<(Spot A, Spot B)> RailLegs => Parts.Where(part => part.Kind == PartKinds.Line && part.Class == "railway").SelectMany(Legs).Select(leg => (leg.A, leg.B));

    public IReadOnlyList<(Spot A, Spot B, string Class)> Waters => _waters ??= Parts.Where(IsWater).SelectMany(Legs).ToList();

    static readonly string[] DefenceClasses = [Works.Wall, Works.Palisade, Works.Rampart, Works.Ditch, Works.Trench, "wardwall", "fosse", Castles.Cut];

    public static bool IsDefence(BuiltPart part) => part.Kind == PartKinds.Line && Array.IndexOf(DefenceClasses, part.Class) >= 0;

    IReadOnlyList<(Spot A, Spot B, string Class)> DefenceLegs =>
        _defences ??= Others.Where(t => t.Kind != BuiltKinds.Details).SelectMany(t => t.Parts).Where(IsDefence).SelectMany(Legs).ToList();

    LegGrid DefenceGrid => _defenceGrid ??= new LegGrid(DefenceLegs.Select(leg => (leg.A, leg.B)), Width, Height);

    public bool DefenceAcross(Spot a, Spot b) => DefenceGrid.Along(a, b).Any(i => Crossing(a, b, DefenceLegs[i].A, DefenceLegs[i].B) != null);

    public static Spot? Crossing(Spot a, Spot b, Spot c, Spot d)
    {
        double sc = Side(c, d, a), sd = Side(c, d, b);
        return Side(a, b, c) * Side(a, b, d) < 0 && sc * sd < 0 ? a + (b - a) * (sc / (sc - sd)) : null;
    }

    LegGrid? _roadGrid, _waterGrid, _defenceGrid;

    LegGrid RoadGrid => _roadGrid ??= new LegGrid(RoadLegs.Select(leg => (leg.A, leg.B)), Width, Height);

    LegGrid WaterGrid => _waterGrid ??= new LegGrid(Waters.Select(leg => (leg.A, leg.B)), Width, Height);

    public IEnumerable<(Spot A, Spot B, string Class)> RoadsAlong(Spot a, Spot b) => RoadGrid.Along(a, b).Select(i => RoadLegs[i]);

    public IEnumerable<(Spot A, Spot B, string Class)> WatersAlong(Spot a, Spot b) => WaterGrid.Along(a, b).Select(i => Waters[i]);

    public (Spot At, double Reach)? NearestRoad(Spot p)
    {
        return RoadGrid.Nearest(p);
    }

    public (Spot Bank, double Reach)? NearestWater(Spot p)
    {
        return WaterGrid.Nearest(p);
    }

    static double Side(Spot a, Spot b, Spot p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

    public Spot? WaterCrossing(Spot a, Spot b) => WaterLeg(a, b)?.At;

    public (Spot At, Spot Flow, string Class)? WaterLeg(Spot a, Spot b)
    {
        foreach (var (c, d, cls) in Waters)
            if (Crossing(a, b, c, d) is { } over) return (over, d - c, cls);
        return null;
    }

    public static (Spot At, double Reach) Round(BuiltPart part)
    {
        var points = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
        var mid = new Spot(points.Average(p => p.X), points.Average(p => p.Y));
        return (mid, points.Max(p => (p - mid).Length));
    }

    List<(Spot At, double Reach)> Stands => _stands ??= Parts.Where(part => part.Kind == PartKinds.Block && part.At.Count >= 2).Select(Round).ToList();

    List<(Spot At, double Reach)> Standing => _standing ??= Others.SelectMany(o => o.Parts).Where(part => part.Kind == PartKinds.Block && part.At.Count >= 2).Select(Round).ToList();

    List<(Spot At, double Reach, List<Spot>? Ring)> Places => _places ??= Others.Where(BuiltThings.Named)
        .Select(o => BuiltThings.Round(o) is var (at, reach) ? (at, reach, Outlines.Of(o)) : default).Where(o => o.reach > 0).ToList();

    public bool InPlace(Spot p) => Places.Any(o => (o.At - p).Length < o.Reach && (o.Ring == null || Outlines.Inside(o.Ring, p)));

    static readonly Spot[] Compass = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    static double WayHalfM(string cls) => cls switch { "highway" => 6, "chaussee" => 4.75, "street" or "road" or "railway" => 3.25, "lane" or "causeway" => 1.8, "track" => 1.3, "path" => 0.7, "boulevard" => 7, _ => 0 };

    List<(Spot A, Spot B, double Half)> Paths => _ways ??= Others.SelectMany(o => o.Parts).Where(part => part.Kind == PartKinds.Line && WayHalfM(part.Class) > 0).SelectMany(part =>
    {
        var points = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
        return points.Zip(points.Skip(1), (a, b) => (a, b, M(WayHalfM(part.Class))));
    }).ToList();

    static double Off(Spot p, Spot a, Spot b)
    {
        var run = b - a;
        double along = run.Length <= 0 ? 0 : Math.Clamp(((p.X - a.X) * run.X + (p.Y - a.Y) * run.Y) / (run.Length * run.Length), 0, 1);
        return (p - (a + run * along)).Length;
    }

    sealed record Indexed(Nearby Grid, double Most);

    Indexed PathIndex => _pathIndex ??= IndexOf(Paths.Select(w => (Math.Min(w.A.X, w.B.X), Math.Min(w.A.Y, w.B.Y), Math.Max(w.A.X, w.B.X), Math.Max(w.A.Y, w.B.Y), w.Half)));

    Indexed StandIndex => _standIndex ??= IndexOf(Stands.Select(s => (s.At.X, s.At.Y, s.At.X, s.At.Y, s.Reach)));

    Indexed IndexOf(IEnumerable<(double X0, double Y0, double X1, double Y1, double Reach)> items)
    {
        var grid = new Nearby(M(Homes.NearCellM));
        double most = 0;
        int i = 0;
        foreach (var (x0, y0, x1, y1, reach) in items)
        {
            grid.Add(i++, x0, y0, x1, y1);
            most = Math.Max(most, reach);
        }
        return new Indexed(grid, most);
    }

    public bool OnWay(Spot p, double reach)
    {
        var (grid, most) = PathIndex;
        var paths = Paths;
        double r = most + reach * WayRoom;
        return grid.Any(p.X - r, p.Y - r, p.X + r, p.Y + r, i => Off(p, paths[i].A, paths[i].B) < paths[i].Half + reach * WayRoom);
    }

    bool Stood(Spot p, double reach)
    {
        var (grid, most) = StandIndex;
        var stands = Stands;
        double r = most + reach;
        return grid.Any(p.X - r, p.Y - r, p.X + r, p.Y + r, i => (stands[i].At - p).Length < stands[i].Reach + reach);
    }

    List<(List<Spot> Ring, Spot Low, Spot High)> Banks => _banks ??= Parts.Where(part => part.Kind == PartKinds.Area && Grades.Banked(part.Class)).Select(part =>
    {
        var ring = BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();
        return (ring, new Spot(ring.Min(p => p.X), ring.Min(p => p.Y)), new Spot(ring.Max(p => p.X), ring.Max(p => p.Y)));
    }).ToList();

    public bool OnBank(Spot p) => Banks.Any(b => p.X >= b.Low.X && p.X <= b.High.X && p.Y >= b.Low.Y && p.Y <= b.High.Y && Enclosures.Inside(b.Ring, p));

    public bool Free(Spot p, double reach, double steepest = SteepestBuilt) =>
        Buildable(p, steepest) && !InPlace(p) && !OnBank(p) && (NearestWater(p)?.Reach ?? double.MaxValue) > reach + M(WaterRoomM)
        && (reach <= 0 || Compass.All(way => Buildable(p + way * reach, steepest) && !OnBank(p + way * reach)) && !OnWay(p, reach)) && !Stood(p, reach);

    public IEnumerable<Spot> Along(Spot a, Spot b, int most = MostDrySteps)
    {
        int steps = Grid == null ? 1 : Math.Clamp((int)Math.Ceiling((b - a).Length / (Width / Math.Max(1, Grid.Cols - 1) * DryStride)), 1, most);
        return Enumerable.Range(1, steps).Select(s => a + (b - a) * (s / (double)steps));
    }

    public bool BuiltAcross(Spot a, Spot b)
    {
        var (grid, most) = StandIndex;
        var stands = Stands;
        return grid.Any(Math.Min(a.X, b.X) - most, Math.Min(a.Y, b.Y) - most, Math.Max(a.X, b.X) + most, Math.Max(a.Y, b.Y) + most,
            i => Off(stands[i].At, a, b) < stands[i].Reach);
    }

    public bool Dry(Spot at, double reach)
    {
        var round = Enumerable.Range(0, DryBearings).Select(i => at + Spot.Toward(i * 2 * Math.PI / DryBearings) * (reach * DryRoom));
        bool Clear(Spot p) => WaterCrossing(at, p) == null && Along(at, p).All(q => Buildable(q));
        return Free(at, 0) && !Standing.Any(o => (o.At - at).Length < o.Reach + reach * DryRoom) && round.All(Clear);
    }

    public Spot? DryNear(Spot centre, double reach, double within)
    {
        if (Dry(centre, reach)) return centre;
        for (int ring = 1; ring <= DryRings; ring++)
            for (int i = 0; i < DryBearings; i++)
                if (centre + Spot.Toward(i * 2 * Math.PI / DryBearings) * (within * ring / DryRings) is var at && Dry(at, reach)) return at;
        return null;
    }

    public static BuiltPart Ell(string cls, Spot centre, Spot along, Spot back, double length, double depth, double wing, double wingDepth, bool atEnd)
    {
        Spot a = along.Unit * (length / 2), d = back.Unit * (depth / 2), w = along.Unit * (atEnd ? -wing : wing), beyond = back.Unit * wingDepth;
        var corner = atEnd ? centre + a + d : centre - a + d;
        Spot[] ring = atEnd
            ? [centre - a - d, centre + a - d, corner + beyond, corner + beyond + w, corner + w, centre - a + d]
            : [centre - a - d, centre + a - d, centre + a + d, corner + w, corner + w + beyond, corner + beyond];
        return new BuiltPart { Kind = PartKinds.Block, Class = cls, At = BuiltGeometry.Flat(ring.Select(p => p.Stored)) };
    }

    public static BuiltPart Block(string cls, Spot centre, Spot along, double length, double depth)
    {
        var a = along.Unit * (length / 2);
        var d = along.Unit.Left * (depth / 2);
        return new BuiltPart { Kind = PartKinds.Block, Class = cls, At = BuiltGeometry.Flat([(centre - a - d).Stored, (centre + a - d).Stored, (centre + a + d).Stored, (centre - a + d).Stored]) };
    }

    public static BuiltPart Line(string cls, IEnumerable<Spot> points) => new() { Kind = PartKinds.Line, Class = cls, At = BuiltGeometry.Flat(points.Select(p => p.Stored)) };

    public static BuiltPart Area(string cls, IEnumerable<Spot> points) => new() { Kind = PartKinds.Area, Class = cls, At = BuiltGeometry.Flat(points.Select(p => p.Stored)) };

    public static BuiltPart Spanning(string cls, Spot from, Spot to)
    {
        var way = to - from;
        int turn = (int)Math.Round(Math.Atan2(way.Y, way.X) * 1800 / Math.PI);
        return new() { Kind = PartKinds.Sign, Class = cls, At = BuiltGeometry.Flat([(from + way * 0.5).Stored, from.Stored, to.Stored]), Turn = turn };
    }

    public const string Drawbridge = "drawbridge";

    public const double BridgeLandM = 2, DeckHalfM = 2.25, DeckWideM = 7.2;
    const double KerbM = 0.7, BankStepM = 2, MostBankM = 40, FlatGrade = 0.03, LeastSine = 0.35;
    const double RiverHalfM = 7.5, StreamHalfM = 1.8, DitchHalfM = 1.3;

    public static bool IsBridge(string? cls) => cls is "bridge" or Drawbridge;

    public static double WaterHalfM(string water) => water switch { "river" or "moat" => RiverHalfM, "ditch" => DitchHalfM, _ => StreamHalfM };

    public static double DeckHalfOf(BuiltPart part) => part.Class == Drawbridge ? DeckHalfM : DeckWideM / 2 * part.Size;

    public const double TowerBeyondM = 1.2, TowerDeepM = 6, TowerLeastLongM = 7;

    public static (Spot On, Spot Way)? OnDeck(BuiltPart bridge, Spot at, double perMetre)
    {
        if (!Looks.Spans(bridge) || perMetre <= 0) return null;
        var ends = BuiltGeometry.Points(bridge.At).Select(Spot.Of).ToList();
        Spot from = ends[1], run = ends[2] - from;
        double length = run.Length;
        if (length < 1e-9) return null;
        var way = run.Unit;
        double along = (at - from).Dot(way), off = (at - from).Dot(way.Left);
        return along >= 0 && along <= length && Math.Abs(off) <= DeckHalfOf(bridge) * perMetre ? (from + way * along, way) : null;
    }

    public static bool Gateway(BuiltPart part) => part.Kind == PartKinds.Block && part.Class == "gatehouse" && part.At.Count >= 6;

    public static BuiltPart? DeckUnder(BuiltThing thing, BuiltPart part, double perMetre) =>
        Gateway(part) ? thing.Parts.FirstOrDefault(p => OnDeck(p, Round(part).At, perMetre) != null) : null;

    public static (BuiltThing Thing, BuiltPart Gate)? Decked(IEnumerable<BuiltThing> things, string sheet, BuiltPart gate, double perMetre)
    {
        if (!Gateway(gate)) return null;
        var at = Round(gate).At;
        foreach (var thing in things.Where(t => t.Sheet == sheet))
            foreach (var bridge in thing.Parts)
                if (OnDeck(bridge, at, perMetre) is { } on)
                    return (thing, Block("gatehouse", on.On, on.Way.Left, Math.Max(2 * (DeckHalfOf(bridge) + TowerBeyondM), TowerLeastLongM) * perMetre, TowerDeepM * perMetre));
        return null;
    }

    public static string BridgeSurface(int manner, string road, string? surface)
    {
        if (surface is Looks.Planks or Looks.Cobbles or Looks.Flags or Looks.Tar) return surface == Looks.Planks ? Looks.Planks : Looks.Flags;
        bool timber = road is "track" or "lane" || Manners.Named(manner).Epoch != Manners.Modern && Manners.Kin(manner) is Manners.Northern or Manners.Tribal or Manners.Mongol;
        return timber ? Looks.Planks : Looks.Flags;
    }

    public static int DeckPercent(string road)
    {
        int percent = (int)Math.Round((2 * Grades.HalfM(road) + KerbM) / DeckWideM * BuiltPart.WholeSize);
        return percent == BuiltPart.WholeSize ? 0 : Math.Clamp(percent, BuiltPart.LeastSizePercent, BuiltPart.MostSizePercent);
    }

    public BuiltPart Bridge(Spot from, Spot to, string road, string? surface)
    {
        var way = (to - from).Unit;
        var bridge = Spanning("bridge", Climbed(from, way * -1), Climbed(to, way));
        bridge.Surface = BridgeSurface(Manner, road, surface);
        bridge.SizePercent = DeckPercent(road);
        return bridge;
    }

    public BuiltPart Bridge(Spot at, Spot along, Spot flow, string water, string road, string? surface)
    {
        Spot way = along.Unit, stream = flow.Unit;
        double sine = Math.Max(LeastSine, Math.Abs(way.X * stream.Y - way.Y * stream.X));
        var reach = way * (M(WaterHalfM(water)) / sine + M(BridgeLandM));
        return Bridge(at - reach, at + reach, road, surface);
    }

    Spot Climbed(Spot end, Spot outward)
    {
        double step = M(BankStepM);
        for (double gone = 0; Grid != null && gone < M(MostBankM); gone += step)
        {
            var next = end + outward * step;
            if (HeightAt(next) - HeightAt(end) < step * FlatGrade) break;
            end = next;
        }
        return end;
    }

    public bool Drawn => Epoch is Manners.Medieval or Manners.Later;

    public static BuiltPart GateBridge(Spot face, Spot far, bool drawn) => Spanning(drawn ? Drawbridge : "bridge", face, far);

    public static BuiltPart Sign(string cls, Spot at, double turnRadians = 0) =>
        new() { Kind = PartKinds.Sign, Class = cls, At = BuiltGeometry.Flat([at.Stored]), Turn = (int)Math.Round(turnRadians * 1800 / Math.PI) };
}
