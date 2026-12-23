using KTable.Core.Model;

namespace KTable.Core.Tests;

public class GroundLinesTests
{
    const int Side = 81;
    const double Middle = 40, StraightWithin = 0.07, ThinWithin = 0.15, WidthWithin = 0.12, MeasuredWithin = 0.04;

    static ReliefGrid Meadow()
    {
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        return g;
    }

    static (double, double) Uv(ReliefGrid g, double x, double y) => (x / (g.Cols - 1), y / (g.Rows - 1));

    static byte Drawn(ReliefGrid g, double x, double y)
    {
        var score = new double[GroundKinds.All.Count];
        int bx = (int)Math.Floor(x), by = (int)Math.Floor(y);
        for (int j = by - 1; j <= by + 2; j++)
            for (int i = bx - 1; i <= bx + 2; i++)
            {
                int at = Math.Clamp(j, 0, g.Rows - 1) * g.Cols + Math.Clamp(i, 0, g.Cols - 1);
                score[g.Kind[at]] += DrawnEdge.Share(x - i) * DrawnEdge.Share(y - j) * GroundHold.Share(g.Hold[at]);
            }
        return (byte)Array.IndexOf(score, score.Max());
    }

    static (double Wiggle, double Least, double Most) Measured(ReliefGrid g, double degrees, byte kind, double cx, double cy, double along, double across)
    {
        const double Step = 0.02;
        double cos = Math.Cos(degrees * Math.PI / 180), sin = Math.Sin(degrees * Math.PI / 180);
        double low = double.MaxValue, high = double.MinValue, least = double.MaxValue, most = 0;
        for (double a = -along; a <= along; a += 0.23)
        {
            double Edge(int side)
            {
                double off = 0;
                while (off < across && Drawn(g, cx + a * cos - side * off * sin, cy + a * sin + side * off * cos) == kind) off += Step;
                return off;
            }
            double right = Edge(1), left = Edge(-1);
            (low, high) = (Math.Min(low, right), Math.Max(high, right));
            (least, most) = (Math.Min(least, right + left), Math.Max(most, right + left));
        }
        return (high - low, least, most);
    }

    public static TheoryData<double, double> Slants()
    {
        var data = new TheoryData<double, double>();
        foreach (double degrees in new[] { 0, 9, 22.5, 33.7, 45, 57, 81, 128 })
            foreach (double half in new[] { 0.75, 1, 4 }) data.Add(degrees, half);
        return data;
    }

    static Brush Paint(byte kind) => new(BrushMode.Paint, 0, 1, kind, Salt: 5);

    static (double, double)[] Line(ReliefGrid g, double degrees, double reach, int pieces, double off = 0.31)
    {
        double cos = Math.Cos(degrees * Math.PI / 180), sin = Math.Sin(degrees * Math.PI / 180);
        return Enumerable.Range(0, pieces + 1).Select(i => reach * (2.0 * i / pieces - 1)).Select(a => Uv(g, Middle + off + a * cos, Middle + a * sin)).ToArray();
    }

    static void Straight(ReliefGrid g, double degrees, double half, byte kind = GroundKinds.Water, double off = 0.31)
    {
        var (wiggle, least, most) = Measured(g, degrees, kind, Middle + off, Middle, 20, half + 3);
        Assert.True(wiggle <= (half < 1 ? ThinWithin : StraightWithin), $"the edge of a line at {degrees}° leaves its course by {wiggle:0.00} of a cell, {least:0.00} to {most:0.00} wide");
        double within = half < 1 ? ThinWithin : WidthWithin;
        Assert.InRange(least, 2 * half - within, 2 * half + within);
        Assert.InRange(most, 2 * half - within, 2 * half + within);
    }

    [Theory]
    [MemberData(nameof(Slants))]
    public void A_line_is_drawn_straight_and_as_wide_as_asked_at_any_slant(double degrees, double half)
    {
        var g = Meadow();
        ReliefBrush.Band(g, Line(g, degrees, 30, 1), half, Paint(GroundKinds.Water));
        Straight(g, degrees, half);
    }

    [Theory]
    [MemberData(nameof(Slants))]
    public void A_brush_dragged_in_short_steps_paints_as_straight_as_one_line(double degrees, double half)
    {
        var g = Meadow();
        var line = Line(g, degrees, 30, 97);
        for (int i = 1; i < line.Length; i++) ReliefBrush.Stroke(g, [line[i - 1], line[i]], half / ReliefBrush.HalfPainted(1), Paint(GroundKinds.Wood));
        Straight(g, degrees, half, GroundKinds.Wood);
    }

    [Theory]
    [InlineData(BrushTip.Square)]
    [InlineData(BrushTip.Diamond)]
    public void A_square_or_a_diamond_brush_dragged_on_a_slant_leaves_straight_edges(BrushTip tip)
    {
        var g = Meadow();
        ReliefBrush.Stroke(g, Line(g, 33.7, 30, 40), 4, Paint(GroundKinds.Water) with { Tip = tip });
        Assert.True(Measured(g, 33.7, GroundKinds.Water, Middle + 0.31, Middle, 18, 8).Wiggle <= StraightWithin);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(33.7)]
    [InlineData(45)]
    [InlineData(70)]
    public void A_slanting_shape_has_straight_sides(double degrees)
    {
        const double Half = 5;
        var g = Meadow();
        double cos = Math.Cos(degrees * Math.PI / 180), sin = Math.Sin(degrees * Math.PI / 180);
        (double, double) At(double a, double b) => Uv(g, Middle + 0.31 + a * cos - b * sin, Middle + a * sin + b * cos);
        ReliefBrush.Shape(g, [At(-28, -Half), At(28, -Half), At(28, Half), At(-28, Half)], Paint(GroundKinds.Field));
        Straight(g, degrees, Half, GroundKinds.Field);
    }

    [Fact]
    public void Rubbing_out_leaves_a_straight_edge_too()
    {
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Wood);
        ReliefBrush.Stroke(g, Line(g, 57, 30, 60), 5, Paint(GroundKinds.None));
        Straight(g, 57, ReliefBrush.HalfPainted(5), GroundKinds.None);
    }

    [Fact]
    public void A_line_on_a_layer_of_its_own_is_as_straight_as_one_on_the_ground_and_stays_so_when_the_layer_is_hidden_and_shown()
    {
        const string Rivers = "g-rivers";
        string[] order = [Rivers, GroundLayerDef.BaseId];
        var g = Meadow();
        g.Aim(Rivers, order);
        ReliefBrush.Band(g, Line(g, 33.7, 30, 1), 1.5, Paint(GroundKinds.Water));
        g.Settle(order, Rivers);
        Straight(g, 33.7, 1.5);
        var hidden = g.Copy();
        hidden.Compose([GroundLayerDef.BaseId]);
        Assert.All(hidden.Kind, k => Assert.Equal(GroundKinds.Grass, k));
        Assert.All(hidden.Hold, h => Assert.Equal(GroundHold.Whole, h));
        hidden.Compose(order);
        Straight(hidden, 33.7, 1.5);
    }

    [Fact]
    public void Paint_laid_on_layered_ground_without_choosing_a_layer_keeps_its_straight_edge()
    {
        string[] order = ["g-woods", GroundLayerDef.BaseId];
        var g = Meadow();
        g.Layered();
        ReliefBrush.Band(g, Line(g, 22.5, 30, 1), 1.5, Paint(GroundKinds.Water));
        g.Settle(order, GroundLayerDef.BaseId);
        Straight(g, 22.5, 1.5);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void A_straight_edge_stays_straight_and_in_place_when_the_ground_is_made_finer(int times)
    {
        const double Half = 2;
        var g = Meadow();
        ReliefBrush.Band(g, Line(g, 33.7, 30, 1), Half, Paint(GroundKinds.Water));
        var fine = g.Finer(times);
        var (wiggle, least, most) = Measured(fine, 33.7, GroundKinds.Water, (Middle + 0.31) * times, Middle * times, 20 * times, (Half + 3) * times);
        Assert.True(wiggle <= StraightWithin * times, $"the edge leaves its course by {wiggle:0.00} of a finer cell");
        Assert.InRange(least, (2 * Half - WidthWithin) * times, (2 * Half + WidthWithin) * times);
        Assert.InRange(most, (2 * Half - WidthWithin) * times, (2 * Half + WidthWithin) * times);
    }

    [Fact]
    public void Straight_edges_are_saved_and_read_back_and_ground_saved_without_them_reads_as_it_did()
    {
        var root = Directory.CreateTempSubdirectory("ktable-lines-").FullName;
        try
        {
            string[] order = ["g-rivers", GroundLayerDef.BaseId];
            var g = Meadow();
            var (plain, _) = ReliefFiles.Save(root, g);
            var before = ReliefFiles.LoadIndex(Path.Combine(root, ReliefFiles.HeaderRel(plain)));
            Assert.Null(before.Holds);
            Assert.DoesNotContain("holds", File.ReadAllText(Path.Combine(root, ReliefFiles.HeaderRel(plain))), StringComparison.OrdinalIgnoreCase);
            Assert.All(ReliefFiles.Load(before, rel => Path.Combine(root, rel)).Hold, h => Assert.Equal(GroundHold.Whole, h));
            g.Aim(order[0], order);
            ReliefBrush.Band(g, Line(g, 33.7, 30, 1), 1.5, Paint(GroundKinds.Water));
            g.Settle(order, order[0]);
            var (sha, _) = ReliefFiles.Save(root, g);
            var index = ReliefFiles.LoadIndex(Path.Combine(root, ReliefFiles.HeaderRel(sha)));
            Assert.All(ReliefFiles.Files(sha, index), rel => Assert.True(File.Exists(Path.Combine(root, rel))));
            var back = ReliefFiles.Load(index, rel => Path.Combine(root, rel));
            Assert.True(back.Hold.AsSpan().SequenceEqual(g.Hold));
            Assert.True(back.Cells(order[0]).Hold.AsSpan().SequenceEqual(g.Cells(order[0]).Hold));
            index.Holds!.RemoveAt(0);
            File.WriteAllBytes(Path.Combine(root, ReliefFiles.HeaderRel(plain)), Json.SerializeBytes(index));
            Assert.Throws<InvalidDataException>(() => ReliefFiles.LoadIndex(Path.Combine(root, ReliefFiles.HeaderRel(plain))));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Sparse_paint_is_scattered_as_before_and_measures_no_edge()
    {
        var g = Meadow();
        ReliefBrush.Stroke(g, Line(g, 33.7, 30, 1), 6, Paint(GroundKinds.Wood) with { Density = 0.4 });
        Assert.Contains(GroundKinds.Wood, g.Kind);
        Assert.All(g.Hold, h => Assert.Equal(GroundHold.Whole, h));
    }

    [Fact]
    public void Filling_a_painted_strip_keeps_the_edge_it_was_painted_with()
    {
        var g = Meadow();
        ReliefBrush.Band(g, Line(g, 33.7, 30, 1), 3, Paint(GroundKinds.Water));
        var (u, v) = Uv(g, Middle, Middle);
        ReliefBrush.Fill(g, u, v, Paint(GroundKinds.Sand));
        Straight(g, 33.7, 3, GroundKinds.Sand);
    }

    [Fact]
    public void A_fill_kept_to_one_side_of_a_slant_ends_on_a_straight_edge()
    {
        const double Degrees = 33.7;
        var g = Meadow();
        double cos = Math.Cos(Degrees * Math.PI / 180), sin = Math.Sin(Degrees * Math.PI / 180);
        double Off(double u, double v) => -(u * (Side - 1) - Middle) * sin + (v * (Side - 1) - Middle) * cos;
        ReliefBrush.Fill(g, 0.5, 0.5, Paint(GroundKinds.Sand), (u, v) => Math.Abs(Off(u, v)) < 6);
        Assert.True(Measured(g, Degrees, GroundKinds.Sand, Middle, Middle, 20, 9).Wiggle <= StraightWithin);
    }

    [Fact]
    public void The_distance_to_a_slanting_edge_is_measured_from_the_edge_and_not_from_the_cells()
    {
        var g = Meadow();
        ReliefBrush.Band(g, Line(g, 45, 30, 1, 0), 6, Paint(GroundKinds.Water));
        var fields = GroundEdges.Derive(g.Cols, g.Rows, g.Kind, g.Hold);
        for (int y = 30; y <= 50; y++)
            for (int x = 30; x <= 50; x++)
            {
                double off = Math.Abs(6 - Math.Abs(x - y) / Math.Sqrt(2)), measured = fields[(y * Side + x) * GroundEdges.Channels] / (double)GroundEdges.StepsPerCell;
                if (off < 1) Assert.InRange(measured, off - MeasuredWithin, off + MeasuredWithin);
            }
    }
}
