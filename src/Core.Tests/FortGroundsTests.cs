using KTable.Core.Model;

namespace KTable.Core.Tests;

public class FortGroundsTests
{
    const double Side = 60, PerMetre = 0.02;
    const int GridSide = 121;

    static ReliefGrid Rolling()
    {
        var grid = new ReliefGrid(GridSide, GridSide);
        for (int i = 0; i < grid.H.Length; i++) grid.H[i] = (float)(0.004 + 0.003 * Math.Sin(i % GridSide * 0.11) * Math.Cos(i / GridSide * 0.07));
        return grid;
    }

    static BuiltSite Site(ReliefGrid grid) => new() { Width = Side, Height = Side, UnitsPerMetre = PerMetre, Grid = grid, HeightUnit = Side, Manner = Manners.Continental };

    static Earthworks.Laid Laid(ReliefGrid grid, IReadOnlyList<BuiltThing> things, FortGrounds? kept, bool everyCell = false) =>
        Earthworks.Lay(grid, things, Side, Side, PerMetre, Side, everyCell, kept)!;

    static void Same(Earthworks.Laid expected, Earthworks.Laid got)
    {
        Assert.True(expected.Raised.AsSpan().SequenceEqual(got.Raised), "the raised ground is the same");
        Assert.True(expected.Cut.AsSpan().SequenceEqual(got.Cut), "the cut ground is the same");
    }

    [Fact]
    public void Ground_made_finer_under_a_fort_keeps_every_painted_edge_cell_for_cell_as_the_sheet_holds_it()
    {
        var grid = Rolling();
        for (int i = 0; i < grid.Kind.Length; i++) grid.Kind[i] = i % GridSide > i / GridSide ? GroundKinds.Wood : GroundKinds.Grass;
        var fort = Forts.Lay(Site(grid), "s", new Spot(14, 44), 3.5, 2, 5, 1, 0);
        var laid = Laid(grid, [fort], null);
        Assert.True(laid.Times >= DrawnEdge.FromTimes, $"the fort's ground is {laid.Times} times finer");
        Earthworks.Dug? dug = null;
        var shaped = Earthworks.Shaped(grid, laid, ref dug, false, Side, PerMetre, Side);
        Assert.Equal((GridSide - 1) * laid.Times + 1, shaped.Cols);
        int moved = 0;
        for (int y = 0; y < shaped.Rows; y++)
            for (int x = 0; x < shaped.Cols; x++)
            {
                int nearest = Math.Min(GridSide - 1, (y + laid.Times / 2) / laid.Times) * GridSide + Math.Min(GridSide - 1, (x + laid.Times / 2) / laid.Times);
                if (shaped.Kind[y * shaped.Cols + x] != grid.Kind[nearest]) moved++;
            }
        Assert.Equal(0, moved);
        Earthworks.Redone(grid, laid, dug!, shaped, new CellBox(10, 10, 60, 60));
        Assert.True(shaped.Kind.AsSpan().SequenceEqual(grid.Finer(laid.Times).Kind), "ground redone under the fort is painted as before");
    }

    [Fact]
    public void A_fort_s_ground_is_shaped_once_and_laid_again_as_it_was_while_nothing_under_it_changes()
    {
        var grid = Rolling();
        var site = Site(grid);
        var fort = Forts.Lay(site, "s", new Spot(14, 44), 3.5, 2, 5, 1, 0);
        var town = Settlements.Lay(site, "s", new Spot(38, 24), 8, 11, 0.6, 1, 0);
        var village = Settlements.Lay(site, "s", new Spot(52, 52), 2, 3, 0.5, 0, 0);
        int forts = new[] { fort, town }.SelectMany(t => Forts.Bodies(t, PerMetre)).Count();
        Assert.True(forts >= 2);
        var kept = new FortGrounds();

        var first = Laid(grid, [fort, town], kept);
        Assert.Equal((0L, forts), (kept.Recalled, kept.Count));
        Same(Laid(grid, [fort, town], null, everyCell: true), first);

        Same(first, Laid(grid, [fort, town], kept));
        Assert.Equal(forts, kept.Recalled);

        var withVillage = Laid(grid, [fort, town, village], kept);
        Assert.Equal(2 * forts, kept.Recalled);
        Same(Laid(grid, [fort, town, village], null, everyCell: true), withVillage);
    }

    [Fact]
    public void A_fort_s_ground_is_shaped_afresh_when_the_land_or_a_work_under_it_changes()
    {
        var grid = Rolling();
        var site = Site(grid);
        var fort = Forts.Lay(site, "s", new Spot(30, 30), 6, 2, 5, 1, 0);
        var body = Forts.Bodies(fort, PerMetre).First();
        var kept = new FortGrounds();
        Laid(grid, [fort], kept);

        var lifted = Rolling();
        int under = (int)(body.Middle.Y / Side * (GridSide - 1)) * GridSide + (int)(body.Middle.X / Side * (GridSide - 1));
        lifted.H[under] += 0.002f;
        Same(Laid(lifted, [fort], null, everyCell: true), Laid(lifted, [fort], kept));

        var causeway = new BuiltThing { Kind = BuiltKinds.Settlement, Sheet = "s" };
        causeway.Parts.Add(BuiltSite.Line("causeway", [body.Middle - new Spot(body.Girth, 0), body.Middle + new Spot(body.Girth, 0)]));
        Same(Laid(grid, [causeway, fort], null, everyCell: true), Laid(grid, [causeway, fort], kept));

        long before = kept.Recalled;
        Same(Laid(grid, [fort], null, everyCell: true), Laid(grid, [fort], kept));
        Assert.Equal(before + 1, kept.Recalled);
    }

    [Fact]
    public void Only_as_much_fort_ground_is_kept_as_the_limit_allows_the_oldest_going_first()
    {
        var grid = Rolling();
        var site = Site(grid);
        var forts = new[] { new Spot(14, 14), new Spot(44, 14), new Spot(30, 44) }.Select(at => Forts.Lay(site, "s", at, 3, 2, 5, 1, 0)).ToList();
        var roomy = new FortGrounds();
        Laid(grid, forts, roomy);
        Assert.Equal(forts.Count, roomy.Count);

        var tight = new FortGrounds(mostCells: 1);
        var laid = Laid(grid, forts, tight);
        Assert.Equal(0, tight.Count);
        Same(Laid(grid, forts, null, everyCell: true), laid);
    }

    [Fact]
    public void Laying_only_what_is_kept_says_when_a_fort_still_needs_shaping_and_lays_the_same_once_it_is_kept()
    {
        var grid = Rolling();
        var site = Site(grid);
        var fort = Forts.Lay(site, "s", new Spot(14, 44), 3.5, 2, 5, 1, 0);
        var second = Forts.Lay(site, "s", new Spot(44, 14), 3, 2, 5, 1, 0);
        var village = Settlements.Lay(site, "s", new Spot(52, 52), 2, 3, 0.5, 0, 0);
        var kept = new FortGrounds();
        Earthworks.Laid? Kept(params BuiltThing[] things) => Earthworks.Lay(grid, things, Side, Side, PerMetre, Side, kept: kept, keptOnly: true);

        Assert.Same(Earthworks.Laid.Unkept, Kept(fort));
        Assert.Equal(0, kept.Count);
        Same(Laid(grid, [village], null, everyCell: true), Kept(village)!);

        var shaped = Laid(grid, [fort], kept);
        Same(shaped, Kept(fort)!);
        Same(Laid(grid, [fort, village], null, everyCell: true), Kept(fort, village)!);
        Assert.Same(Earthworks.Laid.Unkept, Kept(fort, second));
        int before = kept.Count;
        Assert.Same(Earthworks.Laid.Unkept, Kept(second, fort));
        Assert.Equal(before, kept.Count);
    }
}
