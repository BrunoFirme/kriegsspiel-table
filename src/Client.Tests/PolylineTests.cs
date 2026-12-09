using KTable.Core.Model;

namespace KTable.Client.Tests;

public class PolylineTests
{
    [Fact]
    public void A_lazy_brush_stays_put_within_its_string_and_is_pulled_along_beyond_it()
    {
        var centre = new Vec2(0, 0);
        Assert.Equal(centre, Polyline.Lazy(centre, new Vec2(2, 1), 3));
        var pulled = Polyline.Lazy(centre, new Vec2(10, 0), 3);
        Assert.Equal(7, pulled.X, 9);
        Assert.Equal(0, pulled.Z, 9);
        var slant = Polyline.Lazy(new Vec2(1, 1), new Vec2(4, 5), 2.5);
        Assert.Equal(2.5, (new Vec2(4, 5) - slant).Length, 9);
        Assert.Equal(new Vec2(6, 6), Polyline.Lazy(new Vec2(1, 1), new Vec2(6, 6), 0));
    }

    [Fact]
    public void Rubbing_through_the_middle_of_a_line_leaves_its_two_ends_cut_at_the_rubber_s_edge()
    {
        var line = new List<Vec2> { new(-10, 0), new(10, 0) };
        Assert.True(Polyline.Rubs(line, new Vec2(0, 1), 2));
        Assert.False(Polyline.Rubs(line, new Vec2(0, 5), 2));
        var pieces = Polyline.Cut(line, new Vec2(0, 0), 2);
        Assert.Equal(2, pieces.Count);
        Assert.Equal(new Vec2(-10, 0), pieces[0][0]);
        Assert.Equal(-2, pieces[0][^1].X, 9);
        Assert.Equal(2, pieces[1][0].X, 9);
        Assert.Equal(new Vec2(10, 0), pieces[1][^1]);
        Assert.Empty(Polyline.Cut(line, new Vec2(0, 0), 20));
    }

    [Fact]
    public void A_traced_line_is_thinned_to_its_corners()
    {
        var wobbly = Enumerable.Range(0, 50).Select(i => new Vec2(i, i % 2 * 0.01)).Append(new Vec2(49, 30)).ToList();
        Assert.Equal(new[] { new Vec2(0, 0), new Vec2(49, 0.01), new Vec2(49, 30) }, Polyline.Thin(wobbly, 0.1));
        Assert.Equal(5, Polyline.ToSegment(new Vec2(3, 5), new Vec2(0, 0), new Vec2(10, 0)), 9);
        Assert.Equal(5, Polyline.ToSegment(new Vec2(-3, 4), new Vec2(0, 0), new Vec2(10, 0)), 9);
    }

    [Fact]
    public void A_pen_stroke_drops_the_points_a_hand_at_rest_sends()
    {
        var pts = new List<Vec2> { new(0, 0), new(0.01, 0), new(0.02, 0), new(1, 0), new(1.01, 0) };
        Assert.Equal(new[] { new Vec2(0, 0), new Vec2(1, 0) }, Polyline.Simplify(pts));
        Assert.Equal(2, Polyline.Simplify(new List<Vec2> { new(0, 0), new(0.001, 0) }).Count);
    }

    [Fact]
    public void Shapes_are_polylines_and_an_arrow_has_its_head_apart()
    {
        var a = new Vec2(0, 0);
        var b = new Vec2(4, 2);
        var rect = Polyline.ShapePoints("rect", a, b);
        Assert.Equal(5, rect.Count);
        Assert.Equal(rect[0], rect[^1]);
        var ellipse = Polyline.ShapePoints("ellipse", a, b);
        Assert.Equal(57, ellipse.Count);
        Assert.All(ellipse, p => Assert.Equal(1, Math.Pow((p.X - 2) / 2, 2) + Math.Pow((p.Z - 1) / 1, 2), 6));
        Assert.Equal(new[] { a, b }, Polyline.ShapePoints("arrow", a, b));
        var head = Polyline.ShapeHead("arrow", a, b, 0.1)!;
        Assert.Equal(3, head.Count);
        Assert.Equal(b, head[1]);
        Assert.Null(Polyline.ShapeHead("arrow", a, a, 0.1));
        Assert.Null(Polyline.ShapeHead("rect", a, b, 0.1));
    }

    static double Reach(List<Vec2> head) => (head[1] - new Vec2((head[0].X + head[2].X) / 2, (head[0].Z + head[2].Z) / 2)).Length;

    [Fact]
    public void An_arrowhead_is_sized_by_the_pen_and_not_by_how_far_the_arrow_runs()
    {
        var from = new Vec2(0, 0);
        double thin = Reach(Polyline.ShapeHead("arrow", from, new Vec2(10, 0), 0.1)!);
        Assert.Equal(Polyline.LeastHead, thin, 9);
        Assert.Equal(thin, Reach(Polyline.ShapeHead("arrow", from, new Vec2(400, 0), 0.1)!), 9);
        Assert.Equal(0.5 * Polyline.HeadPerWidth, Reach(Polyline.ShapeHead("arrow", from, new Vec2(400, 0), 0.5)!), 9);
        Assert.Equal(Polyline.MostOfArrow, Reach(Polyline.ShapeHead("arrow", from, new Vec2(1, 0), 0.5)!), 9);
    }

    [Fact]
    public void A_long_winding_course_ends_in_the_head_a_short_one_gets()
    {
        var bends = new List<Vec2>();
        for (int i = 0; i <= 40; i++) bends.Add(new Vec2(i * 10, i % 2 == 0 ? 0 : 8));
        var winding = Polyline.Smooth(bends, closed: false);
        var brief = Polyline.Smooth(new() { new(0, 0), new(5, 5), new(10, 0) }, closed: false);
        Assert.True(Polyline.Length(winding) > 30 * Polyline.Length(brief));
        Assert.Equal(Reach(Polyline.PathHead(brief, 0.1)!), Reach(Polyline.PathHead(winding, 0.1)!), 9);
        Assert.Equal(Polyline.LeastHead, Reach(Polyline.PathHead(winding, 0.1)!), 9);
    }

    [Fact]
    public void A_rectangle_and_an_ellipse_lie_along_the_views_axes_when_the_view_is_turned()
    {
        var a = new Vec2(0, 0);
        var b = new Vec2(4, 2);
        Assert.Equal(Polyline.ShapePoints("rect", a, b), Polyline.ShapePoints("rect", a, b, new Vec2(3, 0)));
        var across = new Vec2(1, 1);
        var u = new Vec2(Math.Sqrt(0.5), Math.Sqrt(0.5));
        var v = new Vec2(-u.Z, u.X);
        static double Dot(Vec2 p, Vec2 q) => p.X * q.X + p.Z * q.Z;
        var rect = Polyline.ShapePoints("rect", a, b, across);
        Assert.Equal(new[] { a, b, a }, new[] { rect[0], rect[2], rect[4] });
        Assert.Equal(0, Dot(rect[1] - a, v), 9);
        Assert.Equal(0, Dot(rect[3] - a, u), 9);
        Assert.Equal(0, Dot(rect[1] - rect[2], u), 9);
        var c = new Vec2(2, 1);
        double ru = Dot(b - a, u) / 2, rv = Dot(b - a, v) / 2;
        Assert.All(Polyline.ShapePoints("ellipse", a, b, across), p => Assert.Equal(1, Math.Pow(Dot(p - c, u) / ru, 2) + Math.Pow(Dot(p - c, v) / rv, 2), 6));
    }

    [Fact]
    public void Squaring_takes_the_longer_side_toward_the_cursor_along_the_views_axes()
    {
        var a = new Vec2(1, 1);
        Assert.Equal(new Vec2(5, -3), Polyline.Squared(a, new Vec2(5, 0)));
        Assert.Equal(new Vec2(-2, 4), Polyline.Squared(a, new Vec2(0, 4)));
        var across = new Vec2(1, 1);
        var u = new Vec2(Math.Sqrt(0.5), Math.Sqrt(0.5));
        var v = new Vec2(-u.Z, u.X);
        static double Dot(Vec2 p, Vec2 q) => p.X * q.X + p.Z * q.Z;
        var sq = Polyline.Squared(a, new Vec2(4, 2), across);
        Assert.Equal(Math.Abs(Dot(sq - a, u)), Math.Abs(Dot(sq - a, v)), 9);
        Assert.Equal(Dot(new Vec2(3, 1), u), Dot(sq - a, u), 9);
        Assert.Equal(a, Polyline.Squared(a, a));
    }

    [Fact]
    public void A_curve_passes_through_every_point_clicked_and_bends_between_them()
    {
        var knots = new List<Vec2> { new(0, 0), new(4, 3), new(8, 0) };
        var curve = Polyline.Smooth(knots, closed: false);
        foreach (var k in knots) Assert.Contains(curve, p => (p - k).Length < 1e-9);
        Assert.Equal(knots[0], curve[0]);
        Assert.Equal(knots[^1], curve[^1]);
        Assert.True(curve.Count > 2 * knots.Count);
        Assert.Contains(curve, p => p.X > 0.5 && p.X < 3.5 && p.Z > p.X * 0.75 + 1e-3);
    }

    [Fact]
    public void Two_points_make_a_straight_curve_and_repeated_clicks_count_once()
    {
        var curve = Polyline.Smooth(new() { new(0, 0), new(0, 0), new(5, 0) }, closed: false);
        Assert.Equal(new List<Vec2> { new(0, 0), new(5, 0) }, curve);
    }

    [Fact]
    public void An_area_closes_back_on_its_first_point_and_holds_what_lies_inside()
    {
        var ring = Polyline.Smooth(new() { new(0, 0), new(6, 0), new(6, 6), new(0, 6) }, closed: true);
        Assert.Equal(ring[0], ring[^1]);
        Assert.True(Polyline.Inside(ring, new Vec2(3, 3)));
        Assert.False(Polyline.Inside(ring, new Vec2(9, 3)));
    }

    [Fact]
    public void A_dot_is_a_closed_ring_a_quarter_of_its_width_from_the_middle()
    {
        var at = new Vec2(4, -2);
        var dot = Polyline.Dot(at, 0.8);
        Assert.True((dot[0] - dot[^1]).Length < 1e-9);
        Assert.All(dot, p => Assert.Equal(0.2, (p - at).Length, 9));
        Assert.True(dot.Count > 12);
    }

    [Fact]
    public void A_curved_arrow_s_head_points_along_the_last_bend()
    {
        var curve = Polyline.Smooth(new() { new(0, 0), new(5, 5), new(10, 0) }, closed: false);
        var head = Polyline.PathHead(curve, 0.1)!;
        Assert.Equal(3, head.Count);
        Assert.Equal(curve[^1], head[1]);
        Assert.True(head[0].X < 10 && head[2].X < 10);
        Assert.True(head[0].Z > 0 || head[2].Z > 0);
    }
}
