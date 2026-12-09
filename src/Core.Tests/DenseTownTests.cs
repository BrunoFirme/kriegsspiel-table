using KTable.Core.Model;

namespace KTable.Core.Tests;

public class DenseTownTests
{
    const double Side = 140, MetresToTheUnit = 10, Reach = 30, CoreShare = 0.6;
    static readonly Spot Middle = new(Side / 2, Side / 2);
    static readonly string[] Homes = ["house", "shop", "townhouse", "cottage", "villa", "insula", "domus", "taberna", "longhouse", "roundhouse", "flats"];

    static BuiltThing Road(params Spot[] points) => new() { Kind = BuiltKinds.Road, Sheet = "s", Parts = { BuiltSite.Line("road", points) } };

    static BuiltSite Site(int manner)
    {
        var grid = ReliefGrid.Flat(Side, Side);
        Array.Fill(grid.Kind, GroundKinds.Grass);
        BuiltThing[] roads = [Road(new(0, 62), new(50, 68), new(90, 74), new(140, 70)), Road(new(64, 0), new(70, 60), new(76, 140))];
        return new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = grid, HeightUnit = 1, Others = roads, Manner = manner };
    }

    static BuiltThing Town(BuiltSite site, int seed, double houses) =>
        Settlements.Lay(site, "s", Middle, Reach, seed, houses, 0, Plans.Value(Plans.Offered(site.Manner)[0]), false, null, new Settlements.Shape(0.5, 0.5, null));

    static List<Spot> Points(BuiltPart part) => BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();

    static double Area(List<Spot> ring) => Math.Abs(ring.Select((p, i) => p.X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * p.Y).Sum()) / 2;

    static double CoreCover(BuiltThing town)
    {
        double core = Reach * CoreShare, built = town.Parts.Where(p => p.Kind == PartKinds.Block && p.Class != BuiltThings.Quarter).Select(Points)
            .Where(ring => ring.Count >= 3 && (Traces.Middle(ring) - Middle).Length <= core).Sum(Area);
        return built / (Math.PI * core * core);
    }

    [Theory]
    [InlineData("gothic", 0.40)]
    [InlineData("roman", 0.48)]
    [InlineData("ottoman", 0.32)]
    public void A_packed_town_builds_behind_its_street_fronts_and_into_narrow_blocks(string culture, double least)
    {
        var site = Site(Manners.Of(culture));
        double cover = new[] { 1, 2 }.Average(seed => CoreCover(Town(site, seed, 1)));
        Assert.True(cover >= least, $"{culture}: {cover:0.00} of the core built at full Houses, at least {least:0.00} wanted");
    }

    [Fact]
    public void A_town_below_packed_lays_no_houses_behind_its_fronts_and_a_packed_one_does()
    {
        var site = Site(Manners.Gothic);
        double Behind(BuiltThing town)
        {
            var streets = town.Parts.Concat(site.Others.SelectMany(o => o.Parts)).Where(p => p.Kind == PartKinds.Line && p.Class is "street" or "lane" or "road").Select(Points).ToList();
            var homes = town.Parts.Where(p => p.Kind == PartKinds.Block && Homes.Contains(p.Class)).Select(Points).ToList();
            return homes.Count(ring => streets.Min(line => line.Zip(line.Skip(1)).Min(leg => Traces.Middle(ring).FromSegment(leg.First, leg.Second))) > 2.2) / (double)homes.Count;
        }
        double loose = Behind(Town(site, 2, 0.7)), packed = Behind(Town(site, 2, 1));
        Assert.True(loose < 0.01 && packed > 0.03, $"homes behind the fronts: {loose:0.000} at 0.7 Houses, {packed:0.000} at full");
    }

    [Theory]
    [InlineData("gothic")]
    [InlineData("persian")]
    [InlineData("chinese")]
    [InlineData("continental")]
    public void No_house_of_a_packed_town_stands_on_its_streets(string culture)
    {
        var site = Site(Manners.Of(culture));
        var town = Town(site, 1, 1);
        double lane = site.Ways.LaneM / MetresToTheUnit, street = site.Ways.StreetM / MetresToTheUnit, slack = 0.05;
        var streets = town.Parts.Where(p => p.Kind == PartKinds.Line && p.Class is "street" or "lane").Select(p => (Line: Points(p), Half: p.Class == "lane" ? lane : street)).ToList();
        foreach (var home in town.Parts.Where(p => p.Kind == PartKinds.Block && Homes.Contains(p.Class)).Select(Points))
            foreach (var (line, half) in streets)
                for (int i = 0; i + 1 < line.Count; i++)
                    Assert.True(Traces.Middle(home).FromSegment(line[i], line[i + 1]) > half - slack, $"{culture}: a home stands on a street at {Traces.Middle(home)}");
    }
}
