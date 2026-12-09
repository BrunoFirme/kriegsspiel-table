namespace KTable.Core.Model;

static class Homes
{
    const double TownSetbackM = 0.6, SetbackPlayM = 2.5, YardShare = 0.35, YardDeepM = 7, CroftKeep = 1.3, CroftLeast = 0.12, HouseLeastM = 9, HouseMostM = 16, DepthLeastM = 7, DepthMostM = 10;
    const double TownLeastM = 5.5, TownMostM = 8.5, TownDepthLeastM = 9.5, TownDepthMostM = 14, TownFrom = 0.45, TownFull = 0.95;
    const double OpenGapM = 22, PackedGapM = 0.3, GapCurve = 0.75, KeepOpen = 0.55, KeepPacked = 0.97, Overlap = 0.85, TownOverlap = 0.62, TurnPlay = 0.06, GableShare = 0.2, GablesBelow = 0.5;
    const double EllShare = 0.14, EllsBelow = 0.75, WingLeastM = 5, WingMostM = 9;
    const double ShedShare = 0.4, ShedsBelow = 0.85, ShedLeastM = 4, ShedMostM = 8, ShedDeepM = 4.5, ShedGapM = 4;
    const double CroftsBelow = 0.8, CroftOpenM = 42, CroftPackedM = 14, CroftGapM = 1.5, CroftLeastM = 5, CroftWiderM = 28, Snug = 0.96;
    const double OrchardShare = 0.3, TreesApartM = 9, TreeKeep = 0.8, TreePlay = 0.25;
    const double RowsFrom = 0.9, WalledBelow = 0.97, Shallower = 0.65, Shallowest = 0.42;
    const int BackLaneFrom = 2, BackLaneChecks = 6;
    const double BackLaneStepM = 30;
    const double StripLeast = 0.85, StripOrchards = 0.15;
    const int MostTrees = 12;
    internal const double BackFrom = 0.8;
    const double BackAgain = 0.6, BackYardOpenM = 6, BackYardPackedM = 3, BackYardPlayM = 2, BackDeepLeastM = 5, BackDeepMostM = 8, BackNarrowest = 0.6, BackLeastM = 4, BlockMostM = 160;
    const int BackRanks = 3, BackSalt = 53, BackStoreys = 2;
    internal const double NearCellM = 24;

    public static double HalfWidth(BuiltSite site, string cls) =>
        site.M(cls is "lane" or "track" ? site.Ways.LaneM : cls == "chaussee" ? site.Ways.StreetM * 1.5 : cls == Settlements.Boulevard ? site.Ways.StreetM * 2.2 : site.Ways.StreetM);

    public static void Front(BuiltSite site, Dice dice, Spot centre, double within, Settlements.Street street, List<Settlements.Street> streets, double houses, List<BuiltPart> parts,
        List<(Spot At, double Reach)> taken, double strips = 0, StreetsNear? near = null, TakenNear? held = null, List<Rear>? rears = null)
    {
        near ??= new StreetsNear(streets, site.M(NearCellM));
        held ??= new TakenNear(taken, site.M(NearCellM));
        double town = Math.Clamp((houses - TownFrom) / (TownFull - TownFrom), 0, 1), overlap = Settlements.Lerp(Overlap, TownOverlap, town);
        var yards = parts.Where(p => p.Kind == PartKinds.Area && p.Class is "churchyard" or "square" or "green" or "pond").ToList();
        var ways = site.Ways;
        bool rows = houses >= Math.Min(RowsFrom, ways.RowsFrom);
        double half = HalfWidth(site, street.Class), gap = rows ? 0 : site.M(Settlements.Lerp(ways.GapOpenM, PackedGapM, Math.Pow(houses, GapCurve)));
        double keep = rows ? 1 : Settlements.Lerp(KeepOpen, KeepPacked, houses), set = Settlements.Lerp(ways.SetbackM, Math.Min(ways.SetbackM, TownSetbackM), town);
        double tilled = ways.Crofts * (YardShare + (1 - YardShare) * site.Farming);
        double Croft() => strips > 0 ? strips * dice.Between(StripLeast, 1)
            : Math.Max(site.M(YardDeepM) * Math.Min(1, ways.Crofts * 4), site.M(Settlements.Lerp(CroftOpenM, CroftPackedM, houses / CroftsBelow)) * tilled) * dice.Between(0.75, 1.25);
        double[] crofts = [Croft(), Croft()];
        List<Spot>[] lanes = [[], []];
        int[] crofted = [0, 0];
        double length = TownStreets.Long(street.Points);
        var outlet = Hallmarks.Outlet(parts);
        Spot On(double s) => TownStreets.Along(street.Points, s).At;
        foreach (int side in new[] { 1, -1 })
        {
            if (street.Side != Settlements.BothSides && street.Side != side) continue;
            double far = half + site.M(set + SetbackPlayM * (1 - houses) + Settlements.Lerp(DepthMostM, TownDepthMostM, town) + CroftGapM) + crofts[side > 0 ? 0 : 1];
            var row = new List<(Lot Lot, Plot Plot, double From, double To, double Clear)>();
            for (double s = dice.Between(0, gap); s < length;)
            {
                double from = s;
                double wide = site.M(dice.Between(Settlements.Lerp(HouseLeastM, TownLeastM, town), Settlements.Lerp(HouseMostM, TownMostM, town)));
                double deep = site.M(dice.Between(Settlements.Lerp(DepthLeastM, TownDepthLeastM, town), Settlements.Lerp(DepthMostM, TownDepthMostM, town)));
                if (houses < GablesBelow && dice.Chance(GableShare)) (wide, deep) = (deep, wide);
                double wealth = Hallmarks.Watered(outlet, On(s), within, site.WealthAt(On(s)));
                var (cls, wideM, deepM) = Callings.Home(site, town, BuiltSite.Roll(On(s), side), wealth);
                if (wideM > 0) (wide, deep) = (site.M(wideM), site.M(deepM));
                else (wide, deep) = (wide * Callings.Scale(wealth), deep * Callings.Scale(wealth));
                double stands = half + site.M(set + dice.Between(0, SetbackPlayM) * (1 - houses)) + deep / 2;
                var (mid, along) = TownStreets.Along(street.Points, s + wide / 2);
                var back = along.Left * side;
                var at = mid + back * stands;
                double apart = Callings.GapM(site, cls) is >= 0 and var set_ ? site.M(set_) : gap;
                double lot = wide + apart * dice.Between(0.6, 1.4), reach = Settlements.Lerp(Math.Max(wide, deep), wide, town) / 2;
                s += lot;
                if (!dice.Chance(keep) || s > length + wide) continue;
                bool packed = rears != null && houses > BackFrom;
                if (packed)
                {
                    if (Fit(site, dice, near, street, side, from, stands - deep / 2, cls, wideM, wide, deep) is not { } fit) continue;
                    (s, cls, wideM, wide, deep, mid, along, back) = (s - wide + fit.Wide, fit.Cls, fit.WideM, fit.Wide, fit.Deep, fit.Mid, fit.Along, fit.Back);
                    (stands, at, reach) = (fit.Front + deep / 2, mid + back * (fit.Front + deep / 2), Settlements.Lerp(Math.Max(wide, deep), wide, town) / 2);
                }
                if ((at - centre).Length > within || !site.Free(at, reach) || site.KindAt(at) == GroundKinds.Wood && site.KindAt(mid) != GroundKinds.Wood) continue;
                if (!packed && near.From(at, deep / 2 + half, street) < deep / 2 + half || held.Any(at, reach, overlap)) continue;
                if (yards.Any(yard => BuiltThings.Reach(yard, at) < Math.Min(wide, deep) / 2)) continue;
                var facing = along.Turned(rows ? 0 : dice.Between(-TurnPlay, TurnPlay));
                bool ell = houses < EllsBelow && dice.Chance(EllShare * (1 - town)) && cls == "house" && site.Manner is Manners.Continental or Manners.American or Manners.Western;
                double wing = site.M(dice.Between(WingLeastM, WingMostM)), wingDeep = site.M(dice.Between(WingLeastM, WingMostM));
                var stood = ell ? BuiltSite.Ell("house", at, facing, back, wide, deep, Math.Min(wing, wide * 0.6), wingDeep, dice.Chance(0.5)) : BuiltSite.Block(cls, at, facing * side, wide, deep);
                if (BuiltGeometry.Points(stood.At).Any(corner => !site.Buildable(Spot.Of(corner)) || site.OnWay(Spot.Of(corner), 0))) continue;
                if (Stood.Of(site, parts).Crowds(stood))
                {
                    if (ell || wideM > 0) continue;
                    (stands, deep, at) = (stands - deep * (1 - Shallower) / 2, deep * Shallower, mid + back * (stands - deep * (1 - Shallower) / 2));
                    stood = BuiltSite.Block(cls, at, facing * side, wide, deep);
                    if (Stood.Of(site, parts).Crowds(stood)) continue;
                }
                int first = parts.Count;
                parts.Add(stood);
                int mine = taken.Count;
                taken.Add((at, reach));
                var home = new Lot(at, facing, back, wide, deep + (ell ? 2 * wingDeep : 0), mine, stood);
                if (packed) rears?.Add(new Rear(at, facing * side, back, wide, home.Deep, houses));
                if (Callings.Gardened(cls)) row.Add((home, new Plot(On(from), along, stands, far, On(from), back, back), from, from
                    + lot, Behind(site, dice, home, !ell, houses, near, held, parts, taken)));
                Groups.Tie(parts, first);
            }
            var plots = new List<(double From, double To)>();
            int which = side > 0 ? 0 : 1;
            for (int k = 0; k < row.Count; k++)
            {
                double start = k == 0 ? Math.Max(0, row[k].From - site.M(CroftWiderM)) : row[k].From;
                double to = Math.Min(k + 1 < row.Count ? row[k + 1].From : length, row[k].To + site.M(CroftWiderM));
                var (ended, leaving) = TownStreets.Along(street.Points, to);
                var plot = row[k].Plot with { Start = On(start), End = ended, BackStart = TownStreets.Along(street.Points, start).Along.Left * side, BackEnd = leaving.Left * side };
                int before = parts.Count;
                if (Crofted(site, dice, row[k].Lot, plot, row[k].Clear, to - start, houses, strips > 0, near, held, parts, taken)) plots.Add((start, to));
                Groups.Tie(parts, before, row[k].Lot.Home);
            }
            if (plots.Count == 0) continue;
            crofted[which] += plots.Count;
            int steps = Math.Max(1, (int)Math.Ceiling((plots[^1].To - plots[0].From) / site.M(BackLaneStepM)));
            for (int k = 0; k <= steps; k++)
            {
                var (on, way) = TownStreets.Along(street.Points, plots[0].From + (plots[^1].To - plots[0].From) * k / steps);
                lanes[which].Add(on + way.Left * (side * (far + HalfWidth(site, "lane"))));
            }
        }
        for (int which = 0; which < lanes.Length; which++)
            if (strips > 0 && crofted[which] >= BackLaneFrom) BackLane(site, lanes[which], near, held, parts);
    }

    readonly record struct Lot(Spot At, Spot Facing, Spot Back, double Wide, double Deep, int Mine, BuiltPart Home);

    internal readonly record struct Rear(Spot At, Spot Along, Spot Back, double Wide, double Deep, double Houses);

    internal static void Backs(BuiltSite site, Spot centre, double within, bool walled, List<Rear> rears, StreetsNear near, TakenNear held, List<BuiltPart> parts,
        List<(Spot At, double Reach)> taken)
    {
        rears.RemoveAll(r => !walled && !near.Crossed(r.At + r.Back * (r.Deep / 2), r.At + r.Back * (r.Deep / 2 + site.M(BlockMostM))));
        if (rears.Count == 0) return;
        var yards = parts.Where(p => p.Kind == PartKinds.Area && p.Class is "churchyard" or "square" or "green" or "pond").ToList();
        var rolls = rears.Select(r => BuiltSite.Roll(r.At, BackSalt)).ToArray();
        var reached = rears.Select(r => r.Deep / 2).ToArray();
        for (int rank = 0; rank < BackRanks; rank++)
            for (int i = 0; i < rears.Count; i++)
            {
                if (reached[i] < 0) continue;
                var (lot, dice) = (rears[i], rolls[i]);
                double packed = Math.Clamp((lot.Houses - BackFrom) / (1 - BackFrom), 0, 1);
                double wide = Math.Max(site.M(BackLeastM), lot.Wide * dice.Between(BackNarrowest, 1)), deep = site.M(dice.Between(BackDeepLeastM, BackDeepMostM));
                double from = reached[i] + site.M(Settlements.Lerp(BackYardOpenM, BackYardPackedM, packed) + dice.Between(0, BackYardPlayM));
                var at = lot.At + lot.Back * (from + deep / 2) + lot.Along * ((lot.Wide - wide) / 2 * (dice.Chance(0.5) ? 1 : -1));
                var stood = BuiltSite.Block("house", at, lot.Along, wide, deep);
                stood.Storeys = BackStoreys;
                if (!dice.Chance(packed * Math.Pow(BackAgain, rank)) || !Backed(site, centre, within, stood, at, wide, deep, yards, near, held, parts))
                {
                    reached[i] = -1;
                    continue;
                }
                parts.Add(stood);
                taken.Add((at, Math.Max(wide, deep) / 2));
                reached[i] = from + deep;
            }
    }

    static bool Backed(BuiltSite site, Spot centre, double within, BuiltPart stood, Spot at, double wide, double deep, List<BuiltPart> yards, StreetsNear near, TakenNear held,
        List<BuiltPart> parts)
    {
        double reach = Math.Max(wide, deep) / 2;
        var ring = BuiltGeometry.Points(stood.At).Select(Spot.Of).ToList();
        if ((at - centre).Length > within || !site.Free(at, reach) || !Clear(site, near, stood)) return false;
        if (held.Any(at, reach, o => Enclosures.Inside(ring, o.At) || (o.At - at).Length + reach < o.Reach)) return false;
        if (yards.Any(yard => BuiltThings.Reach(yard, at) < Math.Min(wide, deep) / 2)) return false;
        return !ring.Any(corner => !site.Buildable(corner) || site.OnWay(corner, 0)) && !Stood.Of(site, parts).Crowds(stood);
    }

    readonly record struct Fitting(string Cls, double WideM, double Wide, double Deep, double Front, Spot Mid, Spot Along, Spot Back);

    static Fitting? Fit(BuiltSite site, Dice dice, StreetsNear near, Settlements.Street street, int side, double from, double front, string cls, double wideM, double wide, double deep)
    {
        var (mid, along) = TownStreets.Along(street.Points, from + wide / 2);
        double fitted = Fitted(site, near, cls, mid, along * side, along.Left * side, front, wide, deep, wideM > 0, street);
        if (fitted > 0) return new(cls, wideM, wide, fitted, front, mid, along, along.Left * side);
        if (wideM <= 0) return null;
        double narrower = site.M(dice.Between(TownLeastM, TownMostM)), deeper = site.M(dice.Between(TownDepthLeastM, TownDepthMostM));
        (mid, along) = TownStreets.Along(street.Points, from + narrower / 2);
        fitted = Fitted(site, near, "house", mid, along * side, along.Left * side, front, narrower, deeper, false, street);
        return fitted > 0 ? new("house", 0, narrower, fitted, front, mid, along, along.Left * side) : null;
    }

    static readonly double[] Whole = [1], Fits = [1, Shallower, Shallowest];

    static double Fitted(BuiltSite site, StreetsNear near, string cls, Spot mid, Spot along, Spot back, double front, double wide, double deep, bool sized, Settlements.Street own)
    {
        bool Clears(double d) => Clear(site, near, BuiltSite.Block(cls, mid + back * (front + d / 2), along, wide, d), own);
        var shares = sized ? Whole : Fits;
        if (!Clears(deep * shares[^1])) return 0;
        return deep * shares.First(share => share == shares[^1] || Clears(deep * share));
    }

    static bool Clear(BuiltSite site, StreetsNear near, BuiltPart stood, Settlements.Street? own = null)
    {
        double step = 2 * HalfWidth(site, "lane"), within = HalfWidth(site, Settlements.Boulevard);
        var ring = BuiltGeometry.Points(stood.At).Select(Spot.Of).ToList();
        bool Off(Spot p) => near.Gap(p, within, cls => HalfWidth(site, cls), own) >= 0;
        for (int k = 0; k < ring.Count; k++)
        {
            Spot a = ring[k], b = ring[(k + 1) % ring.Count];
            int steps = Math.Max(1, (int)Math.Ceiling((b - a).Length / step));
            for (int i = 0; i < steps; i++)
                if (!Off(a + (b - a) * ((double)i / steps))) return false;
        }
        return Off(Traces.Middle(ring));
    }

    readonly record struct Plot(Spot Start, Spot Row, double Out, double Far, Spot End, Spot BackStart, Spot BackEnd);

    static void BackLane(BuiltSite site, List<Spot> line, StreetsNear ways, TakenNear held, List<BuiltPart> parts)
    {
        for (int i = 0; i + 1 < line.Count; i++)
            for (int k = 0; k <= BackLaneChecks; k++)
            {
                var p = line[i] + (line[i + 1] - line[i]) * (k / (double)BackLaneChecks);
                if (!site.Free(p, 0) || held.Any(p, 0, Snug) || ways.From(p, HalfWidth(site, "lane")) < HalfWidth(site, "lane")) return;
            }
        parts.Add(BuiltSite.Line("track", line));
    }

    static bool Room(BuiltSite site, StreetsNear ways, TakenNear held, int upTo, Spot p, double reach, double steepest = BuiltSite.SteepestBuilt) =>
        site.Free(p, reach, steepest) && ways.From(p, reach) > reach && !held.Any(p, reach, 1, upTo);

    static double Behind(BuiltSite site, Dice dice, Lot lot, bool shed, double houses, StreetsNear ways, TakenNear held, List<BuiltPart> parts, List<(Spot At, double Reach)> taken)
    {
        double from = lot.Deep / 2 + site.M(CroftGapM);
        if (shed && houses < ShedsBelow && dice.Chance(ShedShare * Math.Min(1, site.Ways.Crofts * 2 + site.Farming * 0.5)))
        {
            double length = site.M(dice.Between(ShedLeastM, ShedMostM)), deep = site.M(ShedDeepM);
            var at = lot.At + lot.Back * (lot.Deep / 2 + site.M(ShedGapM) + deep / 2) + lot.Facing * ((lot.Wide - length) / 2 * (dice.Chance(0.5) ? 1 : -1));
            if (Room(site, ways, held, lot.Mine, at, length / 2))
            {
                parts.Add(BuiltSite.Block("shed", at, lot.Facing, length, deep));
                taken.Add((at, length / 2));
                from = lot.Deep / 2 + site.M(ShedGapM) + deep + site.M(CroftGapM);
            }
        }
        Props.Yard(site, dice, lot.At, lot.Facing, lot.Back, lot.Wide, lot.Deep, houses, parts, taken);
        Callings.Yard(site, lot.At, lot.Facing, lot.Back, lot.Wide, lot.Deep, houses, parts, taken);
        return from;
    }

    static bool Crofted(BuiltSite site, Dice dice, Lot lot, Plot plot, double clear, double wide, double houses, bool strip, StreetsNear ways, TakenNear held, List<BuiltPart> parts,
        List<(Spot At, double Reach)> taken)
    {
        if (!strip
            && (houses >= (site.Ways.Walled ? WalledBelow : CroftsBelow) || site.Ways.Crofts < CroftLeast
                || !dice.Chance(Math.Min(1, site.Farming * CroftKeep + site.Ways.Crofts * 0.2)))) return false;
        double near = plot.Out + clear, croft = plot.Far - near;
        if (croft < site.M(CroftLeastM)) return false;
        Spot corner = plot.Start + plot.BackStart * near, end = plot.Start + plot.BackStart * plot.Far, beside = plot.End + plot.BackEnd * near, beyond = plot.End + plot.BackEnd * plot.Far;
        Spot front = corner + (beside - corner) * 0.5, rear = end + (beyond - end) * 0.5;
        double reach = Math.Min(croft, wide) / 2 * Snug;
        int discs = Math.Max(1, (int)(croft / Math.Max(wide, site.M(CroftLeastM))));
        var spots = Enumerable.Range(0, discs).Select(k => front + (rear - front) * ((k + 0.5) / discs)).ToList();
        double steepest = Terraces.Steepest(site);
        if (spots.Any(at => !Room(site, ways, held, lot.Mine, at, reach, steepest)) || !site.Free(rear, 0, steepest)) return false;
        bool orchard = dice.Chance(strip ? StripOrchards : OrchardShare);
        Spot[] ring = [corner, beside, beyond, end];
        parts.Add(BuiltSite.Area(orchard ? "orchard" : Terraces.Garden, ring));
        parts.Add(site.WealthAt(lot.At) >= Wealth.RichFrom ? BuiltSite.Line(Settlements.GardenWall, [corner, end, beyond, beside]) : BuiltSite.Line("fence", [corner, end]));
        parts.AddRange(Terraces.Cut(site, ring, orchard ? "orchard" : Terraces.Garden));
        taken.AddRange(spots.Select(at => (at, reach)));
        if (!orchard) return true;
        Trees(site, dice, front, lot.Back, plot.Row, croft, wide, parts);
        Props.Hives(site, dice, rear, lot.Back, plot.Row, parts);
        return true;
    }

    public static void Trees(BuiltSite site, Dice dice, Spot near, Spot back, Spot facing, double deep, double across, List<BuiltPart> parts)
    {
        double apart = site.M(TreesApartM);
        int rows = Math.Max(1, (int)(deep / apart)), cols = Math.Max(1, (int)(across / apart)), laid = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols && laid < MostTrees; c++)
            {
                if (!dice.Chance(TreeKeep)) continue;
                var at = near + back * ((r + 0.5 + dice.Between(-TreePlay, TreePlay)) * deep / rows) + facing * ((c + 0.5 + dice.Between(-TreePlay, TreePlay)) * across / cols - across / 2);
                parts.Add(BuiltSite.Sign("tree", at));
                laid++;
            }
    }
}
