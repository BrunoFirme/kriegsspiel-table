using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class GloveCursorTests
{
    const string U = Layers.Umpire;
    static readonly Vec2 Bare = new(9, 7);

    static Vector2 Screen(OfflineTable t, Vec2 p) => t.Table.Rig.Cam.UnprojectPosition(Coords.ToWorld(p));

    static Vec2 At(OfflineTable t, string id) => t.S.View.Find(U, id)!.Pos;

    static Input.CursorShape Over(OfflineTable t, Vec2 p)
    {
        t.Table.Hover.Clear(Vector2.Zero);
        t.Table.Hover.Update(Screen(t, p), 0);
        return t.Table.Hover.Pointer;
    }

    static void Left(OfflineTable t, Vec2 p, bool pressed) =>
        t.Table.Router.OnMouseButton(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = Screen(t, p) });

    [NodeTest]
    static async Task The_glove_is_open_over_a_piece_closed_while_it_is_held_and_gone_off_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 2);
        await r.Frames(3);
        var at = At(t, "p1");
        Check.Equal(Input.CursorShape.Arrow, Over(t, Bare), "over the bare table it is an arrow");
        Check.Equal(GloveCursors.Open, Over(t, at), "over a piece the glove is open");
        Left(t, at, true);
        t.Table.Hover.Update(Screen(t, at), 0);
        Check.That(t.Table.Hand.Holding, "the press takes the piece in hand");
        Check.Equal(GloveCursors.Closed, t.Table.Hover.Pointer, "and the glove closes on it");
        Left(t, at, false);
        await r.Seconds(0.5);
        Check.Equal(GloveCursors.Open, Over(t, at), "let go, the glove opens again");
        Left(t, Bare, true);
        t.Table.Hover.Update(Screen(t, Bare), 0);
        Check.Equal(Input.CursorShape.Arrow, t.Table.Hover.Pointer, "a box drawn from the bare table leaves the arrow");
        Left(t, Bare, false);
        Over(t, at);
        t.Table.Hover.Clear(Screen(t, at));
        Check.Equal(Input.CursorShape.Arrow, t.Table.Hover.Pointer, "over a panel it is an arrow");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task Over_a_locked_piece_the_arrow_carries_a_padlock_until_it_is_unlocked_and_over_a_locked_board_it_does_not(TestRunner r)
    {
        const double BoardScale = 40;
        var t = OfflineTable.Make(r, pieces: 2);
        await r.Frames(3);
        var at = At(t, "p1");
        t.S.Do(new SetLocked { Layer = U, Id = "p1", Value = true });
        await r.Frames(2);
        Check.Equal(GloveCursors.Pinned, Over(t, at), "a locked piece shows the padlock");
        Check.That(!t.Table.Hover.Movable, "and is not one to pick up");
        t.S.Do(new SetLocked { Layer = U, Id = "p1", Value = false });
        await r.Frames(2);
        t.Table.Hover.Update(Screen(t, at), Hover.StillPointerLooksEvery);
        Check.Equal(GloveCursors.Open, t.Table.Hover.Pointer, "unlocked under a still pointer, the glove opens");
        Check.That(t.Table.Hover.Movable, "and it is one to pick up");
        t.S.Do(new SetScale { Layer = U, Id = "p1", Scale = BoardScale });
        t.S.Do(new SetLocked { Layer = U, Id = "p1", Value = true });
        await r.Frames(3);
        Check.Equal(Input.CursorShape.Arrow, Over(t, at), "a locked piece that fills the view is the board: a plain arrow");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task Over_a_piece_in_another_umpire_s_zone_it_stays_an_arrow(TestRunner r)
    {
        const double Half = 0.5;
        var t = OfflineTable.Make(r, pieces: 3, arrange: g => g.Zones.Add(new Zone
        {
            Id = "z", Owner = "Tester", Polygon = [new(1 - Half, -Half), new(1 + Half, -Half), new(1 + Half, Half), new(1 - Half, Half)],
        }));
        t.S.Me.Role = Role.Umpire;
        await r.Frames(3);
        Check.Equal(GloveCursors.Open, Over(t, At(t, "p1")), "in the umpire's own zone the glove opens");
        Check.Equal(Input.CursorShape.Arrow, Over(t, At(t, "p3")), "outside it the arrow stays");
        Check.That(!t.Table.Hover.Movable, "and the piece is not one to pick up");
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task With_every_tool_the_glove_opens_exactly_where_a_press_picks_the_piece_up(TestRunner r)
    {
        var wrong = new System.Collections.Generic.List<string>();
        foreach (var tool in Enum.GetValues<Tool>())
        {
            var t = OfflineTable.Make(r, pieces: 2);
            await r.Frames(2);
            var at = At(t, "p1");
            t.Table.SetTool(tool);
            await r.Frame();
            bool open = Over(t, at) == GloveCursors.Open;
            Left(t, at, true);
            bool held = t.Table.Hand.Holding;
            Left(t, at, false);
            await r.Frame();
            if (open != held) wrong.Add($"{tool}: glove {(open ? "open" : "away")}, piece {(held ? "held" : "left")}");
            t.Table.QueueFree();
            await r.Frame();
        }
        Check.That(wrong.Count == 0, string.Join("; ", wrong));
    }

    [NodeTest]
    static async Task The_glove_is_drawn_at_every_interface_size_with_its_grip_on_the_leather(TestRunner r)
    {
        float was = Ui.Scale;
        try
        {
            foreach (var scale in new[] { 0.75f, 1f, 1.25f, 1.5f, 2f, 3f })
            {
                Ui.SetScale(scale);
                foreach (var shape in new[] { GloveCursors.Open, GloveCursors.Closed, GloveCursors.Pinned })
                {
                    var image = GloveCursors.Picture(shape);
                    Check.That(image != null && image.GetWidth() == Ui.Px(32) && image.GetHeight() == Ui.Px(32), $"{shape} at {scale}: {image?.GetSize()}");
                    var spot = GloveCursors.Spot(shape);
                    Check.That(image!.GetPixel((int)spot.X, (int)spot.Y + 1).A > 0.5f, $"{shape} at {scale} points with a drawn pixel at {spot}");
                }
            }
        }
        finally
        {
            Ui.SetScale(was);
        }
        await r.Frame();
    }
}
