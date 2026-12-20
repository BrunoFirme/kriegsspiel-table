using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class PenReadingTests
{
    const string U = Layers.Umpire, Length = "ruler-in-hand", Bearing = "ruler-in-hand-bearing";

    static List<Stroke> Drawn(OfflineTable t) => t.S.View.Drawings.GetValueOrDefault(U) ?? new();

    static string? Read(OfflineTable t, string key = Length) => t.Table.Labels.TextOf(key);

    static void Tab(OfflineTable t, bool down, bool repeating = false)
    {
        if (down) t.Table.Keys.OnKey(new InputEventKey { Keycode = Key.Tab, Pressed = true, Echo = repeating });
        else t.Table.Keys.OnKeyUp(new InputEventKey { Keycode = Key.Tab, Pressed = false });
    }

    [NodeTest]
    static async Task With_a_line_in_hand_holding_tab_reads_its_length_and_bearing_and_keeps_the_pen(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.S.Do(new SetCalibration { UnitsPerMeter = 0.02, Units = Calibration.Metres });
        t.Table.SetTool(Tool.Draw);
        var pen = t.Table.Pen;
        pen.PressDraw(new Vec2(0, 0));
        pen.MoveDraw(new Vec2(10, 0.5), straight: true);
        await r.Frames(2);
        Check.That(Read(t) == null, "a line in hand reads nothing until Tab is held: " + Read(t));
        Tab(t, down: true);
        Check.Equal(Tool.Draw, t.Table.Tool, "Tab with the pen down keeps the pen");
        await r.Frames(2);
        Check.Equal("500 m", Read(t), "the line in hand reads its length in the scenario's measure");
        Check.Equal("090°", Read(t, Bearing), "with its bearing at its end");
        pen.MoveDraw(new Vec2(0.4, 20), straight: true);
        await r.Frames(2);
        Check.Equal("1,000 m", Read(t), "the reading follows the pen");
        Check.Equal("000°", Read(t, Bearing), "and so does the bearing");
        Tab(t, down: true, repeating: true);
        Check.Equal(Tool.Draw, t.Table.Tool, "the key repeating changes nothing");
        pen.ReleaseDraw();
        await r.Frames(2);
        Check.Equal(1, Drawn(t).Count, "letting the pen go lays the line");
        Check.That(Read(t) == null && Read(t, Bearing) == null, "and the reading goes with it");
        Tab(t, down: true, repeating: true);
        Check.Equal(Tool.Draw, t.Table.Tool, "Tab still held once the line is laid does not bring the ruler");
        pen.PressDraw(new Vec2(0, 5));
        pen.MoveDraw(new Vec2(4, 5), straight: true);
        await r.Frames(2);
        Check.Equal("200 m", Read(t), "the next line reads too while Tab stays held");
        Tab(t, down: false);
        await r.Frames(2);
        Check.That(Read(t) == null && Read(t, Bearing) == null, "Tab let go: the reading is gone");
        Check.That(pen.Stroking, "and the line is still in hand");
        pen.ReleaseDraw();
        await r.Frame();
        Check.Equal(2, Drawn(t).Count, "it is laid as any line is");
        Tab(t, down: true);
        Check.Equal(Tool.Ruler, t.Table.Tool, "with nothing in hand Tab still brings the ruler");
        Tab(t, down: false);
        Check.Equal(Tool.Draw, t.Table.Tool, "and lets it go again");

        pen.PressDraw(new Vec2(0, 9));
        pen.MoveDraw(new Vec2(4, 9), straight: true);
        Tab(t, down: true);
        pen.ReleaseDraw();
        Tab(t, down: true);
        Check.Equal(Tool.Ruler, t.Table.Tool, "a Tab whose letting go was never heard does not linger: pressed again with nothing in hand it brings the ruler");
        Tab(t, down: false);
        Check.Equal(Tool.Draw, t.Table.Tool, "and gives the pen back");
        pen.PressDraw(new Vec2(0, 12));
        pen.MoveDraw(new Vec2(4, 12), straight: true);
        await r.Frames(2);
        Check.That(Read(t) == null, "the next line reads nothing unasked: " + Read(t));
        pen.ReleaseDraw();
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task A_freehand_line_reads_the_length_along_its_course_without_the_pointers_jitter(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.Table.SetTool(Tool.Draw);
        var pen = t.Table.Pen;
        double pixel = t.Table.Overlay.Px(1);
        const int Steps = 600, LegPixels = 400;
        double step = pixel / 3, leg = LegPixels * pixel;

        pen.PressDraw(new Vec2(0, 0));
        Tab(t, down: true);
        for (int i = 1; i <= Steps; i++)
        {
            pen.MoveDraw(new Vec2(i * step, (i - 1) * step));
            pen.MoveDraw(new Vec2(i * step, i * step));
        }
        await r.Frames(2);
        double diagonal = Steps * step * Math.Sqrt(2);
        Check.Equal(Fmt.Distance(diagonal, t.S.View), Read(t), $"a diagonal traced a pixel step at a time reads the diagonal, not the steps ({Fmt.Distance(2 * Steps * step, t.S.View)})");
        Check.That(Read(t, Bearing) == null, "a freehand line has no one bearing");
        pen.ReleaseDraw();

        pen.PressDraw(new Vec2(0, 0));
        for (int i = 1; i <= LegPixels; i++) pen.MoveDraw(new Vec2(i * pixel, 0));
        for (int i = 1; i <= LegPixels; i++) pen.MoveDraw(new Vec2(leg, i * pixel));
        await r.Frames(2);
        Check.Equal(Fmt.Distance(2 * leg, t.S.View), Read(t), $"a line that turns a corner reads both its legs, not the short cut ({Fmt.Distance(leg * Math.Sqrt(2), t.S.View)})");
        pen.ReleaseDraw();
        Tab(t, down: false);
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task Shapes_in_hand_read_too_an_arrow_as_the_ruler_reads_a_box_by_its_sides_a_curve_along_the_line_it_lays(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        t.S.Do(new SetCalibration { UnitsPerMeter = 0.02, Units = Calibration.Metres });
        t.Table.SetTool(Tool.Shape);
        var pen = t.Table.Pen;
        Vec2 from = new(0, 0), south = new(0, -30);

        pen.ShapeKind = "arrow";
        pen.PressShape(from);
        pen.MoveShape(south);
        Tab(t, down: true);
        Check.Equal(Tool.Shape, t.Table.Tool, "Tab with a shape in hand keeps the shape tool");
        await r.Frames(2);
        string? length = Read(t), bearing = Read(t, Bearing);
        Check.Equal("1,500 m", length, "an arrow in hand reads its length");
        Check.Equal("180°", bearing, "and its bearing");
        pen.ReleaseShape();
        Tab(t, down: false);
        t.Table.SetTool(Tool.Ruler);
        t.Table.Ruler.Press(from);
        t.Table.Ruler.Drag(south, straight: false);
        await r.Frames(2);
        Check.Equal(length, Read(t, "ruler"), "the ruler over the same two points reads the same length");
        Check.Equal(bearing, Read(t, "ruler-bearing"), "and the same bearing");
        t.Table.Ruler.Clear();
        t.Table.SetTool(Tool.Shape);

        foreach (var kind in new[] { "rect", "ellipse" })
        {
            pen.ShapeKind = kind;
            pen.PressShape(from);
            pen.MoveShape(new Vec2(8, 6));
            Tab(t, down: true);
            await r.Frames(2);
            Check.Equal("400 × 300 m", Read(t), $"a {kind} in hand reads its two sides");
            Check.That(Read(t, Bearing) == null, $"and a {kind} has no bearing");
            pen.ReleaseShape();
            Tab(t, down: false);
        }

        pen.ShapeKind = Polyline.Curve;
        double pixel = t.Table.Overlay.Px(1);
        const int Strides = 150;
        const double Stride = 3.2, Shake = 0.9;
        double Shaken(int i) => (i % 2 == 0 ? Shake : -Shake) * pixel;
        pen.PressShape(from);
        for (int i = 1; i <= Strides; i++) pen.MoveShape(new Vec2(i * Stride * pixel, Shaken(i)));
        for (int i = 1; i <= Strides; i++) pen.MoveShape(new Vec2(Strides * Stride * pixel + Shaken(i), i * Stride * pixel));
        Tab(t, down: true);
        await r.Frames(2);
        var read = Read(t);
        Check.That(read is { Length: > 0 }, "a curve in hand reads a length");
        pen.ReleaseShape();
        await r.Frame();
        Check.Equal(Fmt.Distance(Polyline.Length(Drawn(t).Last().Points), t.S.View), read, "a curve dragged with a shaking hand reads the length of the very line it lays");
        Tab(t, down: false);
        await r.Frames(2);
        Check.That(Read(t) == null, "nothing in hand, nothing read");
        t.Table.QueueFree();
    }
}
