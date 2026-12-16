using KTable.Core.Model;
using Xunit;

namespace KTable.Core.Tests;

public class SheetStackTests
{
    static SheetDef Sheet(string id, int z, double x = 0, double side = 10, double turn = 0) =>
        new() { Id = id, Z = z, Pos = new Vec2(x, 0), Size = new Size2(side, side), RotDeg = turn };

    static string Ids(IEnumerable<SheetDef> sheets) => string.Join(" ", sheets.Select(s => s.Id));

    [Fact]
    public void The_stack_reads_top_first_and_of_two_with_one_order_the_earlier_lies_on_top_as_its_relief_does()
    {
        var sheets = new[] { Sheet("a", 1), Sheet("b", 3), Sheet("c", 1), Sheet("d", 0) };
        Assert.Equal("b a c d", Ids(SheetStack.TopDown(sheets)));
        Assert.Equal(4, SheetStack.Above(sheets));
        Assert.Equal(0, SheetStack.Above(Array.Empty<SheetDef>()));
    }

    [Fact]
    public void A_sheet_moved_in_the_stack_gives_every_sheet_an_order_of_its_own()
    {
        var sheets = new List<SheetDef> { Sheet("a", 1), Sheet("b", 3), Sheet("c", 1), Sheet("d", 0) };
        foreach (var (sheet, z) in SheetStack.Placed(sheets, "d", 0)) sheet.Z = z;
        Assert.Equal("d b a c", Ids(SheetStack.TopDown(sheets)));
        Assert.Equal(new[] { 0, 1, 2, 3 }, sheets.Select(s => s.Z).OrderBy(z => z));
        foreach (var (sheet, z) in SheetStack.Placed(sheets, "b", 99)) sheet.Z = z;
        Assert.Equal("d a c b", Ids(SheetStack.TopDown(sheets)));
        Assert.Empty(SheetStack.Placed(sheets, "b", 3));
        Assert.Empty(SheetStack.Placed(sheets, "nope", 0));
    }

    [Fact]
    public void Only_a_sheet_lying_over_another_is_raised_and_one_over_two_stands_above_both()
    {
        var sheets = new[] { Sheet("west", 0, x: 0), Sheet("east", 1, x: 10), Sheet("far", 2, x: 40), Sheet("inset", 5, x: 5, side: 4), Sheet("label", 9, x: 5, side: 1) };
        var levels = SheetStack.Levels(sheets);
        Assert.Equal((0, 0, 0), (levels["west"], levels["east"], levels["far"]));
        Assert.Equal(1, levels["inset"]);
        Assert.Equal(2, levels["label"]);
    }

    [Fact]
    public void A_turned_sheet_is_taken_by_the_room_it_fills()
    {
        var sheets = new[] { Sheet("base", 0, x: 0, side: 10), Sheet("turned", 1, x: 11.5, side: 10, turn: 45) };
        Assert.Equal(1, SheetStack.Levels(sheets)["turned"]);
        sheets[1].RotDeg = 0;
        Assert.Equal(0, SheetStack.Levels(sheets)["turned"]);
    }

    [Fact]
    public void Sheets_laid_edge_to_edge_a_hair_off_square_lie_side_by_side_and_an_inset_on_them_is_raised()
    {
        var turns = new[] { 179.966, 0.006, 180, 0.02, 180, 179.999, 359.995, 180, 0.034 };
        var sheets = new List<SheetDef>();
        for (int i = 0; i < 9; i++)
            sheets.Add(new() { Id = $"s{i}", Z = i, Pos = new Vec2(i % 3 * 58.6667, i / 3 * 44.0), Size = new Size2(58.6667, 44), RotDeg = turns[i] });
        sheets.Add(new() { Id = "inset", Z = 9, Pos = new Vec2(58.6667, 44), Size = new Size2(10, 10), RotDeg = 0.03 });
        var levels = SheetStack.Levels(sheets);
        Assert.All(sheets.Take(9), s => Assert.Equal(0, levels[s.Id]));
        Assert.Equal(1, levels["inset"]);
        var slivers = SheetStack.Slivers(sheets);
        Assert.Contains(slivers["s0"], s => s.Id == "s1");
        Assert.DoesNotContain(slivers["s1"], s => s.Id == "s0");
        Assert.DoesNotContain(slivers["s2"], s => s.Id == "s4");
        Assert.DoesNotContain(slivers["s4"], s => s.Id == "inset");
    }

    const double Touching = 1e-3, Sliver = 0.002;

    readonly record struct Slab(double X, double Z, double HalfW, double HalfH, double Cos, double Sin)
    {
        public static Slab Of(SheetDef s)
        {
            double turn = s.RotDeg * Math.PI / 180;
            return new Slab(s.Pos.X, s.Pos.Z, s.Size.W / 2, s.Size.H / 2, Math.Cos(turn), Math.Sin(turn));
        }

        (double Low, double High) Along(double ax, double az)
        {
            double mid = X * ax + Z * az, reach = HalfW * Math.Abs(Cos * ax + Sin * az) + HalfH * Math.Abs(-Sin * ax + Cos * az);
            return (mid - reach, mid + reach);
        }

        public bool Overlaps(Slab o) => Over(o, Math.Max(Touching, Sliver * 2 * Math.Min(Math.Min(HalfW, HalfH), Math.Min(o.HalfW, o.HalfH))));

        public bool Meets(Slab o) => Over(o, Touching);

        bool Over(Slab o, double least)
        {
            foreach (var (ax, az) in new[] { (Cos, Sin), (-Sin, Cos), (o.Cos, o.Sin), (-o.Sin, o.Cos) })
            {
                var (mine, theirs) = (Along(ax, az), o.Along(ax, az));
                if (Math.Min(mine.High, theirs.High) - Math.Max(mine.Low, theirs.Low) <= least) return false;
            }
            return true;
        }
    }

    static Dictionary<string, int> EveryPairLevels(IReadOnlyList<SheetDef> sheets)
    {
        var levels = new Dictionary<string, int>();
        var under = new List<(string Id, Slab Slab)>();
        foreach (var s in SheetStack.TopDown(sheets).AsEnumerable().Reverse())
        {
            var slab = Slab.Of(s);
            levels[s.Id] = under.Where(u => u.Slab.Overlaps(slab)).Select(u => levels[u.Id] + 1).DefaultIfEmpty(0).Max();
            under.Add((s.Id, slab));
        }
        return levels;
    }

    static Dictionary<string, List<SheetDef>> EveryPairSlivers(IReadOnlyList<SheetDef> sheets)
    {
        var stack = SheetStack.TopDown(sheets);
        var over = stack.ToDictionary(s => s.Id, _ => new List<SheetDef>());
        for (int i = 0; i < stack.Count; i++)
            for (int j = i + 1; j < stack.Count; j++)
                if (Slab.Of(stack[i]).Meets(Slab.Of(stack[j])) && !Slab.Of(stack[i]).Overlaps(Slab.Of(stack[j]))) over[stack[j].Id].Add(stack[i]);
        return over;
    }

    static List<SheetDef> Layout(Random rng)
    {
        int count = rng.Next(1, 70), across = rng.Next(1, 9);
        double wide = 10 + rng.Next(50), deep = 10 + rng.Next(40);
        var sheets = new List<SheetDef>();
        for (int i = 0; i < count; i++)
        {
            int kind = rng.Next(10);
            var cell = new Vec2(i % across * wide, i / across * deep);
            double turn = rng.Next(4) * 90 + (rng.Next(3) == 0 ? (rng.NextDouble() - 0.5) * 0.08 : 0);
            var loose = new Size2(1 + rng.NextDouble() * wide, 1 + rng.NextDouble() * deep);
            var huge = new Size2(wide * across * rng.Next(1, 4), deep * rng.Next(1, 30));
            var sheet = kind switch
            {
                < 6 => new SheetDef { Pos = cell, Size = new Size2(wide, deep), RotDeg = turn },
                6 => new SheetDef { Pos = cell + new Vec2(rng.NextDouble() * wide, rng.NextDouble() * deep), Size = loose, RotDeg = rng.NextDouble() * 360 },
                7 => new SheetDef { Pos = cell + new Vec2(wide / 2, deep / 2), Size = new Size2(wide / 4, deep / 4), RotDeg = turn },
                8 => new SheetDef { Pos = cell + new Vec2(wide * (1 + 1e-4 * rng.Next(-30, 30)), 0), Size = new Size2(wide, deep), RotDeg = turn },
                _ => new SheetDef { Pos = new Vec2(rng.Next(-2, 3) * wide * across, rng.Next(-2, 3) * deep), Size = huge, RotDeg = rng.NextDouble() * 360 },
            };
            if (rng.Next(90) == 0) sheet.Pos = new Vec2(rng.Next(2) == 0 ? double.NaN : double.PositiveInfinity, sheet.Pos.Z);
            if (rng.Next(120) == 0) sheet.Size = new Size2(double.PositiveInfinity, sheet.Size.H);
            sheet.Id = "s" + i;
            sheet.Z = rng.Next(3) == 0 ? rng.Next(4) : i;
            sheets.Add(sheet);
        }
        return sheets;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Sheets_stack_and_meet_as_they_would_with_every_pair_of_them_tried(int seed)
    {
        var rng = new Random(seed);
        int raised = 0, met = 0;
        for (int round = 0; round < 150; round++)
        {
            var sheets = Layout(rng);
            var levels = SheetStack.Levels(sheets);
            var slivers = SheetStack.Slivers(sheets);
            Assert.Equal(EveryPairLevels(sheets), levels);
            var expected = EveryPairSlivers(sheets);
            Assert.Equal(expected.Keys.OrderBy(k => k), slivers.Keys.OrderBy(k => k));
            foreach (var (id, over) in expected) Assert.Equal(Ids(over), Ids(slivers[id]));
            raised += levels.Values.Count(l => l > 0);
            met += slivers.Values.Sum(over => over.Count);
        }
        Assert.True(raised > 500 && met > 200, $"the layouts raised {raised} sheets and met at {met} edges, too few to tell the two ways apart");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public void Twenty_thousand_sheets_laid_edge_to_edge_are_stacked_in_a_moment()
    {
        const int Across = 200, Down = 100;
        static SheetDef At(int i) => new() { Id = "s" + i, Z = i, Pos = new Vec2(i % Across * 70, i / Across * 70), Size = new Size2(70, 70), RotDeg = 180 };
        var sheets = Enumerable.Range(0, Across * Down).Select(At).ToList();
        sheets.Add(new SheetDef { Id = "inset", Z = sheets.Count, Pos = new Vec2(35, 35), Size = new Size2(20, 20) });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var levels = SheetStack.Levels(sheets);
        var slivers = SheetStack.Slivers(sheets);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"stacking {sheets.Count} sheets took {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(1, levels["inset"]);
        Assert.Equal(sheets.Count - 1, levels.Values.Count(l => l == 0));
        Assert.All(slivers.Values, over => Assert.Empty(over));
    }
}
