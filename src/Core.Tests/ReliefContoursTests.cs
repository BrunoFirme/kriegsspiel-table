using KTable.Core.Model;

namespace KTable.Core.Tests;

public class ReliefContoursTests
{
    const int Side = 129;

    static double Uv(double cell) => cell / (Side - 1);

    static ContourLine Ring(double radiusCells, double height)
    {
        var points = Enumerable.Range(0, 49).Select(i => (Uv(64 + Math.Cos(i * Math.Tau / 48) * radiusCells), Uv(64 + Math.Sin(i * Math.Tau / 48) * radiusCells))).ToList();
        return new ContourLine(points, height);
    }

    static float At(ReliefGrid g, int x, int y) => g.H[y * Side + x];

    static double Sampled(ReliefGrid g, double x, double y)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        return At(g, x0, y0) * (1 - fx) * (1 - fy) + At(g, x0 + 1, y0) * fx * (1 - fy) + At(g, x0, y0 + 1) * (1 - fx) * fy + At(g, x0 + 1, y0 + 1) * fx * fy;
    }

    [Fact]
    public void Outside_one_ring_the_ground_falls_away_alike_toward_a_side_and_toward_a_corner()
    {
        var g = new ReliefGrid(Side, Side);
        ReliefContours.Raise(g, [Ring(16, 0.02)]);
        foreach (double d in new[] { 2.0, 4.0, 6.0 })
        {
            double r = 16 + d, side = Sampled(g, 64 + r, 64), corner = Sampled(g, 64 + r / Math.Sqrt(2), 64 + r / Math.Sqrt(2));
            Assert.True(Math.Abs(side - corner) <= 0.15 * Math.Max(side, corner), $"{d} cells out: {side:0.0000} toward the side, {corner:0.0000} toward the corner");
        }
    }

    [Fact]
    public void Between_two_open_contours_drawn_far_apart_the_ground_climbs_from_one_to_the_other()
    {
        var g = new ReliefGrid(Side, Side);
        ContourLine Across(double y, double height) => new([(Uv(20), Uv(y)), (Uv(60), Uv(y)), (Uv(100), Uv(y))], height);
        ReliefContours.Raise(g, [Across(40, 0.01), Across(90, 0.03)]);
        Assert.InRange(At(g, 60, 65), 0.015f, 0.025f);
        Assert.InRange(At(g, 60, 52), 0.011f, At(g, 60, 65));
    }

    [Fact]
    public void The_ground_passes_through_each_contour_and_grades_between_them()
    {
        var g = new ReliefGrid(Side, Side);
        var box = ReliefContours.Raise(g, [Ring(36, 0.01), Ring(24, 0.02), Ring(12, 0.03)]);
        Assert.False(box.Empty);
        Assert.Equal(0.01f, At(g, 64 + 36, 64), 5);
        Assert.Equal(0.02f, At(g, 64, 64 - 24), 5);
        Assert.Equal(0.03f, At(g, 64 - 12, 64), 5);
        Assert.InRange(At(g, 64 + 30, 64), 0.012f, 0.018f);
        Assert.InRange(At(g, 64 + 18, 64), 0.022f, 0.028f);
        Assert.InRange(At(g, 64, 64), 0.0295f, 0.0305f);
    }

    [Fact]
    public void Outside_the_lines_the_ground_runs_out_to_what_was_there_and_far_ground_is_left_alone()
    {
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.H, 0.004f);
        var box = ReliefContours.Raise(g, [Ring(20, 0.02), Ring(10, 0.03)]);
        Assert.Equal(0.004f, At(g, box.X0, 64), 6);
        Assert.InRange(At(g, 64 + 25, 64), 0.005f, 0.02f);
        Assert.Equal(0.004f, At(g, 2, 2), 6);
        Assert.True(box.X0 > 2 && box.X1 < Side - 3, "the change keeps to the lines and a margin round them");
    }

    [Fact]
    public void An_open_line_holds_its_height_along_itself()
    {
        var g = new ReliefGrid(Side, Side);
        ReliefContours.Raise(g, [new ContourLine([(Uv(30), Uv(60)), (Uv(90), Uv(60))], 0.02), new ContourLine([(Uv(30), Uv(80)), (Uv(90), Uv(80))], 0.01)]);
        Assert.Equal(0.02f, At(g, 60, 60), 5);
        Assert.Equal(0.01f, At(g, 60, 80), 5);
        Assert.InRange(At(g, 60, 70), 0.012f, 0.018f);
    }

    [Fact]
    public void No_lines_change_nothing() => Assert.True(ReliefContours.Raise(new ReliefGrid(Side, Side), []).Empty);
}
