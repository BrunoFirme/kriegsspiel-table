using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class PlacementTests
{
    const string U = Layers.Umpire;

    static List<string> StripNames(HudTests.Rig h) =>
        WindowTests.Descendants(h.Hud.Strip.Panel).OfType<Button>().Where(b => !b.IsQueuedForDeletion()).Select(b => b.TooltipText.Split('\n')[0].Split("   ")[0]).ToList();

    static Button StripButton(HudTests.Rig h, string name) =>
        WindowTests.Descendants(h.Hud.Strip.Panel).OfType<Button>().First(b => !b.IsQueuedForDeletion() && b.TooltipText.StartsWith(name, StringComparison.Ordinal));

    [NodeTest]
    static async Task The_strip_groups_the_table_the_hand_measuring_marks_records_and_views_and_ends_in_undo_redo_the_log_and_the_zoom(TestRunner r)
    {
        var h = await HudTests.Host(r, sheets: 1);
        var hidden = h.Hud.Cfg.StripHidden.ToList();
        h.Hud.Cfg.StripHidden.Clear();
        h.Hud.Cfg.StripHidden.AddRange(new[] { "calibrate", "boards", "zones" });
        h.Hud.Strip.Rebuild();
        await r.Frames(3);
        var names = StripNames(h);
        var wanted = new[]
        {
            "Map", "Terrain", "Pieces", "Places", "Dice", "Select", "Turn / resize", "Formations", "Ruler", "Ranging", "Draw", "Decals", "POV capture", "Capture",
            "3D table", "Plates behind labels", "Frame the map", "Compass", "Undo", "Redo", "Chat log", "Zoom in", "Zoom out",
        };
        Check.Equal(string.Join(", ", wanted), string.Join(", ", names), "the buttons, top to bottom, with a choice kept from before for buttons now gone doing no harm");
        var was = h.S.View.Find(U, "p1")!.Pos;
        h.S.Do(new MovePiece { Layer = U, Id = "p1", Pos = was + new Vec2(3, 0) });
        StripButton(h, "Undo").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That((h.S.View.Find(U, "p1")!.Pos - was).Length < 1e-6, "Undo on the strip takes the move back");
        StripButton(h, "Redo").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That((h.S.View.Find(U, "p1")!.Pos - (was + new Vec2(3, 0))).Length < 1e-6, "and Redo does it again");
        h.Hud.Cfg.StripHidden.Clear();
        h.Hud.Cfg.StripHidden.AddRange(hidden);
        h.Hud.Strip.Rebuild();
    }

    [NodeTest]
    static Task Someone_only_watching_is_given_no_body_whatever_they_ask_for(TestRunner r)
    {
        var free = new PlayerRights();
        var made = AvatarBody.OfPiece("std.figure");
        var taken = AvatarBody.OfTaking("p1");
        Check.That(Net.BodyGranted(Role.Observer, free, null, made) == null, "a watcher asking for a made body gets none");
        Check.That(Net.BodyGranted(Role.Observer, free, "p1", taken) == null, "nor a piece to take over");
        Check.Equal(made, Net.BodyGranted(Role.Umpire, free, null, made), "an umpire wears what they ask for");
        Check.Equal(taken, Net.BodyGranted(Role.Player, free, null, taken), "a player with the right takes a piece over");
        Check.That(Net.BodyGranted(Role.Player, new PlayerRights { Take = false }, null, taken) == null, "without the right they do not");
        Check.Equal(taken, Net.BodyGranted(Role.Player, new PlayerRights { Take = false }, "p1", taken), "unless an umpire gave them that piece");
        Check.That(Net.BodyGranted(Role.Player, free, null, made) == null, "and a player makes no body of their own");
        return Task.CompletedTask;
    }

    [ScreenTest]
    static async Task The_whole_strip_fits_the_smallest_window_by_giving_up_a_little_of_each_button(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var hidden = h.Hud.Cfg.StripHidden.ToList();
        h.Hud.Cfg.StripHidden.Clear();
        h.Hud.Strip.Rebuild();
        await r.Frames(4);
        h.Hud.Relayout();
        await r.Frames(2);
        float floor = h.Hud.GetViewport().GetVisibleRect().Size.Y;
        Check.That(h.Hud.Strip.Panel.GetGlobalRect().End.Y <= floor, $"the strip ends at {h.Hud.Strip.Panel.GetGlobalRect().End.Y} in a window {floor} high");
        Check.That(StripNames(h).Contains("Chat log") && StripButton(h, "Chat log").GetGlobalRect().End.Y <= floor, "its last button, the Chat log, is whole");
        h.Hud.Cfg.StripHidden.AddRange(hidden);
        h.Hud.Strip.Rebuild();
    }

    [NodeTest]
    static async Task The_Draw_panel_holds_the_layers_the_drawings_are_on(TestRunner r)
    {
        var h = await HudTests.Host(r);
        IHudShell shell = h.Hud;
        Check.That(!shell.Panels.ContainsKey("boards"), "there is no Layers panel of its own");
        shell.TogglePanel("paint");
        await r.Frames(3);
        var body = shell.Panels["paint"].Body;
        List<Button> Rows() => WindowTests.Descendants(body).OfType<Button>().Where(b => !b.IsQueuedForDeletion() && b.TooltipText.StartsWith("Draw on this layer", StringComparison.Ordinal)).ToList();
        int layers = h.S.View.Boards.Count;
        Check.Equal(layers, Rows().Count, "a row for every layer");
        WindowTests.Descendants(body).OfType<Button>().Single(b => b.TooltipText.StartsWith("A fresh sheet", StringComparison.Ordinal) && !b.IsQueuedForDeletion()).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(h.S.View.Boards.Count == layers + 1 && Rows().Count == layers + 1, "+ adds a layer and its row");
        var second = h.S.View.Boards[0];
        Check.Equal(second.Name, Rows()[0].Text, "on top of the others");
        Rows().Single(b => b.Text == second.Name).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.Equal(second.Id, h.Table.DrawBoard(), "a click on a row makes it the layer drawn on");
        Check.That(Rows().Single(b => b.Text == second.Name).ButtonPressed, "and its row shows it");
        h.S.Do(new Draw { Layer = Layers.Umpire, Stroke = new Stroke { Points = { new(0, 0), new(2, 1) }, Board = second.Id, Color = "#b03a3a" } });
        for (int i = 0; i < 60 && !h.S.View.DrawLayer(Layers.Umpire).Any(s => s.Board == second.Id); i++) await r.Frame();
        await r.Frames(2);
        var row = Rows()[0].GetParent();
        var kinds = row.GetChildren().OfType<Button>().Select(b => b.GetChildren().OfType<ToolIcon>().FirstOrDefault()?.Kind ?? "name").ToList();
        Check.Equal("name eye more grip", string.Join(" ", kinds), "a row is its name, then the eye, the more button and the grip on the right");
        h.Hud.Paint.LayerDo(second.Id, DrawPanel.LayerItem.Copy);
        await r.Frames(3);
        var copy = h.S.View.Boards[1];
        Check.That(h.S.View.Boards.Count == layers + 2 && copy.Name == second.Name + " copy" && Rows().Any(b => b.Text == copy.Name), "the copy button adds a layer named for the one it copies: " + copy.Name);
        var drawn = h.S.View.DrawLayer(Layers.Umpire);
        Check.That(drawn.Count(s => s.Board == copy.Id && s.Points.Count == 2) == 1, "with what was drawn on it: " + string.Join("; ", drawn.Select(s => $"{s.Board} {s.Color} {s.Points.Count}")));
        List<Button> Grips() => WindowTests.Descendants(body).OfType<Button>().Where(b => !b.IsQueuedForDeletion() && b.TooltipText.StartsWith("Drag to restack", StringComparison.Ordinal)).ToList();
        Check.Equal(h.S.View.Boards.Count, Grips().Count, "a grip on every layer's row");
        Check.That(Grips().All(g => g.HasMeta("grip_name")) && Rows().All(b => !b.HasMeta("grip_name")), "only the grip lifts a row, the name does not");
        var grip = h.Hud.Paint.LayerGrip!;
        int last = h.S.View.Boards.Count - 1;
        var bottom = h.S.View.Boards[last];
        var drag = Variant.From("layer-row:" + bottom.Id);
        Check.That(grip.Target(bottom.Id, last, upper: true) == null && grip.Target(bottom.Id, last - 1, upper: false) == null, "let go where it already is, it stays");
        Check.Equal(last - 1, grip.Target(bottom.Id, last - 1, upper: true) ?? -1, "over the upper half of the row above, it goes above that row");
        Check.That(!grip.Offered(0, true, Variant.From("sheet-row:s0")), "a sheet's row is not taken");
        Check.That(grip.Offered(0, true, drag), "a layer's grip is taken over any row");
        grip.Dropped(0, true, drag);
        for (int i = 0; i < 60 && h.S.View.Boards[0].Id != bottom.Id; i++) await r.Frame();
        await r.Frames(3);
        Check.That(h.S.View.Boards[0].Id == bottom.Id && Rows()[0].Text == bottom.Name, "dropped over the top row, the bottom layer goes to the top");
        grip = h.Hud.Paint.LayerGrip!;
        Check.That(grip.Stepped(0, 0) == null && grip.Stepped(0, 1) == 1 && grip.Stepped(0, 3) == last && grip.Stepped(last, 2) == 0, "right-click moves a step, to the top or the bottom, never past the ends");
        h.S.Do(KTable.Client.SightBoard.Made("x-sight"));
        for (int i = 0; i < 60 && !h.S.View.Boards.Any(b => b.Sight); i++) await r.Frame();
        await r.Frames(3);
        Check.That(h.S.View.Boards[0].Sight && Grips().Count == h.S.View.Boards.Count - 1, "the Sight layer heads the list with no grip");
        grip = h.Hud.Paint.LayerGrip!;
        var moved = h.S.View.Boards[^1];
        Check.Equal(1, grip.Target(moved.Id, 0, upper: true) ?? -1, "a layer dropped over the Sight row lands just under it");
        Check.That(grip.Target(h.S.View.Boards[0].Id, 2, upper: true) == null && grip.Stepped(1, 0) == null && grip.Stepped(2, 2) == 1, "the Sight layer never moves and nothing goes over it");
        shell.TogglePanel("paint");
    }

    [NodeTest]
    static async Task The_maps_scale_is_set_from_the_top_bar_while_it_has_none_and_from_the_scenarios_Distances(TestRunner r)
    {
        static async Task<(AcceptDialog dlg, HBoxContainer row, Button set)> Open(TestRunner r, HudTests.Rig h)
        {
            ScenarioDialog.Open(h.Hud.Ctx);
            await r.Frames(2);
            var dlg = WindowTests.Descendants(h.Hud).OfType<AcceptDialog>().Last(d => d.Title.StartsWith("Scenario", StringComparison.Ordinal) && !d.IsQueuedForDeletion());
            var row = WindowTests.Descendants(dlg).OfType<HBoxContainer>().Single(c => c.GetChildren().OfType<Label>().FirstOrDefault()?.Text == "Scale");
            return (dlg, row, row.GetChildren().OfType<Button>().Single());
        }
        static string Value(HBoxContainer row) => row.GetChildren().OfType<Label>().ElementAt(1).Text;
        var bare = await HudTests.Host(r, sheets: 0);
        var (dlg, row, set) = await Open(r, bare);
        Check.That(set.Text == "Set…" && set.Disabled && set.TooltipText == "Add a map first", "with no map the button waits and says why");
        Check.Equal("none", Value(row), "and the row says there is no scale");
        dlg.Hide();
        bare.Hud.Drawer.ShowPage("map");
        bare.Hud.Map.Rebuild();
        await r.Frames(2);
        Check.That(!WindowTests.Descendants(bare.Hud.Drawer.Pages["map"].page!).OfType<Button>().Any(b => b.Text == "Map scale…"), "the Map page no longer carries it");
        Check.That(bare.Hud.Top.ScaleChip is { Visible: false }, "with no map the top bar asks for no scale");
        var h = await HudTests.Host(r, sheets: 1);
        var chip = h.Hud.Top.ScaleChip!;
        Check.That(chip.Visible && chip.Text == TopBar.NoScale && chip.TooltipText.Contains("scale bar", StringComparison.Ordinal), "with a map and no scale the top bar says so beside the scenario's name");
        chip.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(Tool.Calibrate, h.Table.Tool, "and a click on it takes the scale tool in hand");
        h.Table.SetTool(Tool.Select);
        h.S.Do(new KTable.Core.Protocol.SetCalibration { UnitsPerMeter = h.S.View.Calibration.UnitsPerMeter, Units = KTable.Core.Model.Calibration.GridCells });
        for (int i = 0; i < 30 && h.S.View.Calibration.Units != KTable.Core.Model.Calibration.GridCells; i++) await r.Frame();
        await r.Frames(2);
        Check.That(!chip.Visible, "distances counted in grid cells need no scale, so it leaves");
        h.S.Do(new KTable.Core.Protocol.SetCalibration { UnitsPerMeter = h.S.View.Calibration.UnitsPerMeter, Units = KTable.Core.Model.Calibration.Metres });
        for (int i = 0; i < 30 && h.S.View.Calibration.Units != KTable.Core.Model.Calibration.Metres; i++) await r.Frame();
        await r.Frames(2);
        Check.That(chip.Visible, "and back in metres it stands again");
        (dlg, row, set) = await Open(r, h);
        Check.That(!set.Disabled && set.TooltipText.Contains("scale bar", StringComparison.Ordinal), "with a map it can be set");
        set.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(Tool.Calibrate, h.Table.Tool, "Set… takes the scale tool in hand");
        Check.That(!GodotObject.IsInstanceValid(dlg) || !dlg.Visible, "and gets the window out of the way");
        h.Table.SetTool(Tool.Select);
        h.S.Do(new KTable.Core.Protocol.SetCalibration { UnitsPerMeter = 0.01, Units = KTable.Core.Model.Calibration.Metres });
        for (int i = 0; i < 30 && h.S.View.Calibration.UnitsPerMeter is not > 0; i++) await r.Frame();
        (dlg, row, _) = await Open(r, h);
        Check.That(Value(row).EndsWith(" u", StringComparison.Ordinal) && Value(row) != "none", "once set the row reads the scale: " + Value(row));
        dlg.Hide();
        Check.That(!chip.Visible, "and the top bar no longer asks for one");
    }

    [NodeTest]
    static async Task The_zones_page_has_the_eye_that_shows_or_hides_them(TestRunner r)
    {
        var h = await HudTests.Host(r);
        bool was = h.Hud.Cfg.ShowZones;
        h.Hud.Drawer.ShowPage("layers");
        h.Hud.Umpires.Rebuild();
        await r.Frames(2);
        Button Eye() => WindowTests.Descendants(h.Hud.Drawer.Pages["layers"].page!).OfType<Button>()
            .Single(b => !b.IsQueuedForDeletion() && b.TooltipText.Contains("zones", StringComparison.Ordinal) | b.TooltipText == "Show them again");
        Eye().EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(h.Hud.Cfg.ShowZones != was && h.Table.ShowZones == !was, "the eye in the page's head shows or hides the zones on this screen");
        Eye().EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(was, h.Hud.Cfg.ShowZones, "and puts them back");
    }

    [NodeTest]
    static async Task Engine_dialogs_put_Cancel_first_and_the_brass_button_last_as_the_apps_own_questions_do(TestRunner r)
    {
        var dlg = new ConfirmationDialog { Title = "Order", OkButtonText = "Do it" };
        Ui.Open(r, dlg);
        await r.Frames(2);
        var buttons = dlg.GetOkButton().GetParent().GetChildren().OfType<Button>().Where(b => b.Visible).ToList();
        Check.That(buttons.IndexOf(dlg.GetCancelButton()) < buttons.IndexOf(dlg.GetOkButton()), "Cancel stands left of the brass button: " + string.Join(", ", buttons.Select(b => b.Text)));
        dlg.Hide();
        dlg.QueueFree();
        await r.Frames(2);
    }

    [NodeTest]
    static async Task Esc_closes_a_reading_window(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.S.Do(new SetBriefing { Text = "Hold the bridge." });
        BriefingWindow.Open(h.Hud, h.S);
        await r.Frames(3);
        var window = h.Hud.GetChildren().OfType<Window>().Last(w => w.Visible);
        window.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, true);
        await r.Frames(3);
        Check.That(!GodotObject.IsInstanceValid(window) || window.IsQueuedForDeletion() || !window.Visible, "the briefing window is gone");
    }

    [NodeTest]
    static async Task The_studios_menu_ends_in_the_way_out_as_the_tables_does(TestRunner r)
    {
        var rig = await StudioTests.Open(r);
        var anchor = new Control();
        rig.Studio.Root.AddChild(anchor);
        rig.Studio.Menu.Show(anchor);
        await r.Frames(2);
        var menu = WindowTests.Descendants(rig.Studio.Root).OfType<PopupMenu>().Last();
        Check.Equal("Leave the studio", menu.GetItemText(menu.ItemCount - 1), "the last row leaves the studio");
        menu.Hide();
        anchor.QueueFree();
        await r.Frames(2);
    }

    static PopupPanel Card(HudTests.Rig h) =>
        WindowTests.Descendants(h.Hud.Ctx.Root).OfType<PopupPanel>().FirstOrDefault(p => p.Visible) ?? throw new TestFailure("no right-click card is up");

    static Button? Row(PopupPanel card, string text) =>
        WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text == text));

    [NodeTest]
    static async Task Right_click_offers_Detach_beside_Attach_and_names_the_3D_switch_as_the_strip_does(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 2);
        h.S.Do(new Attach { Layer = U, Parent = "p1", Child = "p2" });
        h.Table.Selection.Set(new[] { "p2" });
        var node = h.Table.Pieces.NodeOf(U, "p2") ?? throw new TestFailure("the piece is on the table");
        h.Hud.Menus.Show(new Vector2(300, 300), node);
        await r.Frames(2);
        var detach = WindowTests.Descendants(Card(h)).OfType<Button>().FirstOrDefault(b => WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text.StartsWith("Detach from ", StringComparison.Ordinal)))
            ?? throw new TestFailure("no Detach row on an attached piece's card");
        detach.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(!(h.S.View.Find(U, "p1")!.Attached ?? new()).Contains("p2"), "Detach on the card lets the piece off its carrier");
        h.Table.Selection.Set(Array.Empty<string>());
        h.Hud.Menus.Show(new Vector2(300, 300), null);
        await r.Frames(2);
        Check.That(Row(Card(h), "3D table") != null && Row(Card(h), "Map view") == null, "the table's card calls the switch 3D table, whichever way it stands");
        Card(h).Hide();
    }
}
