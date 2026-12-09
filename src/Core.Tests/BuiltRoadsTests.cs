using KTable.Core.Model;

namespace KTable.Core.Tests;

public class BuiltRoadsTests
{
    const double Side = 60, MetresToTheUnit = 50;

    static BuiltSite Site(ReliefGrid? grid = null, params BuiltThing[] others) =>
        new() { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = grid, HeightUnit = Side, Others = others };

    static ReliefGrid River(double from, double to)
    {
        var grid = ReliefGrid.Flat(Side, Side);
        for (int y = 0; y < grid.Rows; y++)
            for (int x = (int)(grid.Cols * from); x < (int)(grid.Cols * to); x++) grid.Kind[y * grid.Cols + x] = GroundKinds.Water;
        return grid;
    }

    [Fact]
    public void A_road_that_finds_its_way_within_one_relief_cell_follows_its_waypoints()
    {
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / 24414.5, Grid = ReliefGrid.Flat(Side, Side), HeightUnit = Side };
        var track = BuiltRoads.Lay(site, "s", [new Spot(30, 30), new Spot(30.05, 30.03), new Spot(30.1, 30)], "track", true);
        Assert.Contains(track.Parts, p => p.Class == "track" && p.At.Count >= 4);
    }

    [Fact]
    public void A_road_across_a_planet_sized_map_stays_a_few_thousand_points()
    {
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / 75000.0, Grid = ReliefGrid.Flat(Side, Side), HeightUnit = Side };
        foreach (var cls in new[] { "track", "chaussee" })
        {
            var road = BuiltRoads.Lay(site, "s", [new Spot(5, 5), new Spot(30, 20), new Spot(55, 50)], cls, true);
            Assert.InRange(road.Parts.Sum(p => p.At.Count / 2), 2, 25000);
        }
    }

    const int CoarseCells = 16, ArcClicks = 12;
    const double ArcRadius = 25, ArcSlack = 1.25;

    [Fact]
    public void A_bend_shift_clicked_on_a_coarse_map_keeps_to_its_clicks()
    {
        var grid = new ReliefGrid(CoarseCells, CoarseCells);
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = grid, HeightUnit = Side };
        double within = Side / (CoarseCells - 1) * 0.35 * ArcSlack;
        var clicks = Enumerable.Range(0, ArcClicks).Select(i => new Spot(10, 10) + Spot.Toward(i * Math.PI / 2 / (ArcClicks - 1)) * ArcRadius).ToList();
        foreach (var cls in new[] { "street", "road" })
        {
            var line = BuiltRoads.Lay(site, "s", clicks, cls, false).Parts.Single(p => p.Kind == PartKinds.Line && p.Class == cls);
            var road = BuiltGeometry.Points(line.At).Select(Spot.Of).ToList();
            double worst = clicks.Max(c => road.Zip(road.Skip(1)).Min(leg => c.FromSegment(leg.First, leg.Second)));
            Assert.True(worst <= within, $"{cls}: a click lies {worst:0.00} from the road, more than {within:0.00}");
            Assert.True(road.Count >= ArcClicks / 2, $"{cls}: the bend keeps {road.Count} points");
        }
    }

    [Fact]
    public void A_road_runs_through_its_waypoints_with_its_corners_rounded()
    {
        var road = BuiltRoads.Lay(Site(), "s", [new Spot(10, 10), new Spot(30, 10), new Spot(30, 40)], "road", false);
        Assert.Equal(BuiltKinds.Road, road.Kind);
        var line = Assert.Single(road.Parts);
        var points = BuiltGeometry.Points(line.At).Select(Spot.Of).ToList();
        Assert.Equal(new Spot(10, 10), points[0]);
        Assert.Equal(new Spot(30, 40), points[^1]);
        Assert.True(points.Count > 3, "the corner is cut into several points");
        Assert.DoesNotContain(new Spot(30, 10), points);
        Assert.Equal(6, road.Outline.Count);
    }

    [Fact]
    public void A_road_over_water_gets_a_bridge_spanning_the_water_and_a_track_over_a_narrow_one_a_ford()
    {
        var site = Site(River(0.5, 0.56));
        var road = BuiltRoads.Lay(site, "s", [new Spot(10, 30), new Spot(50, 30)], "road", false);
        var bridge = Assert.Single(road.Parts, p => p.Kind == PartKinds.Sign);
        Assert.Equal("bridge", bridge.Class);
        Assert.InRange(bridge.At[0] / (double)BuiltGeometry.PerUnit, 30, 34);
        var ends = BuiltGeometry.Points(bridge.At).Select(Spot.Of).ToList();
        Assert.Equal(3, ends.Count);
        Assert.InRange((ends[2] - ends[1]).Length, 3.4, 4.4);
        var narrow = Site(River(0.5, 0.505));
        var track = BuiltRoads.Lay(narrow, "s", [new Spot(10, 30), new Spot(50, 30)], "track", false);
        Assert.Equal("ford", Assert.Single(track.Parts, p => p.Kind == PartKinds.Sign).Class);
    }

    const double ValleyTop = 0.8, ValleyDeep = 0.16, RiverHalf = 7.5 / MetresToTheUnit, LandHalf = 9.5 / MetresToTheUnit;

    static BuiltThing DrawnRiver() => new() { Kind = BuiltKinds.Water, Parts = { BuiltSite.Line("river", [new Spot(30, 5), new Spot(30, 55)]) } };

    static List<Spot> Ends(BuiltPart bridge) => BuiltGeometry.Points(bridge.At).Select(Spot.Of).Skip(1).ToList();

    [Fact]
    public void A_road_over_a_drawn_river_is_carried_on_a_span_from_bank_to_bank_up_to_the_top_of_each_bank()
    {
        var valley = ReliefGrid.Flat(Side, Side);
        for (int y = 0; y < valley.Rows; y++)
            for (int x = 0; x < valley.Cols; x++)
                valley.H[y * valley.Cols + x] = (float)(ValleyDeep / Side * Math.Min(Math.Abs(x * Side / (valley.Cols - 1) - 30) / ValleyTop, 1));
        var deep = Site(valley, DrawnRiver());
        var bridge = Assert.Single(BuiltRoads.Lay(deep, "s", [new Spot(10, 30), new Spot(50, 30)], "road", false).Parts, p => p.Kind == PartKinds.Sign);
        Assert.Equal("bridge", bridge.Class);
        Assert.Equal(6, bridge.At.Count);
        foreach (var end in Ends(bridge))
        {
            Assert.InRange(Math.Abs(end.X - 30), ValleyTop * 0.9, ValleyTop * 1.2);
            Assert.True(deep.HeightAt(end) >= ValleyDeep * 0.9, $"the end at {end} stands on the bank top: {deep.HeightAt(end):0.000} of {ValleyDeep}");
        }
        var flat = Site(null, DrawnRiver());
        var level = Assert.Single(BuiltRoads.Lay(flat, "s", [new Spot(10, 30), new Spot(50, 30)], "road", false).Parts, p => p.Kind == PartKinds.Sign);
        Assert.All(Ends(level), end => Assert.InRange(Math.Abs(end.X - 30), LandHalf * 0.9, LandHalf * 1.1));
        var slant = Assert.Single(BuiltRoads.Lay(flat, "s", [new Spot(10, 10), new Spot(50, 50)], "road", false).Parts, p => p.Kind == PartKinds.Sign);
        Assert.All(Ends(slant), end => Assert.True(Math.Abs(end.X - 30) > RiverHalf, $"a slanting span reaches past the river's bank: {end}"));
        var town = Settlements.Lay(Site(null, DrawnRiver()), "s", new Spot(30, 30), 5, 4, 0.7, 0, 0);
        var spans = town.Parts.Where(p => p.Kind == PartKinds.Sign && p.Class == "bridge").ToList();
        Assert.NotEmpty(spans);
        Assert.All(spans, span => Assert.True(span.At.Count == 6 && Ends(span).All(e => Math.Abs(e.X - 30) > RiverHalf), "a town street crosses the river on a span"));
    }

    static BuiltPart Bridged(int manner, string road, string? surface = null) =>
        BuiltRoads.Lay(new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Manner = manner, Others = [DrawnRiver()] }, "s",
            [new Spot(10, 30), new Spot(50, 30)], road, false, surface).Parts.Single(p => p.Kind == PartKinds.Sign && p.Class == "bridge");

    [Fact]
    public void A_bridge_is_timber_or_stone_by_its_culture_and_road_and_as_wide_as_its_road()
    {
        Assert.Equal(Looks.Flags, Bridged(Manners.Gothic, "road").Surface);
        Assert.Equal(Looks.Planks, Bridged(Manners.Gothic, "lane").Surface);
        Assert.Equal(Looks.Planks, Bridged(Manners.Gothic, "track").Surface);
        Assert.Equal(Looks.Planks, Bridged(Manners.Rus, "road").Surface);
        Assert.Equal(Looks.Planks, Bridged(Manners.Tribal, "road").Surface);
        Assert.Equal(Looks.Flags, Bridged(Manners.Roman, "chaussee").Surface);
        Assert.Equal(Looks.Flags, Bridged(Manners.Soviet, "road").Surface);
        Assert.Equal(Looks.Planks, Bridged(Manners.Gothic, "road", Looks.Planks).Surface);
        Assert.Equal(Looks.Flags, Bridged(Manners.Rus, "road", Looks.Cobbles).Surface);
        double Half(string road) => BuiltSite.DeckHalfOf(Bridged(Manners.Gothic, road));
        Assert.Equal(BuiltSite.DeckWideM / 2, Half("road"), 3);
        Assert.True(Half("track") < Half("lane") && Half("lane") < Half("road") && Half("road") < Half("chaussee") && Half("chaussee") < Half("highway"),
            $"decks: track {Half("track"):0.0}, lane {Half("lane"):0.0}, road {Half("road"):0.0}, chaussee {Half("chaussee"):0.0}, highway {Half("highway"):0.0} m");
        var highway = new BuiltThing { Kind = BuiltKinds.Road, Parts = { BuiltSite.Line("highway", [new Spot(5, 30), new Spot(55, 30)]) } };
        var river = BuiltRoads.Lay(new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Manner = Manners.Gothic, Others = [highway] }, "s",
            [new Spot(30, 5), new Spot(30, 55)], "river", false);
        var over = Assert.Single(river.Parts, p => p.Kind == PartKinds.Sign);
        Assert.Equal(BuiltSite.DeckPercent("highway"), over.SizePercent);
        Assert.True(Math.Abs(BuiltGeometry.Points(over.At).Select(Spot.Of).Skip(1).Sum(e => e.Y - 30)) < 1e-6 && over.At.Count == 6, "a river laid across a highway leaves it a span");
    }

    const double WiderBy = 1.5;

    [Fact]
    public void A_road_given_planks_lays_its_bridges_in_timber_and_one_bridge_can_be_given_stone()
    {
        var road = BuiltRoads.Lay(new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Manner = Manners.Gothic, Others = [DrawnRiver()] }, "s",
            [new Spot(10, 30), new Spot(50, 30)], "road", false);
        int line = road.Parts.FindIndex(p => p.Kind == PartKinds.Line), span = road.Parts.FindIndex(Looks.Spans);
        Assert.Equal(Looks.Flags, road.Parts[span].Surface);
        var middle = Spot.Of(BuiltGeometry.Points(road.Parts[span].At)[0]);
        var river = DrawnRiver();
        var (onRoad, reach) = BuiltThings.Nearest(road, middle, 0, 1 / MetresToTheUnit);
        Assert.Equal(span, onRoad);
        Assert.True(reach < BuiltThings.Nearest(river, middle, 0, 1 / MetresToTheUnit).Reach, "a click on the deck picks the bridge before the road it carries and the river under it");
        var planked = Looks.WithSurface(road, line, Looks.Planks);
        Assert.Equal(Looks.Planks, planked.Parts[span].Surface);
        var stone = Looks.WithSurface(planked, span, Looks.Flags);
        Assert.Equal(Looks.Flags, stone.Parts[span].Surface);
        Assert.Equal(Looks.Planks, stone.Parts[line].Surface);
        var wider = BuiltThings.WithPartSized(stone, span, WiderBy);
        Assert.Equal(BuiltSite.DeckHalfOf(stone.Parts[span]) * WiderBy, BuiltSite.DeckHalfOf(wider.Parts[span]), 3);
        Assert.Equal(stone.Parts[span].At, wider.Parts[span].At);
    }

    [Fact]
    public void A_gatehouse_stood_on_a_bridge_turns_across_its_deck_joins_its_road_and_is_picked_before_the_deck()
    {
        double perMetre = 1 / MetresToTheUnit;
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = perMetre, Manner = Manners.Gothic, Others = [DrawnRiver()] };
        var road = BuiltRoads.Lay(site, "s", [new Spot(10, 30), new Spot(50, 30)], "road", false);
        road.Id = "r";
        int span = road.Parts.FindIndex(Looks.Spans);
        var ends = BuiltGeometry.Points(road.Parts[span].At).Select(Spot.Of).ToList();
        Spot way = (ends[2] - ends[1]).Unit, run = ends[2] - ends[1];
        var stood = BuiltSite.Block("gatehouse", ends[1] + run * 0.3 + way.Left * perMetre, new Spot(1, 0.4), 9.6 * perMetre, 6 * perMetre);
        var (host, gate) = BuiltSite.Decked([road], "s", stood, perMetre)!.Value;
        Assert.Same(road, host);
        var centre = BuiltSite.Round(gate).At;
        Assert.True(Math.Abs((centre - ends[1]).Dot(way.Left)) < 1e-4, "it stands on the deck's middle line");
        var corners = BuiltGeometry.Points(gate.At).Select(Spot.Of).ToList();
        Assert.True(Math.Abs((corners[1] - corners[0]).Unit.Dot(way)) < 1e-3, "its front runs across the deck, so the road passes through it");
        Assert.True((corners[1] - corners[0]).Length > 2 * BuiltSite.DeckHalfOf(road.Parts[span]) * perMetre, "it stands wider than the deck");
        var towered = BuiltThings.WithPart(road, gate);
        int tower = towered.Parts.Count - 1;
        Assert.Same(towered.Parts[span], BuiltSite.DeckUnder(towered, towered.Parts[tower], perMetre));
        Assert.Equal(tower, BuiltThings.Nearest(towered, centre, 0, perMetre).Part);
        Assert.Equal(span, BuiltThings.Nearest(towered, ends[1] + run * 0.9, 0, perMetre).Part);
        var again = BuiltThings.Remade(site, towered, towered.Seed);
        Assert.Contains(again.Parts, p => BuiltSite.Gateway(p) && BuiltSite.DeckUnder(again, p, perMetre) != null);
        Assert.Null(BuiltSite.Decked([road], "s", BuiltSite.Block("gatehouse", new Spot(12, 30), new Spot(1, 0), 9.6 * perMetre, 6 * perMetre), perMetre));
        Assert.Null(BuiltSite.DeckUnder(road, BuiltSite.Block("house", centre, new Spot(1, 0), 9.6 * perMetre, 6 * perMetre), perMetre));
    }

    [Fact]
    public void A_road_that_finds_its_way_goes_round_the_hill()
    {
        var grid = ReliefGrid.Flat(Side, Side);
        for (int y = 0; y < grid.Rows; y++)
            for (int x = 0; x < grid.Cols; x++)
            {
                double dx = (x / (double)(grid.Cols - 1) - 0.5) * Side, dy = (y / (double)(grid.Rows - 1) - 0.5) * Side;
                grid.H[y * grid.Cols + x] = (float)(0.1 * Math.Exp(-(dx * dx + dy * dy) / 3));
            }
        var straight = BuiltRoads.Lay(Site(grid), "s", [new Spot(8, 30), new Spot(52, 30)], "road", false);
        var found = BuiltRoads.Lay(Site(grid), "s", [new Spot(8, 30), new Spot(52, 30)], "road", true);
        double Farthest(BuiltThing t) => BuiltGeometry.Points(t.Parts[0].At).Max(p => Math.Abs(p.Y / (double)BuiltGeometry.PerUnit - 30));
        Assert.True(Farthest(straight) < 0.08, "a road laid straight only wanders a few metres");
        Assert.True(Farthest(BuiltRoads.Lay(Site(grid), "s", [new Spot(8, 30), new Spot(52, 30)], "chaussee", false)) < 0.01, "a chaussée runs dead straight");
        Assert.True(Farthest(found) > 1, $"the found road swings {Farthest(found):0.0} units aside");
    }

    [Theory]
    [InlineData("road", 46, 3)]
    [InlineData("track", 52, 1)]
    [InlineData("lane", 52, 1)]
    public void A_long_road_over_steep_hills_lays_its_hairpins_end_to_end(string cls, int waypoints, int seed)
    {
        const double Wide = 300, MetresToUnit = 100;
        var grid = ReliefGrid.Flat(Wide, Wide);
        for (int y = 0; y < grid.Rows; y++)
            for (int x = 0; x < grid.Cols; x++)
            {
                double u = x / (double)(grid.Cols - 1) * Wide, v = y / (double)(grid.Rows - 1) * Wide;
                grid.Kind[y * grid.Cols + x] = (x + y) % 37 == 0 ? GroundKinds.Water : GroundKinds.Grass;
                grid.H[y * grid.Cols + x] = (float)((Math.Sin(u * 0.07) * Math.Cos(v * 0.05) * 400 + Math.Sin(u * 0.31 + v * 0.23) * 60) / MetresToUnit);
            }
        var dice = new Random(seed);
        var pts = new List<Spot>();
        double px = 20 + dice.NextDouble() * 50, pz = 20 + dice.NextDouble() * 50;
        for (int i = 0; i < waypoints; i++)
        {
            pts.Add(new Spot(Math.Clamp(px, 1, Wide - 1), Math.Clamp(pz, 1, Wide - 1)));
            px += dice.NextDouble() * 7 - 1.5;
            pz += dice.NextDouble() * 7 - 1.5;
        }
        var site = new BuiltSite { Width = Wide, Height = Wide, UnitsPerMetre = 1 / MetresToUnit, Grid = grid, HeightUnit = 1, Manner = Manners.Continental };
        var line = BuiltRoads.Lay(site, "s", pts, cls, true).Parts.First(p => p.Kind == PartKinds.Line && p.Class == cls);
        var laid = BuiltGeometry.Points(line.At).Select(Spot.Of).ToList();
        Assert.True((laid[0] - pts[0]).Length < 1 && (laid[^1] - pts[^1]).Length < 1, "the road runs from its first waypoint to its last");
        Assert.True(laid.Zip(laid.Skip(1)).All(leg => (leg.Second - leg.First).Length < 20), "the road runs on without jumping back over itself");
    }

    [Fact]
    public void Details_lay_boundaries_and_farms_only_where_the_stroke_passed_and_join_farms_to_the_road()
    {
        var road = new BuiltThing { Kind = BuiltKinds.Road, Parts = { BuiltSite.Line("road", [new Spot(5, 20), new Spot(55, 20)]) } };
        var site = Site(null, road);
        var stroke = new[] { new Spot(15, 30), new Spot(45, 30) };
        var laid = BuiltDetails.Lay(site, "s", stroke, 10, 3, 0.6, 0.6);
        Assert.Equal(Json.Serialize(laid), Json.Serialize(BuiltDetails.Lay(site, "s", stroke, 10, 3, 0.6, 0.6)));
        Assert.Contains(laid.Parts, p => p.Class == "farm");
        Assert.Contains(laid.Parts, p => p.Class is "hedge" or "fence");
        Assert.Contains(laid.Parts, p => p.Class == "track");
        Assert.All(laid.Parts.Where(p => p.Kind == PartKinds.Block), p => Assert.InRange(p.At[1] / (double)BuiltGeometry.PerUnit, 18, 42));
        var bare = BuiltDetails.Lay(site, "s", stroke, 10, 3, 0, 0);
        Assert.Empty(bare.Parts);
    }

    [Fact]
    public void A_bridge_given_its_own_deck_keeps_it_when_its_road_is_laid_again()
    {
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Manner = Manners.Gothic, Others = [DrawnRiver()] };
        var road = BuiltRoads.Lay(site, "s", [new Spot(10, 30), new Spot(50, 30)], "road", false);
        int span = road.Parts.FindIndex(Looks.Spans);
        var own = BuiltThings.WithPartSized(Looks.WithSurface(road, span, Looks.Planks), span, WiderBy);
        var again = BuiltThings.Remade(site, own, own.Seed);
        var deck = Assert.Single(again.Parts, Looks.Spans);
        Assert.Equal((Looks.Planks, own.Parts[span].SizePercent), (deck.Surface, deck.SizePercent));
        var plain = BuiltThings.Remade(site, road, road.Seed);
        Assert.Equal((road.Parts[span].Surface, road.Parts[span].SizePercent), (Assert.Single(plain.Parts, Looks.Spans).Surface, plain.Parts.Single(Looks.Spans).SizePercent));
    }
}
