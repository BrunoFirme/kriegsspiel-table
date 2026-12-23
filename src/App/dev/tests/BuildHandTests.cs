using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;
using Json = KTable.Core.Json;

namespace KTable.App;

static class BuildHandTests
{
    const double PerMetre = 0.02, HouseLongM = 12, HouseDeepM = 8, Near = 1e-3, Square = 0.02;

    static async Task<(OfflineTable T, BuildTool Build, BuildPrefs Prefs)> Building(TestRunner r, string block)
    {
        var t = await BuildToolTests.Ground(r);
        var prefs = t.Table.Settings.Build;
        prefs.Do(BuildPrefs.Things);
        prefs.FromCorner = false;
        prefs.Block = block;
        return (t, t.Table.Build, prefs);
    }

    static List<Spot> Corners(BuiltPart part) => BuiltGeometry.Points(part.At).Select(Spot.Of).ToList();

    static Spot Middle(BuiltPart part) => new(Corners(part).Average(p => p.X), Corners(part).Average(p => p.Y));

    static BuiltPart House(OfflineTable t, int nth = 0) => t.S.View.Built.Where(b => b.Kind == BuiltKinds.Building).ElementAt(nth).Parts.First(p => p.Kind == PartKinds.Block);

    static async Task Click(TestRunner r, BuildTool build, Vec2 at, bool shift = false)
    {
        build.Press(at, shift);
        build.Release();
        await BuildToolTests.Laid(r, build);
    }

    [NodeTest]
    static async Task A_chosen_building_is_in_the_hand_and_a_click_sets_it_down_at_its_usual_size(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        Check.That(!build.Placing && build.Chosen == "", "nothing is chosen, and no tile is marked, before a building is clicked");
        await Click(r, build, new Vec2(1, 1));
        Check.That(t.S.View.Built.Count == 0, "a click on the map with nothing chosen stands nothing");
        build.Choose();
        Check.That(build.Placing && !build.Hand.Holding && build.Chosen == "house", "a click on its tile chooses it: the tile is marked and nothing hangs from the pointer");
        build.Press(new Vec2(2, 3), false);
        build.Motion(new Vec2(2.4, 3.3));
        build.Release();
        await BuildToolTests.Laid(r, build);
        Check.That(t.S.View.Built.Count == 1, "a click sets it down");
        var (wide, deep) = BuiltThings.Sides(House(t));
        Check.That(Math.Abs(wide - HouseLongM * PerMetre) < Near && Math.Abs(deep - HouseDeepM * PerMetre) < Near, $"at its usual size though the hand slipped: {wide / PerMetre:0.#} by {deep / PerMetre:0.#} m");
        Check.That(House(t).Look is { Count: 2 }, "and keeps the look it had in the hand");
        var stood = BuiltGeometry.ToWorld(t.S.View.Sheets[0], Middle(House(t)).Stored);
        Check.That((stood - new Vec2(2, 3)).Length < 0.01, $"where it was pressed: {stood}");
        Check.That(!build.Placing && build.Chosen == "", "after it nothing is chosen");
        await Click(r, build, new Vec2(-6, -6));
        Check.That(t.S.View.Built.Count == 1, "and a click on bare ground stands no second one");
        build.Choose();
        await Click(r, build, new Vec2(-6, 2), shift: true);
        Check.That(t.S.View.Built.Count == 2 && build.Placing, "Shift+click places it and keeps placing");
        await Click(r, build, new Vec2(-6, 5));
        Check.That(t.S.View.Built.Count == 3 && !build.Placing, "and a plain click places the last");
        build.Choose();
        await Click(r, build, new Vec2(500, 500));
        Check.That(build.Placing && t.S.View.Built.Count == 3, "a click off the map places nothing and keeps the building chosen");
        Check.That(build.Drop() && !build.Placing && t.S.View.Built.Count == 3, "Esc lets the chosen building go and stands nothing");
    }

    [NodeTest]
    static async Task A_building_in_the_hand_turns_by_its_keys_and_one_undo_takes_the_whole_of_it_back(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        build.DragOut(_ => false);
        build.DragOver(new Vec2(4, 4), false, true);
        Check.That(build.Hand.Fresh, "dragged off its window the building is in the hand");
        Check.That(build.Turn(40) && build.WheelTurn(new Vec2(4, 4), 50), "Q, E and the wheel turn what is in the hand");
        long before = t.S.View.LastSeq;
        build.DragEnd(true, new Vec2(4, 4), false, true);
        await BuildToolTests.Laid(r, build);
        var c = Corners(House(t));
        var along = (c[1] - c[0]).Unit;
        Check.That(Math.Abs(along.X) < Near && Math.Abs(Math.Abs(along.Y) - 1) < Near, $"it stands a quarter turn round: {along}");
        t.S.UndoLast();
        await r.Frames(3);
        Check.That(t.S.View.Built.Count == 0, "one undo takes back the building, turned as it was");
        Check.That(t.S.View.LastSeq > before, "and it was one change");
    }

    static async Task Road(TestRunner r, OfflineTable t, double z)
    {
        var sheet = t.S.View.Sheets[0];
        var site = BuildTool.Site(t.S, sheet);
        var course = new[] { new Vec2(-15, z), new Vec2(15, z) }.Select(p => Spot.Of(BuiltGeometry.ToSheet(sheet, p))).ToList();
        t.S.Do(new LayBuilt { Thing = BuiltRoads.Lay(site, sheet.Id, course, "road", false, null) });
        await r.Frames(3);
    }

    [NodeTest]
    static async Task A_building_brought_to_a_road_fronts_it_and_Alt_leaves_it_as_it_is_held(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        await Road(r, t, 0);
        var sheet = t.S.View.Sheets[0];
        var road = t.S.View.Built.Single(b => b.Kind == BuiltKinds.Road).Parts.First(BuiltSite.IsRoad);
        Spot a = Corners(road)[0], b = Corners(road)[^1], way = (b - a).Unit;
        double Off(Spot p) => Math.Abs((p - a).Dot(way.Left));
        build.DragOut(_ => false);
        foreach (double side in new[] { 0.3, -0.3 })
        {
            build.DragOver(new Vec2(3, side), false, false);
            Check.That(build.Hand.OnRoad, "near a road it takes its place on it");
            var block = build.Hand.Standing().First(p => p.Kind == PartKinds.Block);
            var c = Corners(block);
            Check.That(Math.Abs(Math.Abs((c[1] - c[0]).Unit.Dot(way)) - 1) < Square, "its long side runs with the road");
            Check.That(Off((c[0] + c[1]) * 0.5) < Off(Middle(block)) - HouseDeepM * PerMetre * 0.4, $"its front is toward the road on the {(side > 0 ? "one" : "other")} side");
            double gap = Off((c[0] + c[1]) * 0.5) / PerMetre;
            Check.That(gap > Grades.HalfM("road") && gap < Grades.HalfM("road") + 4, $"and it stands at the road's edge: {gap:0.#} m from its middle");
        }
        build.DragOver(new Vec2(3, 0.3), false, true);
        var free = Corners(build.Hand.Standing().First(p => p.Kind == PartKinds.Block));
        Check.That(!build.Hand.OnRoad && Math.Abs((free[1] - free[0]).Unit.X - 1) < Near, "with Alt held it is left as it is held");
        var here = BuiltGeometry.ToWorld(sheet, Middle(build.Hand.Standing().First(p => p.Kind == PartKinds.Block)).Stored);
        Check.That((here - new Vec2(3, 0.3)).Length < 0.01, "under the pointer");
        build.DragOver(new Vec2(3, 8), false, false);
        Check.That(!build.Hand.OnRoad, "and far from any road it is free");
        build.DragOver(new Vec2(3, 0.3), false, false);
        build.Turn(90);
        var turned = Corners(build.Hand.Standing().First(p => p.Kind == PartKinds.Block));
        Check.That(Math.Abs((turned[1] - turned[0]).Unit.Dot(way)) < Square, "a turn by hand counts from the road");
    }

    [NodeTest]
    static async Task A_standing_building_is_lifted_moved_and_turned_in_one_undo_step_and_Esc_puts_it_back(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        build.Choose();
        await Click(r, build, new Vec2(2, 3));
        var was = House(t).At.ToList();
        build.Press(new Vec2(2, 3), false);
        Check.That(!build.Hand.Holding, "a press alone lifts nothing");
        build.Motion(new Vec2(12, 11));
        Check.That(build.Hand.Lifted, "a drag lifts the building that stands there");
        build.Hand.Follow(new Vec2(7, -4), true);
        build.Turn(90);
        build.Release();
        await BuildToolTests.Laid(r, build);
        Check.That(t.S.View.Built.Count == 1 && !build.Hand.Holding, "letting go sets it down and stands no second one");
        var now = Corners(House(t));
        var at = BuiltGeometry.ToWorld(t.S.View.Sheets[0], Middle(House(t)).Stored);
        Check.That((at - new Vec2(7, -4)).Length < 0.02, $"where it was let go: {at}");
        Check.That(Math.Abs((now[1] - now[0]).Unit.X) < Near, "turned as it was in the hand");
        float upm = (float)(t.S.View.BuiltPerMetre ?? 0);
        var ground = t.S.View.Sheets[0];
        Vector2 Key(BuiltThing thing) => BuiltPainter.ShapesOf(thing, Ground.FullWidth(ground), BuiltGeometry.FullHeight(ground), upm).First(s => s.Kind == PartKinds.Block).Key;
        var moved = t.S.View.Built.Single();
        var before = moved.Clone();
        before.Parts.First(p => p.Kind == PartKinds.Block).At = was.ToList();
        Check.That(Key(moved) == Key(before), "looking as it did where it stood");
        t.S.UndoLast();
        await r.Frames(3);
        Check.That(House(t).At.SequenceEqual(was), "one undo puts it back where and as it stood");
        build.Press(new Vec2(2, 3), false);
        build.Motion(new Vec2(12, 11));
        build.Hand.Follow(new Vec2(9, 9), true);
        Check.That(build.Hand.Lifted && build.Drop(), "Esc while it is lifted");
        build.Release();
        await r.Frames(3);
        Check.That(!build.Hand.Holding && House(t).At.SequenceEqual(was), "puts it back unchanged");
    }

    [NodeTest]
    static async Task A_house_of_a_town_is_lifted_out_of_it_by_a_drag_in_the_Building_page(TestRunner r)
    {
        var t = await BuildToolTests.Ground(r);
        var build = t.Table.Build;
        var prefs = t.Table.Settings.Build;
        prefs.Do(BuildPrefs.Places);
        prefs.Place = BuiltKinds.Settlement;
        (prefs.Houses, prefs.Walls, prefs.Naming) = (0.5f, 0, BuildPrefs.NoName);
        await BuildToolTests.Drag(r, build, new Vec2(0, 0), new Vec2(5, 0));
        prefs.Do(BuildPrefs.Things);
        prefs.Block = "house";
        var sheet = t.S.View.Sheets[0];
        var town = t.S.View.Built.Single();
        int index = town.Parts.FindIndex(p => p.Kind == PartKinds.Block && p.Class == "house");
        var from = BuiltGeometry.ToWorld(sheet, Middle(town.Parts[index]).Stored);
        int parts = town.Parts.Count;
        build.Press(from, false);
        build.Motion(from + new Vec2(9, 9));
        Check.That(build.Hand.Lifted && build.Hand.LiftedParts.Contains(index), "the house under the pointer is lifted, not the town");
        build.Hand.Follow(new Vec2(-14, 14), true);
        build.Release();
        await BuildToolTests.Laid(r, build);
        var after = t.S.View.Built.Single();
        Check.That(after.Kind == BuiltKinds.Settlement && after.Parts.Count == parts, "the town keeps its parts");
        var street = Corners(after.Parts.Where(BuiltSite.IsRoad).OrderByDescending(p => (Corners(p)[1] - Corners(p)[0]).Length).First());
        var onStreet = BuiltGeometry.ToWorld(sheet, ((street[0] + street[1]) * 0.5).Stored);
        build.Press(onStreet, false);
        build.Motion(onStreet + new Vec2(9, 9));
        Check.That(!build.Hand.Holding, "a street is not lifted");
        build.Release();
        await BuildToolTests.Laid(r, build);
        Check.That(Json.Serialize(t.S.View.Built.Single()) == Json.Serialize(after), "and a drag on it moves nothing in the Building page, the town least of all");
        Check.That(after.Parts.Any(p => p.Kept && p.Kind == PartKinds.Block && (BuiltGeometry.ToWorld(sheet, Middle(p).Stored) - new Vec2(-14, 14)).Length < 0.5), "and the house stands where it was set down, kept");
    }

    [NodeTest]
    static async Task Every_thing_of_the_catalogue_stands_as_itself_on_a_map_of_any_age(TestRunner r)
    {
        var (t, build, prefs) = await Building(r, "house");
        var bound = Catalogue.All.Where(e => e.Era != Catalogue.Any && BuildHand.Carries(e.Id, false)).ToList();
        Check.That(bound.Count > 20 && bound.Any(e => e.Id == "gasholder") && bound.Any(e => e.Id == "steamer"), $"the catalogue has things of one age only: {bound.Count}");
        foreach (string style in new[] { MapStyles.Survey, MapStyles.Ancient, MapStyles.Medieval, MapStyles.Modern })
        {
            var look = Json.Clone(t.S.View.Lighting);
            look.MapStyle = style;
            t.S.Do(new SetLighting { Lighting = look });
            await r.Frames(2);
            for (int i = 0; i < bound.Count; i++)
            {
                var entry = bound[i];
                if (BuildTool.Ancient(t.S) && entry.Laid is "cross" or "shrine") continue;
                prefs.Block = entry.Id;
                build.Choose();
                build.Press(new Vec2(-17 + i % 12 * 3, -17 + i / 12 * 3), false);
                build.Release();
                await r.Frame();
                var last = t.S.View.Built.LastOrDefault();
                Check.That(last != null && last.Parts.Any(p => p.Class == entry.Laid), $"{entry.Id} on a map of style '{style}' stands as {last?.Parts.FirstOrDefault()?.Class}");
            }
            foreach (var thing in t.S.View.Built.ToList()) t.S.Do(new RemoveBuilt { Id = thing.Id });
            await r.Frames(2);
        }
    }

    [NodeTest]
    static async Task The_pointer_is_a_glove_over_a_building_a_drag_would_lift_and_closed_while_one_is_held(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        await Road(r, t, -8);
        Check.That(build.Cursor(new Vec2(2, 3)) == null, "over bare ground the pointer is as ever");
        build.DragOut(_ => false);
        build.DragOver(new Vec2(1, 1), false, true);
        Check.That(build.Cursor(null) == GloveCursors.Closed, "with a building in the hand the glove is closed");
        build.DragEnd(true, new Vec2(2, 3), false, true);
        await BuildToolTests.Laid(r, build);
        Check.That(build.Cursor(new Vec2(2, 3)) == GloveCursors.Open, "over a building that stands the glove is open");
        Check.That(build.Cursor(new Vec2(5, -8)) == null, "over a road it is not: a road is not lifted");
        build.Press(new Vec2(2, 3), false);
        build.Motion(new Vec2(12, 11));
        Check.That(build.Cursor(null) == GloveCursors.Closed, "and it closes while the building is lifted");
        build.Drop();
        build.Release();
        t.Table.SetTool(Tool.Select);
        Check.That(build.Cursor(new Vec2(2, 3)) == null, "with another tool the build tool leaves the pointer alone");
    }

    const int Waits = 900;

    [ScreenTest]
    static async Task A_lifted_building_is_in_the_hand_hidden_in_the_raised_map_and_handed_back_when_the_map_has_it(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        var look = Json.Clone(t.S.View.Lighting);
        look.Raised = true;
        t.S.Do(new SetLighting { Lighting = look });
        await r.Frames(6);
        build.Choose();
        await Click(r, build, new Vec2(2, 3));
        for (int i = 0; i < Waits && (TableRaised.Busy || TableRaised.Buildings < 1 || build.Hand.Landing > 0); i++) await r.Frames(1);
        Check.That(TableRaised.Buildings == 1 && build.Hand.Landing == 0, $"the building set down is raised by the map, and the hand's own is gone: {TableRaised.Buildings}, {build.Hand.Landing}");
        int Hidden() => TableRaised.Material.GetShaderParameter("held_count").AsInt32();
        Check.Equal(0, Hidden(), "nothing is hidden in the map while nothing is held");
        Pointer.Drive(t.Table.Rig.Cam.UnprojectPosition(Coords.ToWorld(new Vec2(12, 11))));
        build.Press(new Vec2(2, 3), false);
        build.Motion(new Vec2(12, 11));
        Check.That(build.Hand.Lifted && build.Hand.Shown is { } shown && shown.GetChildren().OfType<MeshInstance3D>().Any(), "the lifted building is a model in the hand");
        Check.Equal(1, Hidden(), "and the one standing in the map is hidden while it is carried");
        await r.Frames(3);
        build.Release();
        Check.Equal(1, build.Hand.Landing, "let go, the hand's model stays where it was set down");
        for (int i = 0; i < Waits && build.Hand.Landing > 0; i++) await r.Frames(1);
        Check.That(build.Hand.Landing == 0 && Hidden() == 0, "until the map has raised it there, and then nothing is hidden any more");
        Check.That(TableRaised.Buildings == 1, $"one building stands: {TableRaised.Buildings}");
    }

    [NodeTest]
    static async Task A_building_dragged_off_its_window_is_in_the_hand_and_let_go_over_the_window_it_is_gone(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        build.TileHeld = () => true;
        build.DragOut(_ => false);
        build.DragOver(new Vec2(1, 1), true, false);
        Check.That(build.DraggingOut && !build.Hand.Standing().Any(), "over its window nothing of it is on the map yet");
        build.DragOver(new Vec2(1, 1), false, true);
        Check.That(build.Hand.Fresh && build.Hand.Standing().Any(), "off the window it is in the hand, its place marked");
        build.DragOver(new Vec2(1, 1), true, true);
        Check.That(!build.Hand.Standing().Any(), "back over the window it is out of sight");
        build.DragEnd(false, new Vec2(1, 1), false, true);
        await BuildToolTests.Laid(r, build);
        Check.That(!build.Hand.Holding && !build.DraggingOut && !build.Placing && t.S.View.Built.Count == 0, "let go over the window, nothing stands and nothing is chosen");
        build.DragOut(_ => false);
        build.DragOver(new Vec2(3, 3), false, true);
        build.DragEnd(true, new Vec2(3, 3), true, true);
        await BuildToolTests.Laid(r, build);
        Check.That(t.S.View.Built.Count == 1 && build.Placing && !build.Hand.Holding, "let go over the map with Shift held it stands, and its kind stays chosen");
        await Click(r, build, new Vec2(6, 6));
        Check.That(t.S.View.Built.Count == 2 && !build.Placing, "so a click places another");
    }

    const double WheelRest = 0.7;

    [NodeTest]
    static async Task The_wheel_turns_the_building_under_the_pointer_and_one_undo_takes_the_turn_back(TestRunner r)
    {
        var (t, build, _) = await Building(r, "house");
        build.Choose();
        await Click(r, build, new Vec2(2, 3));
        var was = House(t).At.ToList();
        Check.That(!t.Table.Settings.WheelTurnsHovered && build.Picked != null && !build.WheelTurn(new Vec2(2, 3), 10) && !build.Hand.Holding,
            "with the setting off the wheel leaves a building alone, though it is the one just stood and picked");
        t.Table.Settings.WheelTurnsHovered = true;
        Check.That(build.WheelTurn(new Vec2(2, 3), 10) && build.WheelTurn(new Vec2(2, 3), 10), "with the setting on the wheel over a building turns it");
        Check.That(build.Hand.InPlace && House(t).At.SequenceEqual(was), "it turns in the hand, where it stands, and nothing is sent while the wheel still turns");
        await r.Seconds(WheelRest);
        build.Draw();
        await BuildToolTests.Laid(r, build);
        var c = Corners(House(t));
        double turned = Math.Atan2((c[1] - c[0]).Y, (c[1] - c[0]).X) * 180 / Math.PI;
        Check.That(!build.Hand.Holding && Math.Abs(Math.Abs(turned) - 20) < 0.5, $"when the wheel rests the building stands turned by both notches: {turned:0.#}");
        t.S.UndoLast();
        await r.Frames(3);
        Check.That(House(t).At.SequenceEqual(was), "and one undo takes the whole turn back");
        build.Press(new Vec2(-10, -10), false);
        build.Release();
        Check.That(build.WheelTurn(new Vec2(2, 3), 10) && build.Hand.InPlace && build.Picked == null, "a building that is not picked turns the same, and is not picked by it");
        var over = t.Table.Rig.Cam.UnprojectPosition(Coords.ToWorld(new Vec2(2, 3)));
        double Degrees() => build.Hand.Turned * 180 / Math.PI;
        void Notch(bool ctrl = false, bool shift = false, bool alt = false) => t.Table.Router.OnMouseButton(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = over, GlobalPosition = over, CtrlPressed = ctrl, ShiftPressed = shift, AltPressed = alt,
        });
        Notch(ctrl: true);
        Check.That(Math.Abs(Degrees() - 12) < 1e-6, $"Ctrl and a notch turn it two degrees, as a piece: {Degrees():0.##}");
        Notch(shift: true);
        Check.That(Math.Abs(Degrees() - 12.5) < 1e-6, $"Shift and a notch half a degree: {Degrees():0.##}");
        Notch(alt: true);
        Check.That(Math.Abs(Degrees() - 12.5) < 1e-6, "and Alt leaves the wheel to the view");
        Check.That(build.Drop() && House(t).At.SequenceEqual(was), "and Esc leaves it as it stood");
    }
}
