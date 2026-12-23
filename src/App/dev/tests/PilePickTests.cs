using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class PilePickTests
{
    const string U = Layers.Umpire;
    const int Pile = 120, Beside = 6;
    const float LowDeg = 9, FarBehind = 24;

    static async Task<OfflineTable> Piled(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: Pile + Beside, arrange: g =>
        {
            var pieces = g.Layers[U];
            for (int i = 0; i < Pile; i++) (pieces[i].Pos, pieces[i].Stack) = (new Vec2(0, 0), i);
            for (int i = 0; i < Beside; i++) pieces[Pile + i].Pos = new Vec2(-30 + i * 2, 12);
        });
        await r.Frames(6);
        return t;
    }

    static void LookFromTheSide(OfflineTable t, float distance)
    {
        var rig = t.Table.Rig;
        if (rig.TopDown) rig.ToggleTopDown();
        rig.Pitch = -Mathf.DegToRad(LowDeg);
        rig.Yaw = Mathf.Pi;
        rig.Frame(Coords.ToWorld(new Vec2(0, 0)), distance);
    }

    static Vector2 On(OfflineTable t, PieceNode n) => t.Table.Rig.Cam.UnprojectPosition(n.GlobalPosition + Vector3.Up * (n.TopY - n.GlobalPosition.Y) * 0.5f);

    [NodeTest]
    static async Task A_piece_high_on_a_pile_is_under_the_pointer_from_a_low_angle_though_the_ground_behind_it_is_far(TestRunner r)
    {
        var t = await Piled(r);
        LookFromTheSide(t, 40);
        await r.Frames(4);
        float eye = t.Table.Rig.Cam.GlobalPosition.Y;
        var pile = t.S.View.Layer(U).Take(Pile).Select(p => t.Node(p.Id)).OrderBy(n => n.GlobalPosition.Y).ToList();
        var top = pile.Last(n => n.TopY < eye * 0.7f);
        Check.That(top.GlobalPosition.Y > 2, $"the pile stands tall: the piece pointed at is at {top.GlobalPosition.Y:0.##}, the eye at {eye:0.##}");
        var screen = On(t, top);
        var ground = t.Table.Rig.GroundAt(screen);
        Check.That(ground is { } far && new Vector2(far.X, far.Z).Length() > FarBehind, $"the ground under the pointer lies far behind the pile: {ground}");
        var hit = t.Table.Pieces.Pick(Coords.FromWorld(ground!.Value), interactiveOnly: false, screen: screen);
        Check.That(hit == top, $"the top piece is the one under the pointer: {hit?.Piece.Id ?? "none"}");
        t.Table.Hover.Update(screen, 0);
        Check.That(t.Table.Hover.Node == top, $"and the pointer's hover finds it: {t.Table.Hover.Node?.Piece.Id ?? "none"}");
        var middle = pile.Last(n => n.TopY < eye * 0.35f);
        t.Table.Hover.Update(On(t, middle), 0);
        Check.That(t.Table.Hover.Node is { } half && Mathf.Abs(half.GlobalPosition.Y - middle.GlobalPosition.Y) < 0.5f, $"a piece half way up is found as well: {t.Table.Hover.Node?.Piece.Id ?? "none"}");
        var beside = t.Node("p" + (Pile + 1));
        t.Table.Hover.Update(On(t, beside), 0);
        Check.That(t.Table.Hover.Node == beside, "and a piece on the table beside the pile still is");
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task A_piece_above_the_horizon_is_under_the_pointer_and_a_press_takes_it(TestRunner r)
    {
        var t = await Piled(r);
        LookFromTheSide(t, 6);
        await r.Frames(4);
        var cam = t.Table.Rig.Cam;
        var top = t.S.View.Layer(U).Take(Pile).Select(p => t.Node(p.Id)).OrderByDescending(n => n.GlobalPosition.Y).First();
        var screen = On(t, top);
        Check.That(cam.ProjectRayNormal(screen).Y >= 0, $"the top of the pile is above the eye: eye {cam.GlobalPosition.Y:0.##}, piece {top.GlobalPosition.Y:0.##}");
        Check.That(t.Table.Rig.GroundAt(screen) == null, "no ground lies under the pointer there");
        t.Table.Hover.Update(screen, 0);
        var seen = t.Table.Hover.Node;
        Check.That(seen != null && seen.TopY > cam.GlobalPosition.Y, $"a piece of the pile above the eye is under the pointer all the same: {seen?.Piece.Id ?? "none"}");
        t.Table.Router.Handle(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = screen, GlobalPosition = screen });
        t.Table.Router.Handle(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = screen, GlobalPosition = screen });
        await r.Frames(2);
        Check.That(t.Table.Selection.Ids.Contains(seen!.Piece.Id), "and a click selects it");
        t.Table.QueueFree();
    }

    const int Army = 6000, Row = 100, Looks = 200;
    const double MostLookMs = 15;

    [NodeTest]
    static async Task Pointing_across_a_large_army_from_a_low_angle_stays_quick(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: Army, arrange: g =>
        {
            var pieces = g.Layers[U];
            for (int i = 0; i < Army; i++) pieces[i].Pos = new Vec2(i % Row * 1.5 - Row * 0.75, i / Row * 1.5 - Army / Row * 0.75);
        });
        await r.Frames(6);
        LookFromTheSide(t, 60);
        await r.Frames(4);
        var far = t.Node("p" + (Army - Row / 2));
        var screen = t.Table.Rig.Cam.UnprojectPosition(far.GlobalPosition);
        var ground = t.Table.Rig.GroundAt(screen);
        Check.That(ground != null, "the far rank is on the ground in view");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        PieceNode? hit = null;
        for (int i = 0; i < Looks; i++) hit = t.Table.Pieces.Pick(Coords.FromWorld(ground!.Value), interactiveOnly: false, screen: screen);
        double each = clock.Elapsed.TotalMilliseconds / Looks;
        GD.Print($"[probe] a look across {Army} pieces takes {each:0.000} ms and finds {hit?.Piece.Id ?? "none"}");
        Check.That(hit != null, "a piece of the far rank is found");
        Check.That(each < MostLookMs, $"a look takes {each:0.00} ms");
        t.Table.QueueFree();
    }
}
