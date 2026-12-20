using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class PenPassTests
{
    const string U = Layers.Umpire;
    const double Near = 1e-6;

    static List<Stroke> Drawn(OfflineTable t) => t.S.View.Drawings.GetValueOrDefault(U) ?? new();

    static double Bearing(Vec2 from, Vec2 to) => Math.Atan2(to.X - from.X, to.Z - from.Z) * 180 / Math.PI;

    static bool OnAStep(double degrees, double step) => Math.Abs(degrees / step - Math.Round(degrees / step)) < 1e-6;

    [NodeTest]
    static async Task A_click_with_the_pen_leaves_a_dot_as_wide_as_the_pen(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.Table.Pen.PressDraw(new Vec2(-40, -40));
        t.Table.Pen.MoveDraw(new Vec2(-20, -40));
        t.Table.Pen.ReleaseDraw();
        await r.Frame();
        double pen = Drawn(t).Single().Width;
        var at = new Vec2(2, 3);
        t.Table.Pen.PressDraw(at);
        t.Table.Pen.ReleaseDraw();
        await r.Frame();
        var dot = Drawn(t).Last();
        double reach = dot.Points.Max(p => (p - at).Length) + dot.Width / 2;
        Check.That((dot.Points[0] - dot.Points[^1]).Length < Near, "the dot is a closed ring");
        Check.That(Math.Abs(dot.Points.Max(p => (p - at).Length) - dot.Width / 2) < Near, "drawn so thick that it is filled to its middle");
        Check.That(Math.Abs(reach * 2 - pen) < Near, $"and as wide as a line the pen draws: {reach * 2:0.###} against {pen:0.###}");
        t.S.UndoLast();
        await r.Frame();
        Check.Equal(1, Drawn(t).Count, "one undo takes the dot away");
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task With_shift_a_drawn_line_runs_straight_by_fifteen_degrees_and_an_oval_is_a_true_circle(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        var pen = t.Table.Pen;
        pen.PressDraw(new Vec2(0, 0));
        pen.MoveDraw(new Vec2(2, 0.2), straight: true);
        pen.MoveDraw(new Vec2(5, 1.1), straight: true);
        pen.ReleaseDraw();
        await r.Frame();
        var line = Drawn(t).Single();
        Check.Equal(2, line.Points.Count, "with Shift the stroke is one straight run");
        Check.That(OnAStep(Bearing(line.Points[0], line.Points[1]), 15), $"on a step of 15°: {Bearing(line.Points[0], line.Points[1]):0.###}°");

        pen.ShapeKind = "ellipse";
        pen.PressShape(new Vec2(10, 10));
        pen.MoveShape(new Vec2(16, 12), even: true);
        pen.ReleaseShape();
        await r.Frame();
        var ring = Drawn(t).Last();
        double across = ring.Points.Max(p => p.X) - ring.Points.Min(p => p.X), deep = ring.Points.Max(p => p.Z) - ring.Points.Min(p => p.Z);
        Check.That(Math.Abs(across - deep) < 1e-3 && across > 5, $"with Shift the oval is as deep as it is wide: {across:0.###} by {deep:0.###}");

        pen.ShapeKind = "line";
        pen.PressShape(new Vec2(0, 5));
        pen.MoveShape(new Vec2(4, 6), even: true);
        pen.ReleaseShape();
        await r.Frame();
        var ruled = Drawn(t).Last();
        Check.That(OnAStep(Bearing(ruled.Points[0], ruled.Points[^1]), 15), "and a ruled line keeps to a step of 15°");
        Check.That(pen.Hint().Contains("Shift", StringComparison.Ordinal) && pen.Hint().Contains("dot", StringComparison.Ordinal), "the top line says so: " + pen.Hint());
        t.Table.QueueFree();
    }

    static Vec2 Middle(Stroke s) => new((s.Points.Min(p => p.X) + s.Points.Max(p => p.X)) / 2, (s.Points.Min(p => p.Z) + s.Points.Max(p => p.Z)) / 2);

    static (double Wide, double Deep) Sides(Stroke s) => (s.Points.Max(p => p.X) - s.Points.Min(p => p.X), s.Points.Max(p => p.Z) - s.Points.Min(p => p.Z));

    static Vector2 Screen(OfflineTable t, Vec2 p) => t.Table.Rig.Cam.UnprojectPosition(Coords.ToWorld(p));

    static async Task Dragged(TestRunner r, Vector2 from, Vector2 to, bool alt)
    {
        const int Steps = 6;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = from, GlobalPosition = from });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left });
        await r.Frame();
        for (int i = 1; i <= Steps; i++)
        {
            var at = from.Lerp(to, i / (float)Steps);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / Steps, ButtonMask = MouseButtonMask.Left, AltPressed = alt });
            await r.Frame();
        }
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to, AltPressed = alt });
        await r.Frames(2);
    }

    [NodeTest]
    static async Task With_alt_an_ellipse_or_a_rectangle_grows_from_where_the_drag_began_and_shift_makes_it_a_circle_round_it(TestRunner r)
    {
        const string InHand = "ruler-in-hand";
        const double Close = 1e-3;
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.S.Do(new SetCalibration { UnitsPerMeter = 0.02, Units = Calibration.Metres });
        t.Table.SetTool(Tool.Shape);
        var pen = t.Table.Pen;
        Vec2 centre = new(10, 10), to = new(18, 16), mirrored = centre - (to - centre);

        pen.ShapeKind = "ellipse";
        pen.PressShape(centre);
        pen.MoveShape(to, fromCentre: true);
        Tab(t, down: true);
        await r.Frames(2);
        Check.Equal("800 × 600 m", t.Table.Labels.TextOf(InHand), "held Tab reads the whole ellipse, both sides of its centre");
        pen.ReleaseShape();
        Tab(t, down: false);
        await r.Frame();
        var oval = Drawn(t).Single();
        Check.That((Middle(oval) - centre).Length < Close, $"with Alt the ellipse lies round where the drag began: its middle is {Middle(oval).X:0.###}, {Middle(oval).Z:0.###}");
        Check.That(Math.Abs(Sides(oval).Wide - 16) < Close && Math.Abs(Sides(oval).Deep - 12) < Close, $"as far to the other side as it was dragged: {Sides(oval).Wide:0.###} by {Sides(oval).Deep:0.###}");

        pen.PressShape(centre);
        pen.MoveShape(to, even: true, fromCentre: true);
        pen.ReleaseShape();
        await r.Frame();
        var ring = Drawn(t).Last();
        Check.That(ring.Points.All(p => Math.Abs((p - centre).Length - 8) < Close), $"with Shift too it is a true circle round the press: {ring.Points.Min(p => (p - centre).Length):0.###} to {ring.Points.Max(p => (p - centre).Length):0.###} from it");

        pen.ShapeKind = "rect";
        pen.PressShape(centre);
        pen.MoveShape(to, fromCentre: true);
        pen.ReleaseShape();
        await r.Frame();
        var box = Drawn(t).Last();
        Check.That(box.Points.Any(p => (p - to).Length < Close) && box.Points.Any(p => (p - mirrored).Length < Close), "a rectangle with Alt has the pointer at one corner and as far beyond the press at the other");

        pen.PressShape(centre);
        pen.MoveShape(to, fromCentre: true);
        pen.MoveShape(to);
        pen.ReleaseShape();
        await r.Frame();
        var plain = Drawn(t).Last();
        Check.That(plain.Points.Any(p => (p - centre).Length < Close) && plain.Points.All(p => (p - mirrored).Length > 1), "Alt let go mid-drag: the press is its corner again");

        pen.ShapeKind = "line";
        Check.That(!pen.ShapeHint().Contains("Alt", StringComparison.Ordinal), "the top line keeps Alt for the shapes it changes: " + pen.ShapeHint());
        pen.PressShape(centre);
        pen.MoveShape(to, fromCentre: true);
        pen.ReleaseShape();
        await r.Frame();
        var line = Drawn(t).Last();
        Check.That((line.Points[0] - centre).Length < Close && (line.Points[^1] - to).Length < Close, "a line with Alt still runs from the press to the pointer");

        pen.ShapeKind = "ellipse";
        Check.That(pen.ShapeHint().Contains("Alt: from the centre", StringComparison.Ordinal), "the top line names Alt: " + pen.ShapeHint());
        Vector2 press = Screen(t, new Vec2(-14, -12)), let = Screen(t, new Vec2(-8, -9));
        var pressed = t.Table.Ground(press) ?? throw new TestFailure("the press is over the table");
        var reached = t.Table.Ground(let) ?? throw new TestFailure("the drag ends over the table");
        await Dragged(r, press, let, alt: true);
        var byMouse = Drawn(t).Last();
        Check.That((Middle(byMouse) - pressed).Length < Close, $"dragged with the mouse and Alt held it lies round the press: middle {Middle(byMouse).X:0.###}, {Middle(byMouse).Z:0.###} against {pressed.X:0.###}, {pressed.Z:0.###}");
        Check.That(Math.Abs(Sides(byMouse).Wide - 2 * Math.Abs(reached.X - pressed.X)) < Close, $"twice as wide as the drag: {Sides(byMouse).Wide:0.###}");
        int laid = Drawn(t).Count;
        await Dragged(r, press, let, alt: false);
        Check.Equal(laid + 1, Drawn(t).Count, "the same drag without Alt lays one too");
        Check.That((Middle(Drawn(t).Last()) - new Vec2((pressed.X + reached.X) / 2, (pressed.Z + reached.Z) / 2)).Length < Close, "corner to corner, as before");
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task With_the_ellipse_a_click_lays_a_circle_of_the_set_radius_in_the_scenarios_measure(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        var pen = t.Table.Pen;
        t.S.Do(new SetCalibration());
        await r.Frame();
        pen.ShapeKind = "ellipse";
        t.Table.SetTool(Tool.Shape);
        t.Table.CircleReach = 7;
        var at = new Vec2(3, -4);
        pen.PressShape(at);
        pen.ReleaseShape();
        await r.Frame();
        var ring = Drawn(t).Single();
        Check.That(ring.Points.All(p => Math.Abs((p - at).Length - 7) < Near), $"every point 7 units from the click: {ring.Points.Min(p => (p - at).Length):0.###} to {ring.Points.Max(p => (p - at).Length):0.###}");
        Check.That((ring.Points[0] - ring.Points[^1]).Length < Near, "the circle is closed");
        Check.That(pen.ShapeHint().Contains("radius 7.0 u", StringComparison.Ordinal), "the top line names the radius: " + pen.ShapeHint());

        t.S.Do(new SetCalibration { UnitsPerMeter = 0.02 });
        await r.Frame();
        t.Table.CircleReach = 400;
        pen.PressShape(at);
        pen.ReleaseShape();
        await r.Frame();
        var scaled = Drawn(t).Last();
        Check.That(scaled.Points.All(p => Math.Abs((p - at).Length - 8) < Near), $"on a scaled table 400 m is 8 units: {scaled.Points.Max(p => (p - at).Length):0.###}");
        t.S.Do(new SetCalibration());
        await r.Frame();
        Check.That(Math.Abs(t.Table.CircleReach - 7) < Near, "each measure keeps its own radius: " + t.Table.CircleReach);

        pen.PressShape(new Vec2(20, 20));
        pen.MoveShape(new Vec2(30, 24));
        pen.ReleaseShape();
        await r.Frame();
        var oval = Drawn(t).Last();
        double across = oval.Points.Max(p => p.X) - oval.Points.Min(p => p.X);
        Check.That(Math.Abs(across - 10) < 1e-3, $"a drag still draws the oval dragged: {across:0.###} across");

        int laid = Drawn(t).Count;
        pen.ShapeKind = "rect";
        pen.PressShape(at);
        pen.ReleaseShape();
        await r.Frame();
        Check.Equal(laid, Drawn(t).Count, "a click with the rectangle lays nothing");
        t.S.UndoLast();
        await r.Frame();
        Check.Equal(laid - 1, Drawn(t).Count, "one undo takes the last shape away");
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task Holding_tab_measures_from_the_tool_in_hand_and_letting_go_goes_back_to_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.Table.SetTool(Tool.Draw);
        Tab(t, down: true);
        Check.Equal(Tool.Ruler, t.Table.Tool, "Tab held: the ruler is in hand");
        t.Table.Keys.OnKey(new InputEventKey { Keycode = Key.Tab, Pressed = true, Echo = true });
        Check.Equal(Tool.Ruler, t.Table.Tool, "the key repeating changes nothing");
        t.Table.Ruler.Press(new Vec2(0, 0));
        t.Table.Ruler.Drag(new Vec2(3, 0), straight: false);
        Check.That(t.Table.Ruler.Measured is > 2.9 and < 3.1, "and it measures");
        Tab(t, down: false);
        Check.Equal(Tool.Draw, t.Table.Tool, "Tab let go: back to the pen");
        Check.That(t.Table.Ruler.A == null, "and the measure is gone");
        foreach (var tool in new[] { Tool.Select, Tool.Transform, Tool.Formation })
        {
            t.Table.SetTool(tool);
            Tab(t, down: true);
            Check.Equal(Tool.Ruler, t.Table.Tool, $"Tab held in {tool}: the ruler is in hand");
            Tab(t, down: false);
            Check.Equal(tool, t.Table.Tool, $"Tab let go: back to {tool}");
        }
        t.Table.SetTool(Tool.Range);
        Tab(t, down: true);
        Check.Equal(Tool.Range, t.Table.Tool, "ranging keeps its readings: Tab leaves it be");
        Tab(t, down: false);
        t.Table.SetTool(Tool.Select);
        t.Table.Router.LeftDown = true;
        Tab(t, down: true);
        Check.Equal(Tool.Select, t.Table.Tool, "mid-drag Tab changes nothing");
        Tab(t, down: false);
        t.Table.Router.LeftDown = false;
        var walking = t.Table.Keys.Walking;
        t.Table.Keys.Walking = () => true;
        Tab(t, down: true);
        Check.Equal(Tool.Select, t.Table.Tool, "a walker's Tab is the walker's own");
        Tab(t, down: false);
        t.Table.Keys.Walking = walking;
        t.Table.QueueFree();
    }

    static void Tab(OfflineTable t, bool down)
    {
        if (down) t.Table.Keys.OnKey(new InputEventKey { Keycode = Key.Tab, Pressed = true });
        else t.Table.Keys.OnKeyUp(new InputEventKey { Keycode = Key.Tab, Pressed = false });
    }

    [NodeTest]
    static async Task A_stretch_told_to_keep_the_interval_stands_the_pieces_that_far_apart_however_long_the_line(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 4);
        await r.Frames(2);
        var four = new[] { "p1", "p2", "p3", "p4" };
        bool was = t.Table.Settings.StretchKeepsSpacing;
        t.Table.SetTool(Tool.Formation);
        t.Table.Selection.Set(four);
        t.Table.Settings.Formation = "stretch";
        var forms = t.Table.Forms;
        double across = four.Select(id => t.Node(id).Footprint.X).Max() * (1 + forms.Gap);
        async Task<List<double>> Gaps(bool keep, int far = 40)
        {
            forms.SetKeepsSpacing(keep);
            Check.That(forms.Press(new Vec2(0, 6)), "the line is drawn from where the drag starts");
            for (int i = 1; i <= far; i++) forms.Drag(new Vec2(i * across, 6));
            forms.Release();
            for (int i = 0; i < 200 && t.Table.Hand.Holding; i++) await r.Frame();
            t.Table.Poses.Flush();
            await r.Frames(2);
            var xs = four.Select(id => t.S.View.Find(U, id)!.Pos.X).OrderBy(x => x).ToList();
            return xs.Zip(xs.Skip(1), (a, b) => b - a).ToList();
        }
        var spread = await Gaps(keep: false);
        Check.That(spread.All(g => g > across * 5), "left alone, the four spread to the ends of a long line: " + string.Join(" ", spread.Select(g => g.ToString("0.##"))));
        var kept = await Gaps(keep: true);
        Check.That(kept.All(g => Math.Abs(g - across) < 1e-3), $"told to stop at the interval, on a long line each stands {across:0.###} from the next: " + string.Join(" ", kept.Select(g => g.ToString("0.###"))));
        var close = await Gaps(keep: true, far: 2);
        double touching = across / (1 + forms.Gap);
        Check.That(close.All(g => g < across - 1e-3 && g > touching - 1e-3 && Math.Abs(g - close[0]) < 1e-3),
            $"and on a line shorter than that they close up evenly along it, never nearer than touching ({touching:0.###}): " + string.Join(" ", close.Select(g => g.ToString("0.###"))));
        t.Table.Settings.StretchKeepsSpacing = was;
        t.Table.QueueFree();
    }
}
