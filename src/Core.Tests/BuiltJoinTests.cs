using KTable.Core.Model;

namespace KTable.Core.Tests;

public class BuiltJoinTests
{
    const double Side = 60, MetresToTheUnit = 50;
    static readonly Spot Middle = new(30, 30);

    static BuiltSite Site(ReliefGrid? grid = null, params BuiltThing[] others) =>
        new() { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = grid ?? ReliefGrid.Flat(Side, Side), HeightUnit = Side, Others = others };

    static BuiltThing Line(string kind, string cls, params Spot[] through) => new() { Kind = kind, Parts = { BuiltSite.Line(cls, through) } };

    static List<Spot> Points(BuiltPart part) => BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();

    static Spot Centre(BuiltPart part) => new(Points(part).Average(p => p.X), Points(part).Average(p => p.Y));

    static List<BuiltPart> Of(BuiltThing t, string kind, string cls) => t.Parts.Where(p => p.Kind == kind && p.Class == cls).ToList();

    static ReliefGrid River()
    {
        var river = ReliefGrid.Flat(Side, Side);
        for (int y = (int)(river.Rows * 0.48); y < (int)(river.Rows * 0.52); y++)
            for (int x = 0; x < river.Cols; x++) river.Kind[y * river.Cols + x] = GroundKinds.Water;
        return river;
    }

    [Fact]
    public void A_road_ending_near_another_joins_it()
    {
        var highway = Line(BuiltKinds.Road, "chaussee", new Spot(5, 30), new Spot(55, 30));
        var lane = BuiltRoads.Lay(Site(null, highway), "s", [new Spot(20, 10), new Spot(20.2, 29.6)], "chaussee", false);
        Assert.Equal(30, Points(lane.Parts[0])[^1].Y, 3);
        var apart = BuiltRoads.Lay(Site(null, highway), "s", [new Spot(20, 10), new Spot(20, 28)], "chaussee", false);
        Assert.Equal(28, Points(apart.Parts[0])[^1].Y, 3);
    }

    [Fact]
    public void A_road_bridges_a_built_stream_a_track_fords_it_and_a_stream_laid_later_is_bridged_too()
    {
        var stream = Line(BuiltKinds.Water, "stream", new Spot(30, 5), new Spot(30, 55));
        var road = BuiltRoads.Lay(Site(null, stream), "s", [new Spot(10, 30), new Spot(50, 30)], "chaussee", false);
        var bridge = Assert.Single(Of(road, PartKinds.Sign, "bridge"));
        Assert.Equal(30, Centre(bridge).X, 2);
        var track = BuiltRoads.Lay(Site(null, stream), "s", [new Spot(10, 20), new Spot(50, 20)], "track", false);
        Assert.Single(Of(track, PartKinds.Sign, "ford"));
        var highway = Line(BuiltKinds.Road, "chaussee", new Spot(5, 30), new Spot(55, 30));
        var later = BuiltRoads.Lay(Site(null, highway), "s", [new Spot(30, 5), new Spot(30, 55)], "river", false);
        Assert.Single(Of(later, PartKinds.Sign, "bridge"));
    }

    [Fact]
    public void A_stream_laid_by_hand_wanders_and_a_chaussee_does_not()
    {
        var stream = BuiltRoads.Lay(Site(), "s", [new Spot(5, 30), new Spot(55, 30)], "stream", false);
        double swing = Points(stream.Parts[0]).Max(p => Math.Abs(p.Y - 30));
        Assert.True(swing > 0.02 && swing < 0.3, $"swings {swing:0.000} units");
        Assert.Equal(Json.Serialize(stream), Json.Serialize(BuiltRoads.Lay(Site(), "s", [new Spot(5, 30), new Spot(55, 30)], "stream", false)));
    }

    [Fact]
    public void A_road_laid_through_a_place_clears_its_way_and_leaves_the_rest()
    {
        var village = Settlements.Lay(Site(), "s", Middle, 5, 4, 0.7, 0, 0);
        var road = BuiltRoads.Lay(Site(null, village), "s", [new Spot(22, 24), new Spot(38, 37)], "chaussee", false);
        double perMetre = 1 / MetresToTheUnit, half = BuiltRoads.HalfWidthM("chaussee") * perMetre;
        var cleared = BuiltRoads.MadeWay(village, road, perMetre);
        Assert.NotNull(cleared);
        Assert.Equal(village.Id, cleared!.Id);
        var path = Points(road.Parts[0]);
        double Off(BuiltPart p) => Enumerable.Range(0, path.Count - 1).Min(i => Centre(p).FromSegment(path[i], path[i + 1]));
        Assert.All(cleared.Parts.Where(p => p.Kind == PartKinds.Block), p => Assert.True(Off(p) >= half));
        int before = village.Parts.Count(p => p.Kind == PartKinds.Block), after = cleared.Parts.Count(p => p.Kind == PartKinds.Block);
        Assert.True(after < before && after > before / 2, $"{before} buildings, {after} left");
        Assert.Null(BuiltRoads.MadeWay(village, BuiltRoads.Lay(Site(), "s", [new Spot(2, 2), new Spot(8, 2)], "road", false), perMetre));
        Assert.Null(BuiltRoads.MadeWay(Forts.Lay(Site(), "s", Middle, 4, 2, 5, 0.5, 0), road, perMetre));
    }

    [Fact]
    public void A_place_laid_beside_a_road_turns_its_street_to_it_and_joins_it()
    {
        var highway = Line(BuiltKinds.Road, "road", new Spot(5, 38), new Spot(55, 38));
        var village = Settlements.Lay(Site(null, highway), "s", Middle, 4, 6, 0.5, 0, 0);
        var link = Assert.Single(Of(village, PartKinds.Line, "track"));
        Assert.Equal(38, Points(link)[^1].Y, 2);
        var street = Points(Of(village, PartKinds.Line, "street")[0]);
        Assert.True(Math.Abs(street[^1].Y - street[0].Y) > Math.Abs(street[^1].X - street[0].X), "the street runs toward the road");
        Assert.Empty(Of(Settlements.Lay(Site(), "s", Middle, 4, 6, 0.5, 0, 0), PartKinds.Line, "track"));
    }

    const double Touching = 0.02, RowReach = 6, Sparse = 0.35, Packed = 1, WallToWallM = 0.6, FrontM = 8;
    const int Seeds = 6;

    [Fact]
    public void Plots_along_a_street_share_their_boundaries_and_end_on_one_back_lane()
    {
        int plots = 0, joined = 0, lanes = 0;
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var village = Settlements.Lay(Site(), "s", Middle, RowReach, seed, Sparse, 0, Plans.Value(Plans.Street));
            var crofts = village.Parts.Where(p => p.Kind == PartKinds.Area && p.Class is "garden" or "orchard").Select(Points).Where(p => p.Count == 4).ToList();
            plots += crofts.Count;
            joined += crofts.Count(c => crofts.Any(o => o != c && (c[2] - o[3]).Length < Touching));
            lanes += Of(village, PartKinds.Line, "track").Count;
        }
        Assert.True(plots >= Seeds * 2, $"{plots} plots");
        Assert.True(joined * 2 >= plots, $"{joined} of {plots} plots end where the next begins");
        Assert.True(lanes >= Seeds / 2, $"{lanes} back lanes in {Seeds} villages");
        Assert.Empty(Of(Settlements.Lay(Site(), "s", Middle, RowReach, 1, Sparse, 0, Plans.Value(Plans.Grown)), PartKinds.Line, "track"));
    }

    [Fact]
    public void At_the_top_of_Houses_the_street_front_closes_into_rows()
    {
        int houses = 0, walled = 0;
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var town = Settlements.Lay(Site(), "s", Middle, RowReach, seed, Packed, 0, Plans.Value(Plans.Grid));
            var streets = town.Parts.Where(p => p.Kind == PartKinds.Line && p.Class is "street" or "lane" or "road").Select(Points).ToList();
            bool Fronts(List<Spot> block) => block.Any(corner => streets.Any(line => line.Zip(line.Skip(1)).Any(leg => corner.FromSegment(leg.First, leg.Second) < FrontM / MetresToTheUnit)));
            var blocks = town.Parts.Where(p => p.Kind == PartKinds.Block && p.Class is "house" or "shop").Select(Points).Where(p => p.Count == 4 && Fronts(p)).ToList();
            houses += blocks.Count;
            walled += blocks.Count(b => blocks.Any(o => o != b && b.Any(corner => o.Any(other => (corner - other).Length < WallToWallM / MetresToTheUnit))));
            Assert.DoesNotContain(town.Parts, p => p.Kind == PartKinds.Area && p.Class is "garden" or "orchard");
        }
        Assert.True(houses >= Seeds * 20, $"{houses} houses");
        Assert.True(walled * 4 >= houses * 3, $"{walled} of {houses} houses stand wall to wall with a neighbour");
    }

    const double Walled = 0.5, TownReach = 3, SuburbOff = 6.5, SuburbReach = 2.5, OnTheWall = 0.05;

    [Fact]
    public void A_later_wall_ends_on_the_older_wall_it_meets_and_a_gate_joins_the_two()
    {
        var town = Settlements.Lay(Site(), "s", Middle, TownReach, 3, Packed, Walled, 0);
        town.Id = "old";
        var old = Walls.Of(town)!;
        var beside = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = ReliefGrid.Flat(Side, Side), HeightUnit = Side, Others = [town], Elders = [town] };
        var at = Middle + new Spot(SuburbOff, 0);
        Spot inTown = Middle + new Spot(TownReach / 2, 0), reach = new(SuburbReach, 0), wide = new(0, SuburbReach);
        var drawn = new Walls.Trace([inTown - wide, at + reach - wide, at + reach + wide, inTown + wide], [], true);
        var suburb = Settlements.Lay(beside, "s", at, SuburbReach, 4, Packed, Walled, 0, false, drawn);
        var runs = Of(suburb, PartKinds.Line, "wall").Select(Points).ToList();
        Assert.NotEmpty(runs);
        Assert.All(runs.SelectMany(run => run), p => Assert.True(!Enclosures.Inside(old.Corners, p) || Enclosures.Nearest(old.Corners, p).Reach < OnTheWall, $"the later wall runs inside the old town at {p}"));
        int ends = runs.SelectMany(run => new[] { run[0], run[^1] }).Count(end => Enclosures.Nearest(old.Corners, end).Reach < OnTheWall);
        Assert.True(ends >= 2, $"{ends} ends of the later wall stand on the old wall");
        Assert.DoesNotContain(suburb.Parts, p => p.Kind == PartKinds.Block && p.Class == "gatehouse" && Enclosures.Inside(old.Corners, Centre(p)));
        var joined = Walls.Joined(Site(), town, suburb);
        Assert.NotNull(joined);
        Assert.Equal(old.Gates.Count + 1, Walls.Of(joined!)!.Gates.Count);
        Assert.Null(Walls.Joined(Site(), joined!, suburb));
        var alone = Settlements.Lay(Site(null, town), "s", at, SuburbReach, 4, Packed, Walled, 0, false, drawn);
        Assert.Contains(Of(alone, PartKinds.Line, "wall").SelectMany(Points), p => Enclosures.Inside(old.Corners, p) && Enclosures.Nearest(old.Corners, p).Reach > OnTheWall);
    }

    const int CountrySeeds = 12;

    [Fact]
    public void Farms_come_as_a_long_house_a_yard_farm_or_a_manor_farm_with_its_pond()
    {
        int farms = 0, lone = 0, ponds = 0, cotes = 0;
        for (int seed = 1; seed <= CountrySeeds; seed++)
        {
            var country = BuiltDetails.Lay(Site(), "s", [new Spot(12, 12), new Spot(48, 48)], 22, seed, 0.3, 1);
            var yards = country.Parts.Where(p => p.Kind == PartKinds.Area && p.Class == "yard").Select(Centre).ToList();
            farms += yards.Count;
            var blocks = country.Parts.Where(p => p.Kind == PartKinds.Block).ToList();
            lone += yards.Count(yard => blocks.Count(b => (Centre(b) - yard).Length < 1) == 1);
            ponds += country.Parts.Count(p => p.Kind == PartKinds.Area && p.Class == "pond");
            cotes += Of(country, PartKinds.Block, "dovecote").Count;
        }
        Assert.True(farms >= CountrySeeds, $"{farms} farms");
        Assert.True(lone > 0 && lone < farms, $"{lone} of {farms} farms are a long house alone");
        Assert.True(ponds > 0 && cotes > 0, $"{ponds} fishponds and {cotes} dovecotes on the manor farms");
    }

    [Fact]
    public void A_wall_drawn_across_water_keeps_to_the_bank()
    {
        var site = Site(River());
        var bank = Middle - new Spot(0, 6);
        var drawn = new Walls.Trace([bank + new Spot(-4, -4), bank + new Spot(4, -4), bank + new Spot(4, 7), bank + new Spot(-4, 7)], [], true);
        var town = Settlements.Lay(site, "s", bank, 3, 5, Packed, Walled, 0, false, drawn);
        var wall = Of(town, PartKinds.Line, "wall").SelectMany(Points).ToList();
        Assert.NotEmpty(wall);
        Assert.All(wall, p => Assert.True(site.Buildable(p), $"the wall stands in the water at {p}"));
        Assert.Contains(wall, p => p.Y > Middle.Y - 2.5);
    }

    const double ShareApart = 70 / MetresToTheUnit, ShareReach = 10;

    [Fact]
    public void Shares_of_land_are_strips_of_one_width_that_stop_at_the_water()
    {
        var site = Site(River());
        var country = BuiltDetails.Lay(site, "s", [new Spot(10, 22), new Spot(50, 22)], ShareReach, 3, 0.5, 0, true);
        var strips = Of(country, PartKinds.Line, "hedge").Select(Points).ToList();
        Assert.True(strips.Count >= 20, $"{strips.Count} boundaries");
        Assert.All(strips, strip => Assert.True(Math.Abs(strip[0].X - strip[^1].X) < 1e-6, "a boundary runs straight out from the stroke"));
        var feet = strips.Select(strip => strip[0].X).Distinct().OrderBy(x => x).ToList();
        Assert.All(feet.Zip(feet.Skip(1), (a, b) => b - a), gap => Assert.Equal(ShareApart, gap, 6));
        Assert.All(strips.SelectMany(strip => strip), p => Assert.True(site.KindAt(p) != GroundKinds.Water, $"a boundary runs into the water at {p}"));
        Assert.Contains(strips, strip => strip.Max(p => p.Y) > 27 && strip.Max(p => p.Y) < 29);
        Assert.Contains(strips, strip => strip.Min(p => p.Y) < 13);
        Assert.Equal(1, BuiltThings.Remade(site, country, 3).Setting(BuiltDetails.Shares, 0));
    }

    [Fact]
    public void A_town_of_the_war_years_has_its_works_and_its_station()
    {
        var modern = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = ReliefGrid.Flat(Side, Side), HeightUnit = Side, Manner = Manners.Western };
        var town = Settlements.Lay(modern, "s", Middle, RowReach, 3, Sparse * 2, 0, 0);
        Assert.Single(Of(town, PartKinds.Block, "factory"));
        Assert.Single(Of(town, PartKinds.Block, "station"));
        Assert.Empty(Of(Settlements.Lay(Site(), "s", Middle, RowReach, 3, Sparse * 2, 0, 0), PartKinds.Block, "factory"));
        Assert.True(Catalogue.Fits(Catalogue.Find("hangar")!, false, true) && !Catalogue.Fits(Catalogue.Find("hangar")!, false) && !Catalogue.Fits(Catalogue.Find("hangar")!, true));
    }

    [Fact]
    public void Hedges_stop_at_a_road()
    {
        var highway = Line(BuiltKinds.Road, "road", new Spot(0, 30), new Spot(60, 30));
        var country = BuiltDetails.Lay(Site(null, highway), "s", [new Spot(15, 30), new Spot(45, 30)], 14, 5, 0.9, 0);
        var hedges = country.Parts.Where(p => p.Kind == PartKinds.Line && p.Class is "hedge" or "fence" or "ditch").ToList();
        Assert.True(hedges.Count > 5);
        Assert.All(hedges, h => Assert.True(Points(h).All(p => p.Y > 30) || Points(h).All(p => p.Y < 30), "no hedge crosses the road"));
    }

    const double LegSample = 0.02, FieldLegLeastM = 60;

    static IEnumerable<(Spot A, Spot B)> Bounds(BuiltThing country) =>
        country.Parts.Where(p => p.Kind == PartKinds.Line && p.Class is "hedge" or "fence" or "ditch" or "wall" && (Points(p)[0] - Points(p)[^1]).Length > LegSample)
            .SelectMany(p => Points(p).Zip(Points(p).Skip(1)));

    static IEnumerable<Spot> Sampled((Spot A, Spot B) leg)
    {
        int steps = Math.Max(1, (int)Math.Ceiling((leg.B - leg.A).Length / LegSample));
        return Enumerable.Range(0, steps + 1).Select(s => leg.A + (leg.B - leg.A) * (s / (double)steps));
    }

    [Fact]
    public void Field_bounds_never_cross_a_painted_stream_one_cell_wide()
    {
        var grid = ReliefGrid.Flat(Side, Side);
        for (int x = 0; x < grid.Cols; x++) grid.Kind[grid.Rows / 2 * grid.Cols + x] = GroundKinds.Water;
        var site = Site(grid);
        foreach (int seed in new[] { 3, 5, 7 })
            foreach (double plots in new[] { 0.1, 0.6 })
            {
                var country = BuiltDetails.Lay(site, "s", [new Spot(15, 15), new Spot(45, 45)], 14, seed, plots, 0);
                Assert.True(Bounds(country).Any(), $"seed {seed}, plots {plots}: no field bounds");
                Assert.All(Bounds(country), leg => Assert.DoesNotContain(Sampled(leg), p => site.Wet(p)));
            }
    }

    [Fact]
    public void Field_bounds_go_round_buildings_standing_and_the_farms_of_their_own_stroke()
    {
        var houses = new BuiltThing
        {
            Kind = BuiltKinds.Details,
            Parts = { BuiltSite.Block("house", new Spot(28, 28), new Spot(1, 0), 0.4, 0.2), BuiltSite.Block("barn", new Spot(33, 31), new Spot(0, 1), 0.3, 0.2) },
        };
        var site = Site(null, houses);
        foreach (int seed in new[] { 3, 5, 7 })
        {
            var country = BuiltDetails.Lay(site, "s", [new Spot(15, 15), new Spot(45, 45)], 14, seed, 0.9, 0.9);
            var blocks = houses.Parts.Concat(country.Parts.Where(p => p.Kind == PartKinds.Block)).Select(BuiltSite.Round).ToList();
            var fieldLegs = Bounds(country).Where(leg => (leg.B - leg.A).Length >= site.M(FieldLegLeastM)).ToList();
            Assert.True(blocks.Count > houses.Parts.Count && fieldLegs.Count > 5, $"seed {seed}: {blocks.Count} buildings, {fieldLegs.Count} field bounds");
            Assert.All(fieldLegs, leg => Assert.DoesNotContain(blocks, b => b.At.FromSegment(leg.A, leg.B) < b.Reach));
        }
    }

    [Fact]
    public void A_fort_opens_toward_the_road_and_is_joined_to_it()
    {
        var highway = Line(BuiltKinds.Road, "road", new Spot(5, 40), new Spot(55, 40));
        var fort = Forts.Lay(Site(null, highway), "s", Middle, 4, 2, 5, 0.5, 0);
        var road = Assert.Single(Of(fort, PartKinds.Line, "road"));
        Assert.Equal(40, Points(road)[^1].Y, 2);
        var gate = Assert.Single(Of(fort, PartKinds.Sign, "bridge"));
        Assert.True(Centre(gate).Y > 31, "the gate faces the road");
        Assert.Equal(4, Of(fort, PartKinds.Block, "barracks").Count);
        var alone = Assert.Single(Of(Forts.Lay(Site(), "s", Middle, 4, 2, 5, 0.5, 0), PartKinds.Line, "road"));
        Assert.All(Points(alone), p => Assert.True((p - Middle).Length < 4 * Forts.Reach * 1.5, "the way out ends at the foot of the glacis"));
        Assert.Single(Of(Camps.Lay(Site(null, highway), "s", Middle, 4, 2, 0), PartKinds.Line, "road"));
    }

    [Fact]
    public void A_fort_or_camp_dragged_over_a_river_stands_beside_it_and_over_open_water_is_not_laid()
    {
        var site = Site(River());
        var fort = Forts.Lay(site, "s", Middle, 3, 2, 5, 0.5, 0);
        Assert.NotEmpty(fort.Parts);
        Assert.All(Of(fort, PartKinds.Line, "rampart").SelectMany(Points), p => Assert.True(Math.Abs(p.Y - 30) > 1.2, "the rampart keeps off the river"));
        var camp = Camps.Lay(site, "s", Middle, 3, 2, 0);
        Assert.All(Of(camp, PartKinds.Line, "wall").SelectMany(Points), p => Assert.True(Math.Abs(p.Y - 30) > 1.2, "the camp keeps off the river"));
        Assert.True(Camps.Is(BuiltThings.Remade(site, camp, 3)));
        var sea = ReliefGrid.Flat(Side, Side);
        Array.Fill(sea.Kind, GroundKinds.Water);
        Assert.Empty(Forts.Lay(Site(sea), "s", Middle, 3, 2, 5, 0.5, 0).Parts);
        Assert.Empty(Camps.Lay(Site(sea), "s", Middle, 3, 2, 0).Parts);
    }

    [Fact]
    public void A_road_laid_through_a_place_gains_houses_along_it()
    {
        var village = Settlements.Lay(Site(), "s", Middle, 5, 4, 0.7, 0, 0);
        var road = BuiltRoads.Lay(Site(null, village), "s", [new Spot(20, 21), new Spot(40, 39)], "chaussee", false);
        var cleared = BuiltRoads.MadeWay(village, road, 1 / MetresToTheUnit) ?? village;
        var fronted = Settlements.Fronted(Site(), cleared, road);
        Assert.NotNull(fronted);
        var path = Points(road.Parts[0]);
        var added = fronted!.Parts.Skip(cleared.Parts.Count).Where(p => p.Kind == PartKinds.Block && p.Class == "house").ToList();
        Assert.True(added.Count >= 4, $"{added.Count} houses front the new road");
        Assert.All(added, h => Assert.True(Centre(h).FromSegment(path[0], path[^1]) < 0.6 && (Centre(h) - Middle).Length <= 5));
        Assert.Null(Settlements.Fronted(Site(), village, BuiltRoads.Lay(Site(), "s", [new Spot(2, 2), new Spot(8, 2)], "road", false)));
        Assert.Null(Settlements.Fronted(Site(), Settlements.Lay(Site(), "s", Middle, 5, 4, 0.7, 0.5, 0), road));
    }

    [Fact]
    public void A_road_laid_across_a_hedge_cuts_a_gap_in_it()
    {
        var country = new BuiltThing { Kind = BuiltKinds.Details };
        country.Parts.Add(BuiltSite.Line("hedge", [new Spot(10, 20), new Spot(30, 20), new Spot(50, 20)]));
        country.Parts.Add(BuiltSite.Line("hedge", [new Spot(10, 50), new Spot(50, 50)]));
        var road = BuiltRoads.Lay(Site(), "s", [new Spot(25, 5), new Spot(25, 35)], "chaussee", false);
        var cleared = BuiltRoads.MadeWay(country, road, 1 / MetresToTheUnit);
        Assert.NotNull(cleared);
        var hedges = Of(cleared!, PartKinds.Line, "hedge");
        Assert.Equal(3, hedges.Count);
        double half = BuiltRoads.HalfWidthM("chaussee") / MetresToTheUnit;
        Assert.All(hedges.SelectMany(Points), p => Assert.True(Math.Abs(p.X - 25) >= half - 0.001 || p.Y > 40));
        Assert.Contains(hedges, h => Points(h).Any(p => Math.Abs(p.X - (25 - half)) < 0.01));
    }

    static BuiltThing Fields(double y, params string[] classes)
    {
        var country = new BuiltThing { Kind = BuiltKinds.Details, Sheet = "s" };
        foreach (var (cls, i) in classes.Select((c, i) => (c, i))) country.Parts.Add(BuiltSite.Line(cls, [new Spot(5, y + i), new Spot(55, y + i)]));
        return country;
    }

    static bool CutAt(BuiltThing cleared, string cls, double x) =>
        Of(cleared, PartKinds.Line, cls) is { Count: 2 } pieces && pieces.SelectMany(Points).All(p => Math.Abs(p.X - x) > 0.01);

    [Fact]
    public void A_wall_laid_across_field_bounds_cuts_a_gap_in_each()
    {
        string[] bounds = ["hedge", "fence", "ditch"];
        var wall = Works.Lay(Site(), "s", [new Spot(30, 5), new Spot(30, 55)], Works.Wall, Works.NoTowers, false);
        var cleared = Works.Cleared(Fields(20, bounds), wall, 1 / MetresToTheUnit);
        Assert.NotNull(cleared);
        Assert.All(bounds, cls => Assert.True(CutAt(cleared!, cls, 30), $"the {cls} is cut where the wall crosses it"));
        var hedge = Works.Lay(Site(), "s", [new Spot(30, 5), new Spot(30, 55)], Works.Hedge, Works.NoTowers, false);
        Assert.Null(Works.Cleared(Fields(20, bounds), hedge, 1 / MetresToTheUnit));
    }

    [Fact]
    public void A_walled_town_or_fort_cuts_the_field_bounds_its_walls_and_ditches_cross()
    {
        var site = Site();
        var town = Settlements.Lay(site, "s", Middle, 6, 4, 0.7, 1, 0);
        var fort = Forts.Lay(site, "s", Middle, 4, 2, 5, 0.5, 0);
        foreach (var laid in new[] { town, fort })
        {
            var defences = laid.Parts.Where(BuiltSite.IsDefence).Select(Points).ToList();
            Assert.NotEmpty(defences);
            var cleared = Works.Cleared(Fields(Middle.Y, "hedge"), laid, 1 / MetresToTheUnit);
            Assert.NotNull(cleared);
            var legs = Of(cleared!, PartKinds.Line, "hedge").SelectMany(h => Points(h).Zip(Points(h).Skip(1))).ToList();
            Assert.True(legs.Count > 1, "the hedge is cut");
            Assert.DoesNotContain(legs, leg => defences.Any(d => d.Zip(d.Skip(1)).Any(l => BuiltSite.Crossing(leg.First, leg.Second, l.First, l.Second) != null)));
        }
    }

    [Fact]
    public void A_field_bound_moved_by_hand_is_still_the_umpire_s_after_a_road_or_wall_cuts_it_and_stays_cut_when_its_country_is_laid_again()
    {
        const string Flags = "flags";
        Spot[] across = [new(30, 5), new(30, 55)];
        var road = Line(BuiltKinds.Road, "road", across);
        var wall = Works.Lay(Site(), "s", across, Works.Wall, Works.NoTowers, false);
        foreach (var cut in new Func<BuiltThing, BuiltThing?>[] { c => BuiltRoads.MadeWay(c, road, 1 / MetresToTheUnit), c => Works.Cleared(c, wall, 1 / MetresToTheUnit) })
        {
            var country = BuiltDetails.Lay(Site(), "s", [new Spot(15, 30), new Spot(45, 30)], 14, 3, 0.9, 0);
            var own = BuiltSite.Line("hedge", [new Spot(8, 29.5), new Spot(52, 29.5)]);
            (own.Kept, own.Surface) = (true, Flags);
            country.Parts.Add(own);
            var cleared = cut(country);
            Assert.NotNull(cleared);
            var pieces = cleared!.Parts.Where(p => p.Kept).ToList();
            Assert.Equal(2, pieces.Count);
            Assert.All(pieces, p => Assert.Equal(("hedge", Flags), (p.Class, p.Surface)));
            Assert.All(pieces.SelectMany(Points), p => Assert.True(Math.Abs(p.X - 30) > 0.01, "the bound is cut where it is crossed"));
            var again = BuiltThings.Remade(Site(null, road, wall), cleared, 5);
            var kept = again.Parts.Where(p => p.Kept).ToList();
            Assert.Equal(2, kept.Count);
            Assert.Equal(pieces.Select(p => p.At), kept.Select(p => p.At));
        }
    }

    [Fact]
    public void Field_bounds_stop_at_a_wall_or_ditch_already_laid()
    {
        var wall = Works.Lay(Site(), "s", [new Spot(30, 5), new Spot(30, 55)], Works.Wall, Works.NoTowers, true);
        var lines = wall.Parts.Where(BuiltSite.IsDefence).Select(Points).ToList();
        foreach (int seed in new[] { 3, 5, 7 })
        {
            var country = BuiltDetails.Lay(Site(null, wall), "s", [new Spot(15, 30), new Spot(45, 30)], 14, seed, 0.9, 0);
            var legs = Bounds(country).ToList();
            Assert.True(legs.Count > 5, $"seed {seed}: {legs.Count} field bounds");
            Assert.DoesNotContain(legs, leg => lines.Any(l => l.Zip(l.Skip(1)).Any(w => BuiltSite.Crossing(leg.A, leg.B, w.First, w.Second) != null)));
        }
    }

    [Fact]
    public void A_camp_keeps_off_even_a_narrow_river()
    {
        var narrow = ReliefGrid.Flat(Side, Side);
        int row = narrow.Rows / 2;
        for (int x = 0; x < narrow.Cols; x++) narrow.Kind[row * narrow.Cols + x] = GroundKinds.Water;
        var camp = Camps.Lay(Site(narrow), "s", new Spot(30, 30.4), 3, 2, 0);
        Assert.NotEmpty(camp.Parts);
        var wall = Of(camp, PartKinds.Line, "wall").SelectMany(Points).ToList();
        Assert.True(wall.All(p => p.Y > 30.2) || wall.All(p => p.Y < 29.8), "the camp stands on one bank");
    }

    [Fact]
    public void A_place_laid_on_an_ancient_map_has_no_cross_or_shrine_and_keeps_none_when_laid_again()
    {
        var later = Settlements.Lay(Site(), "s", Middle, 5, 4, 0.5, 0, 0);
        Assert.NotEmpty(Of(later, PartKinds.Sign, "cross"));
        var old = Settlements.Lay(Site(), "s", Middle, 5, 4, 0.5, 0, 0, old: true);
        Assert.Empty(Of(old, PartKinds.Sign, "cross"));
        Assert.Empty(Of(old, PartKinds.Sign, "shrine"));
        Assert.Single(Of(old, PartKinds.Block, "church"));
        var again = BuiltThings.Remade(Site(), old, 9);
        Assert.Empty(Of(again, PartKinds.Sign, "cross"));
        Assert.Equal(1, again.Setting(Settlements.Old, 0));
    }

    [Fact]
    public void A_thing_remembers_the_scale_it_was_laid_at_and_laying_it_again_takes_the_scale_of_the_day()
    {
        var g = CoreSamples.State();
        g.Sheets.Add(new SheetDef { Id = "s-000040", Size = new Size2(40, 20) });
        g.NextId = 60;
        g.Calibration.UnitsPerMeter = 0.02;
        Assert.Null(KTable.Core.Protocol.StateMachine.Apply(g, new KTable.Core.Protocol.LayBuilt { Thing = CoreSamples.Built("", "s-000040") }, out _));
        Assert.Equal(0.02, g.Built[0].Setting(BuiltThings.Scale, 0));
        g.Calibration.UnitsPerMeter = 0.2;
        Assert.Equal(0.02, BuiltGeometry.Moved(g.Built[0], 100, 0).Setting(BuiltThings.Scale, 0));
        var close = new BuiltSite { Width = 40, Height = 20, UnitsPerMetre = 0.2, Grid = ReliefGrid.Flat(40, 20) };
        Assert.Equal(0.2, BuiltThings.Remade(close, g.Built[0], 5).Setting(BuiltThings.Scale, 0));
    }

    [Fact]
    public void A_part_is_turned_and_sized_about_its_own_middle_and_kept_from_then_on()
    {
        var thing = new BuiltThing { Outline = { 0, 0, 5000, 0 }, Parts = { BuiltSite.Block("house", new Spot(10, 10), new Spot(1, 0), 4, 2), BuiltSite.Sign("cart", new Spot(3, 3)) } };
        var turned = BuiltThings.WithPartTurned(thing, 0, Math.PI / 2);
        Assert.Equal(new Spot(10, 10), Centre(turned.Parts[0]));
        Assert.Equal(2, Points(turned.Parts[0]).Max(p => p.X) - Points(turned.Parts[0]).Min(p => p.X), 2);
        Assert.Equal(4, Points(turned.Parts[0]).Max(p => p.Y) - Points(turned.Parts[0]).Min(p => p.Y), 2);
        Assert.True(turned.Parts[0].Kept && !thing.Parts[0].Kept);
        var sized = BuiltThings.WithPartSized(thing, 0, 1.5);
        Assert.Equal(new Spot(10, 10), Centre(sized.Parts[0]));
        Assert.Equal(6, Points(sized.Parts[0]).Max(p => p.X) - Points(sized.Parts[0]).Min(p => p.X), 2);
        var cart = BuiltThings.WithPartTurned(thing, 1, Math.PI / 6);
        Assert.Equal(300, cart.Parts[1].Turn);
        Assert.Equal(new Spot(3, 3), Centre(cart.Parts[1]));
        Assert.Equal(3300, BuiltThings.WithPartTurned(thing, 1, -Math.PI / 6).Parts[1].Turn);
    }

    [Fact]
    public void A_whole_place_turns_about_its_middle()
    {
        const int U = BuiltGeometry.PerUnit;
        var thing = new BuiltThing { Outline = { 10 * U, 10 * U, 15 * U, 10 * U }, Parts = { BuiltSite.Block("house", new Spot(14, 10), new Spot(1, 0), 2, 1), BuiltSite.Sign("well", new Spot(10, 10)) } };
        var turned = BuiltThings.Turned(thing, Math.PI / 2);
        Assert.Equal(10, Centre(turned.Parts[0]).X, 2);
        Assert.Equal(14, Centre(turned.Parts[0]).Y, 2);
        Assert.Equal(new Spot(10, 10), Centre(turned.Parts[1]));
        Assert.Equal(new[] { 10 * U, 10 * U, 10 * U, 15 * U }, turned.Outline);
    }

    [Fact]
    public void A_thing_added_by_hand_joins_the_place_and_is_kept_when_the_place_is_laid_again()
    {
        var site = Site();
        var village = Settlements.Lay(site, "s", Middle, 4, 4, 0.4, 0, 0);
        Assert.All(BuiltThings.Addable, id => Assert.Equal(Catalogue.Find(id)!.Laid, BuiltThings.Made(site, id, Middle)[0].Class));
        Assert.Equal(["mill", "mill"], BuiltThings.Made(site, "windmill", Middle).Select(p => p.Class));
        var barn = BuiltThings.Made(site, "barn", new Spot(31, 33))[0];
        Assert.Equal(PartKinds.Block, barn.Kind);
        Assert.Equal(18 / MetresToTheUnit, Points(barn).Max(p => p.X) - Points(barn).Min(p => p.X), 3);
        Assert.Equal(PartKinds.Sign, BuiltThings.Made(site, "stall", Middle)[0].Kind);
        var more = BuiltThings.WithPart(village, barn);
        Assert.Equal(village.Parts.Count + 1, more.Parts.Count);
        var again = BuiltThings.Remade(site, more, 9);
        Assert.Contains(again.Parts, p => p.Class == "barn" && p.Kept && Centre(p) == Centre(barn));
    }

    [Fact]
    public void Changing_a_laid_place_s_houses_keeps_its_seed_name_and_main_street()
    {
        var site = Site();
        var village = Settlements.Lay(site, "s", Middle, 5, 4, 0.3, 0, 0);
        village.Id = "w-1";
        village.Name = "Aubach";
        var denser = village.Clone();
        denser.Settings[Settlements.Houses] = 0.9;
        var town = BuiltThings.Remade(site, denser, village.Seed);
        Assert.Equal(("w-1", "Aubach", village.Seed), (town.Id, town.Name, town.Seed));
        Assert.True(Of(town, PartKinds.Block, "house").Count > 2 * Of(village, PartKinds.Block, "house").Count);
        Assert.Equal(Points(Of(village, PartKinds.Line, "street")[0]), Points(Of(town, PartKinds.Line, "street")[0]));
    }

    [Fact]
    public void A_lane_drawn_through_a_place_gains_houses_as_a_road_does()
    {
        Assert.Contains("lane", BuiltRoads.Roads);
        Assert.Contains("street", BuiltRoads.Roads);
        var village = Settlements.Lay(Site(), "s", Middle, 5, 4, 0.7, 0, 0);
        var lane = BuiltRoads.Lay(Site(null, village), "s", [new Spot(27, 26), new Spot(27, 34)], "lane", false);
        Assert.Equal("lane", lane.Parts[0].Class);
        var cleared = BuiltRoads.MadeWay(village, lane, 1 / MetresToTheUnit) ?? village;
        var fronted = Settlements.Fronted(Site(), cleared, lane);
        Assert.NotNull(fronted);
        Assert.True(fronted!.Parts.Count > cleared.Parts.Count);
    }

    [Fact]
    public void A_sign_is_sized_by_a_size_it_keeps_and_carries_through_a_copy()
    {
        var thing = new BuiltThing { Outline = { 0, 0, 5000, 0 }, Parts = { BuiltSite.Sign("mound", new Spot(3, 3)) } };
        Assert.Equal(1, thing.Parts[0].Size);
        var sized = BuiltThings.WithPartSized(thing, 0, 4);
        Assert.Equal(4, sized.Parts[0].Size, 6);
        Assert.True(sized.Parts[0].Kept && !thing.Parts[0].Kept);
        Assert.Equal(new Spot(3, 3), Centre(sized.Parts[0]));
        Assert.Equal(10, BuiltThings.WithPartSized(sized, 0, 5).Parts[0].Size, 6);
        Assert.Equal(BuiltPart.LeastSizePercent, BuiltThings.WithPartSized(BuiltThings.WithPartSized(thing, 0, 0.2), 0, 0.2).Parts[0].SizePercent);
        Assert.Equal(0, BuiltThings.WithPartSized(sized, 0, 0.25).Parts[0].SizePercent);
        var copied = Json.Clone(sized);
        Assert.Equal(400, copied.Parts[0].SizePercent);
        Assert.Equal(400, copied.Clone().Parts[0].SizePercent);
        Assert.DoesNotContain("SizePercent", Json.Serialize(thing));
    }
}
