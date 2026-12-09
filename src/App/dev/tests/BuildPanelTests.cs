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

static class BuildPanelTests
{
    const double Side = 40, MapScale = 0.02, TownReach = 5;
    const int TownSeed = 7;

    sealed record Opened(HudTests.Rig H, ReliefPanel Relief, Control Body, BuildPrefs Prefs)
    {
        public void Show(string mode, string place = BuiltKinds.Settlement)
        {
            Prefs.Do(mode);
            Prefs.Place = place;
            Relief.Rebuild();
        }

        public List<string> Rows => All<Label>(Body).Where(l => l.HasMeta(Ui.RowLabelMeta)).Select(l => l.Text).ToList();

        public List<string> Heads => All<Label>(Body).Where(l => l.HasMeta(Ui.HeaderMeta)).Select(l => l.GetMeta(Ui.HeaderMeta).AsString()).ToList();

        public OptionButton Culture => All<OptionButton>(Body)[0];

        public Button Named(string text) => All<Button>(Body).First(b => b.Text == text || All<Label>(b).Any(l => l.Text == text));

        public bool Has(string text) => All<Button>(Body).Any(b => b.Text == text);

        public string Faults => string.Join("; ", UiRuleTests.Problems(Body, "Build"));

        public void Type(string text)
        {
            var box = All<LineEdit>(Body).Last(entry => entry.GetParent() is GridContainer);
            box.Text = text;
            box.EmitSignal(LineEdit.SignalName.TextChanged, text);
        }

        public Control Field(string label) =>
            All<Label>(Body).Where(l => l.Text == label && l.HasMeta(Ui.RowLabelMeta) && l.GetParent() is GridContainer).Select(l => (Control)l.GetParent().GetChild(l.GetIndex() + 1)).First();

        public OptionButton Picker(string label) => (OptionButton)Field(label);

        public HSlider Slider(string label) => All<HSlider>(Field(label))[0];

        public Button Chip(string label, string text) => All<Button>(Field(label)).First(b => b.Text == text);

        public bool CultureLeads => All<GridContainer>(Body).FirstOrDefault(grid => grid.GetChild(0) is Label) is { } form && form.GetChild(0) is Label { Text: "Culture" } && form.GetChild(1) is OptionButton;
    }

    static List<T> All<T>(Node under) where T : Node => under.FindChildren("*", "", true, false).OfType<T>().ToList();

    static async Task<Opened> Open(TestRunner r, string[]? packs = null, Action<KTable.Core.PackageStore>? prepare = null)
    {
        var h = await HudTests.Host(r, pieces: 0, packs: packs, prepare: prepare);
        var flat = ReliefGrid.Flat(Side, Side);
        var (sha, _) = ReliefImport.Save(flat, h.S.Store.Root);
        h.S.Relief.Remember(sha, flat);
        h.S.Do(new AddSheet { Sheet = new SheetDef { Id = "g", Name = "Ground", Image = "", Package = UploadAsset.ReliefPackage, Size = new Size2(Side, Side), Relief = sha, Height = 1 } });
        h.S.Do(new SetCalibration { UnitsPerMeter = MapScale });
        await r.Frames(8);
        var prefs = h.Table.Settings.Build;
        (prefs.Mode, prefs.Place, prefs.Manner) = (BuildPrefs.Laying, BuiltKinds.Settlement, Manners.Id(Manners.Continental));
        h.Table.SetTool(Tool.Build);
        if (!h.Table.Rig.TopDown) h.Table.Rig.ToggleTopDown();
        h.Table.Rig.Frame(Coords.ToWorld(new Vec2(0, 0)), (float)Side);
        await r.Frames(2);
        var relief = h.Hud.Relief!;
        relief.Rebuild();
        return new Opened(h, relief, relief.Panel.Body, prefs);
    }

    [NodeTest]
    static async Task The_Build_panel_asks_the_Culture_first_on_each_page_it_decides(TestRunner r)
    {
        var p = await Open(r);
        Check.That(p.CultureLeads && p.Rows.SequenceEqual(["Culture", "Shape", "Houses", "Spread", "Order", "Walls", "Plan"]) && p.Has("Name it"), "a settlement: " + string.Join(", ", p.Rows));
        Check.That(p.Faults.Length == 0, p.Faults);
        p.Show(BuildPrefs.Things);
        Check.That(p.CultureLeads && p.Rows.SequenceEqual(["Culture", "From"]), "a building: " + string.Join(", ", p.Rows));
        Check.That(p.Faults.Length == 0, p.Faults);
        p.Show(BuildPrefs.Blocks);
        Check.That(p.Rows.Count == 0, "a block asks nothing: " + string.Join(", ", p.Rows));
        p.Show(BuildPrefs.Homes);
        Check.That(p.Rows.SequenceEqual(["Houses", "Size"]) && p.Faults.Length == 0, "the houses brush: " + string.Join(", ", p.Rows) + " " + p.Faults);
        p.Show(BuildPrefs.Grow);
        Check.That(p.Rows.SequenceEqual(["Outline", "Size"]) && p.Faults.Length == 0, "the outline brush: " + string.Join(", ", p.Rows) + " " + p.Faults);
        p.Show(BuildPrefs.Lamps);
        Check.That(p.Rows.SequenceEqual(["Lamps", "Size"]) && p.Faults.Length == 0, "the lamps brush: " + string.Join(", ", p.Rows) + " " + p.Faults);
        p.Show(BuildPrefs.Wealth);
        Check.That(p.Rows.SequenceEqual(["Wealth", "Size"]) && p.Faults.Length == 0, "the wealth brush: " + string.Join(", ", p.Rows) + " " + p.Faults);
        p.Show(BuildPrefs.Places, BuildPrefs.Redoubt);
        Check.That(p.CultureLeads && p.Rows.SequenceEqual(["Culture"]) && p.Heads.SequenceEqual(["Forts", "Works", "Fields", "Outworks"]), "a redoubt: " + string.Join(", ", p.Rows) + " under " + string.Join(", ", p.Heads));
        p.Prefs.Work = Works.Wall;
        p.Show(BuildPrefs.Works);
        Check.That(p.CultureLeads && p.Heads.SequenceEqual(["Forts", "Works", "Fields", "Towers"]) && p.Has("Ditch") && p.Faults.Length == 0, "a wall: " + string.Join(", ", p.Heads) + " " + p.Faults);
        p.Prefs.Work = Works.Hedge;
        p.Show(BuildPrefs.Works);
        Check.That(p.Heads.SequenceEqual(["Forts", "Works", "Fields"]) && !p.Has("Ditch"), "a hedge asks nothing more: " + string.Join(", ", p.Heads));
        p.Prefs.Work = "";
        p.Show(BuildPrefs.Details);
        Check.That(p.CultureLeads && p.Rows.SequenceEqual(["Culture", "Plots", "Buildings", "Fields", "Size"]), "details: " + string.Join(", ", p.Rows));
        p.Show(BuildPrefs.Roads);
        Check.That(p.CultureLeads && p.Faults.Length == 0, "a road is laid in the culture asked first: " + string.Join(", ", p.Rows) + " " + p.Faults);
        var modern = Json.Clone(p.H.S.View.Lighting);
        modern.MapStyle = MapStyles.Modern;
        p.H.S.Do(new SetLighting { Lighting = modern });
        await r.Frames(2);
        p.Show(BuildPrefs.Places, BuildPrefs.Redoubt);
        Check.That(p.CultureLeads && p.Rows.SequenceEqual(["Culture"]), "a battery has only its culture: " + string.Join(", ", p.Rows));
    }

    [NodeTest]
    static async Task The_Road_page_offers_every_line_of_every_age_the_later_and_modern_ones_under_their_marks(TestRunner r)
    {
        var p = await Open(r);
        p.Named("Road").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        var tips = All<Button>(p.Body).Select(b => b.TooltipText).ToList();
        Check.That(new[] { "A cart track", "A made main road", "A metalled motor road", "A railway line" }.All(tip => tips.Any(t => t.StartsWith(tip, StringComparison.Ordinal))),
            "track, chaussée, highway and railway are all offered on an 18th-century map");
        var marks = All<Label>(p.Body).Select(l => l.Text).ToList();
        Check.That(marks.Contains("Later") && marks.Contains("Modern"), "under their age marks: " + string.Join(", ", marks));
    }

    [NodeTest]
    static async Task Add_mix_at_the_foot_of_the_Culture_list_asks_the_mix_alone_and_Save_mix_lays_places_in_it(TestRunner r)
    {
        var p = await Open(r);
        int cultures = Manners.All.Count + Manners.Ages.Count;
        Check.That(p.Culture.ItemCount == cultures + 2 && p.Culture.GetItemText(p.Culture.ItemCount - 1) == "Add mix…", $"the Culture list ends with Add mix: {p.Culture.ItemCount} items");
        p.Culture.EmitSignal(OptionButton.SignalName.ItemSelected, p.Culture.ItemCount - 1);
        await r.Frames(2);
        Check.That(p.Rows.SequenceEqual(["Culture", "Built by", "Adorned by", "Quarter", "Name"]), "the mix is asked alone: " + string.Join(", ", p.Rows));
        Check.That(p.Culture.ItemCount == cultures, "a mix is made of any culture of any age");
        Check.That(p.Faults.Length == 0, p.Faults);
        p.Named("Country").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(p.Rows.Contains("Size") && !p.Rows.Contains("Built by"), "another page leaves the mix: " + string.Join(", ", p.Rows));
        p.Named("Town").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        p.Culture.EmitSignal(OptionButton.SignalName.ItemSelected, p.Culture.ItemCount - 1);
        await r.Frames(2);
        var builders = All<OptionButton>(p.Body)[1];
        builders.EmitSignal(OptionButton.SignalName.ItemSelected, Index(builders, "Northern"));
        await r.Frames(2);
        p.Type("March");
        p.Named("Save mix").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        var kept = p.H.S.View.Cultures?.SingleOrDefault();
        Check.That(kept is { Name: "March" } && !Manners.Parse(kept.Code).Pure && p.Prefs.Manner == kept.Code, $"the mix is kept in the scenario and chosen: {kept?.Code}, {p.Prefs.Manner}");
        Check.That(p.CultureLeads && p.Culture.GetItemText(p.Culture.Selected) == "March" && p.Rows.Contains("Houses"), "the tools are back with the mix on the Culture list");
        p.Named("Remove mix").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(p.H.S.View.Cultures is not { Count: > 0 } && !p.Has("Remove mix"), "Remove mix takes it off the list");
    }

    [NodeTest]
    static async Task A_picked_place_shows_its_Culture_first_and_who_built_and_adorned_it_under_Mix(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        var town = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0);
        p.H.S.Do(new LayBuilt { Thing = town });
        await r.Frames(2);
        p.Prefs.Do(BuildPrefs.Pick);
        var house = town.Parts.First(part => part.Class == "house");
        p.H.Table.Build.Press(BuiltGeometry.ToWorld(sheet, new SheetPoint(house.At[0], house.At[1])), false);
        p.H.Table.Build.Release();
        await r.Frames(2);
        p.Relief.Rebuild();
        Check.That(p.Rows.SequenceEqual(["Name", "Culture", "Houses", "Spread", "Order", "Plan", "Lives on", "Ravaged", "State", "Held by", "Coat", "Walls", "Built by", "Adorned by", "Quarter"]),
            "the picked town's rows: " + string.Join(", ", p.Rows));
        Check.That(p.Heads.SequenceEqual(["Life", "Wall", "Mix"]), "its sections: " + string.Join(", ", p.Heads));
        var builders = p.Picker("Built by");
        builders.EmitSignal(OptionButton.SignalName.ItemSelected, Index(builders, "Northern"));
        await r.Frames(3);
        p.Relief.Rebuild();
        Check.That(p.Rows.TakeLast(2).SequenceEqual(["Quarter", "Mix name"]) && p.Has("Keep mix") && !p.Has("Remove mix"), "a mixed place asks a name to keep its mix: " + string.Join(", ", p.Rows));
        Check.That(p.Faults.Length == 0, p.Faults);
        p.Type("March");
        p.Named("Keep mix").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(p.H.S.View.Cultures?.SingleOrDefault() is { Name: "March" } && p.Has("Remove mix") && !p.Has("Keep mix") && !p.Rows.Contains("Mix name"), "kept, it can be removed, worded as on the Culture list");
    }

    static bool Offers(Opened p, string tip) => All<Control>(p.Body).Any(c => c.TooltipText.StartsWith(tip, System.StringComparison.Ordinal));

    const int MostPickClicks = 3, MostSettleFrames = 60;

    [NodeTest]
    static async Task A_picked_bridge_offers_flags_or_planks_and_takes_the_one_chosen(TestRunner r)
    {
        var p = await Open(r);
        var build = p.H.Table.Build;
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        Spot At(double x, double y) => Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(x, y)));
        p.H.S.Do(new LayBuilt { Thing = new BuiltThing { Id = "w", Sheet = sheet.Id, Kind = BuiltKinds.Water, Parts = { BuiltSite.Line("river", [At(0, -15), At(0, 15)]) } } });
        await r.Frames(2);
        p.H.S.Do(new LayBuilt { Thing = BuiltRoads.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, [At(-10, 0), At(10, 0)], "road", false) });
        await r.Frames(2);
        BuiltPart Bridge() => p.H.S.View.Built.Single(b => b.Kind == BuiltKinds.Road).Parts.Single(Looks.Spans);
        Check.Equal(Looks.Flags, Bridge().Surface, "a Continental road crosses the river on a stone bridge");
        p.Prefs.Do(BuildPrefs.Pick);
        var middle = BuiltGeometry.ToWorld(sheet, new SheetPoint(Bridge().At[0], Bridge().At[1]));
        for (int click = 0; click < MostPickClicks && !(build.PickedLead is { } lead && Looks.Spans(lead)); click++)
        {
            build.Press(middle, false);
            build.Release();
            await r.Frames(2);
        }
        Check.That(build.PickedLead is { } picked && Looks.Spans(picked), "a click on the bridge picks it before the road and the river");
        p.Relief.Rebuild();
        var surface = p.Picker("Surface");
        Check.That(surface.ItemCount == Looks.Decks.Count && surface.GetItemText(0) == "Flags" && surface.GetItemText(1) == "Planks", "its Surface row offers Flags and Planks alone");
        Check.That(p.Faults.Length == 0, p.Faults);
        surface.EmitSignal(OptionButton.SignalName.ItemSelected, Index(surface, "Planks"));
        for (int i = 0; i < MostSettleFrames && Bridge().Surface != Looks.Planks; i++) await r.Frame();
        Check.Equal(Looks.Planks, Bridge().Surface, "Planks makes it a timber bridge");
    }

    [NodeTest]
    static async Task A_bridge_tower_stands_across_the_deck_clicked_and_a_castle_takes_towers_of_any_shape_and_height(TestRunner r)
    {
        var p = await Open(r);
        var build = p.H.Table.Build;
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        Spot At(double x, double y) => Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(x, y)));
        Vec2 World(Spot at) => BuiltGeometry.ToWorld(sheet, at.Stored);
        p.H.S.Do(new LayBuilt { Thing = new BuiltThing { Id = "w", Sheet = sheet.Id, Kind = BuiltKinds.Water, Parts = { BuiltSite.Line("river", [At(0, -15), At(0, 15)]) } } });
        await r.Frames(2);
        p.H.S.Do(new LayBuilt { Thing = BuiltRoads.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, [At(-10, 0), At(10, 0)], "road", false) });
        await r.Frames(2);
        BuiltThing Road() => p.H.S.View.Built.Single(b => b.Kind == BuiltKinds.Road);
        var bridge = Road().Parts.Single(Looks.Spans);
        p.Prefs.Do(BuildPrefs.Things);
        p.Prefs.Block = BuildTool.BridgeTowerId;
        Check.That(build.Hint().StartsWith("Click a bridge"), $"the hint line says where it goes: {build.Hint()}");
        build.Press(World(Spot.Of(BuiltGeometry.Points(bridge.At)[0])), false);
        build.Release();
        for (int i = 0; i < MostSettleFrames && !Road().Parts.Any(BuiltSite.Gateway); i++) await r.Frame();
        var gate = Road().Parts.Single(BuiltSite.Gateway);
        Check.That(gate.Kept && BuiltSite.DeckUnder(Road(), gate, p.H.S.View.BuiltPerMetre ?? 0) != null, "a click on the bridge stands the tower on its deck, as a part of its road");
        Check.That(build.PickedPart is { Class: "gatehouse" }, "and the tower is in hand");

        var site = BuildTool.Site(p.H.S, sheet);
        static bool Standing(BuiltPart t) => Looks.Towered(t) || t.Kind == PartKinds.Block && t.Class is "watchtower" or Castles.RoundTower;
        var laid = Defences.Lay(site, sheet.Id, Defences.Castle, At(12, 10), site.M(60), 3, 0, 0, 0);
        laid.Parts.RemoveAll(Standing);
        p.H.S.Do(new LayBuilt { Thing = laid });
        await r.Frames(2);
        BuiltThing Castle() => p.H.S.View.Built.Single(b => b.Kind == BuiltKinds.Fort);
        p.Prefs.Do(BuildPrefs.Pick);
        build.Press(World(BuiltThings.Round(Castle()).At), false);
        build.Release();
        await r.Frames(2);
        p.Relief.Rebuild();
        Check.That(build.Picked?.Id == Castle().Id && p.Has("Tower"), "a picked castle offers Tower");
        var wall = BuiltGeometry.Points(Castle().Parts.First(Walls.Circuit).At).Select(Spot.Of).ToList();
        var clear = (wall[0] + wall[1]) * 0.5;
        build.Arm(BuildTool.Tower);
        int was = Castle().Parts.Count;
        build.Press(World(clear), false);
        build.Release();
        for (int k = 0; k < MostSettleFrames && Castle().Parts.Count == was; k++) await r.Frame();
        var raised = Castle().Parts.FindIndex(t => Looks.Towered(t) && t.Kept);
        Check.That(raised >= 0 && Castle().Parts.Count == was + 1, "Tower raises a tower on the castle's wall where clicked");
        build.Arm(null);
        var on = World(BuiltSite.Round(Castle().Parts[raised]).At);
        for (int click = 0; click < MostPickClicks && !(build.PickedLead is { } lead && Looks.Towered(lead)); click++)
        {
            build.Press(on, false);
            build.Release();
            await r.Frames(2);
        }
        Check.That(build.PickedLead is { } tower && Looks.Towered(tower), "a click on the tower picks it");
        p.Relief.Rebuild();
        var shape = p.Picker("Shape");
        Check.That(shape.ItemCount == Looks.TowerShapes.Count + 1, $"its Shape row offers As built and {Looks.TowerShapes.Count} shapes");
        Check.That(p.Faults.Length == 0, p.Faults);
        shape.EmitSignal(OptionButton.SignalName.ItemSelected, Index(shape, "Log"));
        for (int i = 0; i < MostSettleFrames && Castle().Parts[raised].Roof != "log"; i++) await r.Frame();
        Check.Equal("log", Castle().Parts[raised].Roof, "Log makes it a log tower");
        p.Relief.Rebuild();
        var storeys = p.Picker("Storeys");
        storeys.EmitSignal(OptionButton.SignalName.ItemSelected, Index(storeys, "6"));
        for (int i = 0; i < MostSettleFrames && Castle().Parts[raised].Storeys != 6; i++) await r.Frame();
        Check.That(Castle().Parts[raised] is { Storeys: 6, Roof: "log" }, "6 storeys raises it and keeps its shape");
    }

    static void Crowds(Opened p, bool on)
    {
        var light = Json.Clone(p.H.S.View.Lighting);
        light.Crowds = on;
        p.H.S.Do(new SetLighting { Lighting = light });
    }

    [NodeTest]
    static async Task The_sidebar_offers_Crowds_only_while_crowds_are_on_and_its_panel_holds_the_tool_and_the_bottom_bar_none(TestRunner r)
    {
        var p = await Open(r);
        var hud = p.H.Hud;
        await r.Frames(2);
        Check.That(!hud.Strip.Buttons.ContainsKey(CrowdsPanel.Key), "with the crowds off the sidebar has no Crowds button");
        Crowds(p, true);
        await r.Frames(3);
        Check.That(hud.Strip.Buttons.TryGetValue(CrowdsPanel.Key, out var button), "with the crowds on the sidebar offers Crowds");
        button!.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        var panel = hud.Panels[CrowdsPanel.Key];
        Check.That(panel.Visible && p.H.Table.Tool == Tool.Crowds, "the Crowds button opens its panel with the Crowds tool in hand");
        var texts = panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().Select(l => l.Text).ToList();
        Check.That(texts.Contains("Pick") && texts.Contains("Pace") && texts.Contains(Ui.Spaced("Populace")), "the panel holds the tool's rows and the town pages: " + string.Join(", ", texts));
        var bar = hud.World!.Panel.FindChildren("*", nameof(BaseButton), true, false).OfType<BaseButton>();
        Check.That(!bar.OfType<MenuButton>().Any(m => m.Text.Contains("calling") || m.Text.StartsWith("Add")), "the bottom bar keeps no crowd controls");
        p.H.Table.SetTool(Tool.Select);
        await r.Frames(2);
        Check.That(!panel.Visible, "putting the tool down closes the panel");
        p.H.Table.SetTool(Tool.Crowds);
        await r.Frames(2);
        Check.That(panel.Visible, "taking the tool by its key opens the panel");
        Crowds(p, false);
        await r.Frames(3);
        Check.That(!panel.Visible && p.H.Table.Tool != Tool.Crowds && !hud.Strip.Buttons.ContainsKey(CrowdsPanel.Key), "switching the crowds off takes the button away and closes the panel");
    }

    [NodeTest]
    static async Task Crowds_show_only_when_switched_on_and_their_brushes_set_who_lives_and_where_none_go(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        var town = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0);
        p.H.S.Do(new LayBuilt { Thing = town });
        await r.Frames(3);
        var crowds = p.H.Table.Crowds;
        p.Show(BuildPrefs.Lamps);
        Check.That(crowds.People == 0 && !crowds.Root.Visible, "with crowds off nobody is drawn");
        Check.That(!Offers(p, "How many live"), "and the Build panel has no population brush");
        Crowds(p, true);
        await r.Frames(4);
        int all = crowds.People;
        Check.That(all > 0 && crowds.Root.Visible, $"switched on, the town has its people ({all})");
        Check.That(p.H.S.View.Crowds?.Peoples.ContainsKey("continental") == true, "the host keeps the nationality the town was dressed by");
        p.Show(BuildPrefs.Lamps);
        Check.That(Offers(p, "How many live") && Offers(p, "Crowds keep out"), "the population and keep clear brushes sit beside the lamps");
        p.Show(BuildPrefs.Peopled);
        Check.That(p.Rows.SequenceEqual(["Level", "Size"]), "the population brush: " + string.Join(", ", p.Rows));
        (p.Prefs.Level, p.Prefs.Brush) = (0, BuildPrefs.LargestBrush);
        p.H.Table.Build.Press(new Vec2(0, 0), false);
        p.H.Table.Build.Release();
        await r.Frames(25);
        Check.That(crowds.People < all, $"a stroke at nobody empties the houses under it ({all} then {crowds.People})");
        p.H.S.UndoLast();
        await r.Frames(25);
        Check.Equal(all, crowds.People, "and undo brings the same people back");
        p.Show(BuildPrefs.KeptClear);
        p.H.Table.Build.Press(new Vec2(0, 0), false);
        p.H.Table.Build.Release();
        await r.Frames(3);
        Check.Equal(1, p.H.S.View.Crowds?.Clear?.Count ?? 0, "a keep clear stroke is kept");
        Crowds(p, false);
        await r.Frames(3);
        Check.That(crowds.People == 0 && !crowds.Root.Visible, "switched off, the crowds leave no trace");
    }

    static Button? Row(Node root, string text) =>
        All<PopupPanel>(root).Where(p => p.Visible).SelectMany(p => All<Button>(p)).FirstOrDefault(b => All<Label>(b).Any(l => l.Text == text));

    [NodeTest]
    static async Task Crowd_people_picked_with_the_Crowds_tool_go_where_a_right_click_sends_them(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        p.H.S.Do(new LayBuilt { Thing = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0) });
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        for (int i = 0; i < 60 && crowds.Seen.Count < 5; i++)
        {
            p.H.S.Do(new AdvanceClock());
            await r.Frames(3);
        }
        Check.That(crowds.Seen.Count >= 5, $"people are out of doors ({crowds.Seen.Count})");
        p.H.Table.SetTool(Tool.Crowds);
        foreach (var seen in crowds.Seen.Take(5)) crowds.Picked.Add((seen.Town, seen.Person));
        var cam = p.H.Table.Rig.Cam;
        var market = Enumerable.Range(0, 16).Select(k => new Vec2(Math.Cos(k * 0.4) * TownReach * 1.6, Math.Sin(k * 0.4) * TownReach * 1.6))
            .MaxBy(v => crowds.Seen.Min(s => (Coords.FromWorld(s.At) - v).Length));
        p.H.Table.Rig.Frame(Coords.ToWorld(market), 1);
        await r.Frames(3);
        var screen = p.H.Table.Rig.Screen(Coords.ToWorld(market));
        Check.That(crowds.Tool.Right(true, screen, market) && crowds.Tool.Right(false, screen, market), "a right-click with people picked opens the crowd's menu");
        await r.Frames(2);
        var go = Row(p.H.Table.GetTree().Root, "Go to") ?? throw new TestFailure("the menu offers Go to over open ground");
        Check.That(Row(p.H.Table.GetTree().Root, "Gather") != null && Row(p.H.Table.GetTree().Root, "Halt") != null, "and Gather and Halt beside it");
        go.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        var order = p.H.S.View.Crowds?.Orders?.SingleOrDefault() ?? throw new TestFailure("the order is kept");
        Check.Equal(5, order.Count, "for the five picked");
        p.H.S.UndoLast();
        await r.Frames(3);
        Check.That(p.H.S.View.Crowds?.Orders is not { Count: > 0 }, "undo takes the order back");
        p.H.S.Do(new SetCrowdOrder { Order = order.Clone() });
        p.H.S.Do(new AdvanceClock());
        p.H.S.Do(new AdvanceClock());
        await r.Frames(3);
        float upm = (float)MapScale;
        var at = order.Members.SelectMany(m => m.Value.Select(id => crowds.Where(p.H.S.View, crowds.TownOf(m.Key), id, p.H.S.View.Clock.Seconds, upm).At)).ToList();
        Check.That(at.All(a => (a - market).Length < 20 * upm), "a turn later they stand round the place they were sent to");
        p.H.Table.SetTool(Tool.Select);
        Check.Equal(0, crowds.Picked.Count, "leaving the tool lets go of the people picked");
    }

    static async Task<CrowdLayer> Peopled(TestRunner r, Opened p)
    {
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        p.H.S.Do(new LayBuilt { Thing = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0) });
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        for (int i = 0; i < 60 && crowds.Seen.Count < 5; i++)
        {
            p.H.S.Do(new AdvanceClock());
            await r.Frames(3);
        }
        Check.That(crowds.Seen.Count >= 5, $"people are out of doors ({crowds.Seen.Count})");
        p.H.Table.SetTool(Tool.Crowds);
        return crowds;
    }

    [NodeTest]
    static async Task An_umpire_wears_a_crowd_person_as_a_piece_and_on_letting_go_they_walk_back_into_their_day(TestRunner r)
    {
        var p = await Open(r);
        var crowds = await Peopled(r, p);
        var who = crowds.Seen[0];
        crowds.Picked.Add((who.Town, who.Person));
        var key = CrowdPiece.Key(crowds.Roster(who.Town).Thing, who.Person);
        var screen = p.H.Table.Rig.Screen(who.At);
        Check.That(crowds.Tool.Right(true, screen, Coords.FromWorld(who.At)) && crowds.Tool.Right(false, screen, Coords.FromWorld(who.At)), "the menu opens on one person");
        await r.Frames(2);
        var take = Row(p.H.Table.GetTree().Root, "Take control") ?? throw new TestFailure("one person picked can be taken over");
        take.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(6);
        var piece = p.H.S.View.Layer(Layers.Umpire).SingleOrDefault(x => x.Crowd == key) ?? throw new TestFailure("the person became a piece");
        Check.That(piece.Def == CrowdPiece.DefId && piece.Look != null, "a crowd person piece wearing the person's look");
        await r.Seconds(1);
        Check.That(p.H.Table.Walk.InControl, "and the umpire walks in it");
        Check.That(p.H.Table.Pieces.NodeOf(Layers.Umpire, piece.Id)?.Model?.Mesh != null, "drawn from the look");
        Check.That(!crowds.Seen.Any(s => s.Town == who.Town && s.Person == who.Person), "the crowd no longer draws them");
        p.H.Table.Walk.LeaveControl();
        await r.Seconds(3.5);
        await r.Frames(3);
        Check.That(p.H.S.View.Layer(Layers.Umpire).All(x => x.Crowd != key), "let go, the piece is gone");
        Check.That(p.H.S.View.Crowds?.Orders?.Any(o => o.Do == CrowdCommands.Home && o.From != null) == true, "and they walk back into their day from where they stood");
    }

    [NodeTest]
    static async Task An_umpire_adds_a_mob_where_they_click_and_ordered_off_the_map_it_walks_away_and_is_gone(TestRunner r)
    {
        var p = await Open(r);
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        p.H.Table.SetTool(Tool.Crowds);
        crowds.Tool.Add(MadeMixes.Mob);
        Check.That(crowds.Tool.Resize(-1) && crowds.Tool.AddCount == 20, "the size steps down to twenty");
        var at = new Vec2(Side / 2 - 2, 0);
        var cam = p.H.Table.Rig.Cam;
        p.H.Table.Rig.Frame(Coords.ToWorld(at), 2);
        await r.Frames(3);
        var screen = p.H.Table.Rig.Screen(Coords.ToWorld(at));
        crowds.Tool.Press(screen, false, false);
        crowds.Tool.Release(screen, false);
        await r.Frames(6);
        var made = p.H.S.View.Crowds?.Made?.SingleOrDefault() ?? throw new TestFailure("a click makes the crowd");
        Check.Equal(20, made.Count, "of the size chosen");
        Check.Equal(20, crowds.Picked.Count, "and picks it, ready for orders");
        Check.Equal(20, crowds.Seen.Count(s => crowds.Roster(s.Town).Made), "they stand where they were placed");
        Check.That(crowds.Tool.Adding == null, "one click, one crowd");
        var open = new Vec2(Side / 2 - 6, 3);
        var spot = p.H.Table.Rig.Screen(Coords.ToWorld(open));
        Check.That(crowds.Tool.Right(true, spot, open) && crowds.Tool.Right(false, spot, open), "a right-click opens their menu");
        await r.Frames(2);
        var leave = Row(p.H.Table.GetTree().Root, "Leave the map") ?? throw new TestFailure("the menu offers Leave the map");
        Check.That(Row(p.H.Table.GetTree().Root, "Remove") != null, "and Remove");
        leave.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        p.H.S.Do(new AdvanceClock());
        p.H.S.Do(new AdvanceClock());
        for (int i = 0; i < 40 && p.H.S.View.Crowds?.Made != null; i++) await r.Frames(5);
        Check.That(p.H.S.View.Crowds?.Made == null && p.H.S.View.Crowds?.Orders == null, "off the map, the crowd and its order are gone");
    }

    [NodeTest]
    static async Task A_nationality_crafted_in_a_pack_lays_a_test_crowd_dressed_by_its_record(TestRunner r)
    {
        const string PackId = "user.saxons";
        var p = await Open(r, [PackId], store =>
        {
            var pack = new PackManifest { Id = PackId, Name = "Saxons" };
            var own = StudioNationalities.Copy(pack, "continental");
            own.Dyes = new() { [CrowdEntry.Poor] = ["#2e5e2e"], [CrowdEntry.Middle] = ["#2e5e2e"], [CrowdEntry.Rich] = ["#2e5e2e"] };
            Check.That(StudioNationalities.Problems(pack, own).Count == 0, "the copy holds together");
            System.IO.Directory.CreateDirectory(store.PackageDir(PackId));
            System.IO.File.WriteAllText(System.IO.Path.Combine(store.PackageDir(PackId), "pack.json"), Json.Serialize(pack));
        });
        Crowds(p, true);
        string id = StudioNationalities.IdFor(new PackManifest { Id = PackId }, "continental");
        p.H.S.Do(new SetMadeCrowd { Crowd = new MadeCrowd { Id = "m-test", Count = 30, Mix = MadeMixes.Townsfolk, Nationality = id, At = new Vec2(0, 0), Seed = 4 } });
        await r.Frames(6);
        var crowds = p.H.Table.Crowds;
        int ti = crowds.TownOf("m-test");
        Check.That(ti >= 0 && crowds.Roster(ti).People.Id == id, "the test crowd is of the crafted nationality");
        Check.That(p.H.S.View.Crowds?.Peoples.ContainsKey(id) == true, "and the table keeps its record");
        var greens = Enumerable.Range(0, 30).Count(i => crowds.LookOf(ti, i).Colours.ContainsValue("#2e5e2e"));
        Check.That(greens > 0, $"its dyes are the record's ({greens} of 30 in its green)");
    }

    static List<Button> Rows(Node root, string text) =>
        All<PopupPanel>(root).Where(p => p.Visible).SelectMany(p => All<Button>(p)).Where(b => All<Label>(b).Any(l => l.Text == text)).ToList();

    static async Task<(Opened P, CrowdLayer Crowds, int A, int B)> TwoCrowds(TestRunner r)
    {
        var p = await Open(r);
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        var view = p.H.S.View;
        MadeCrowd Made(string id, string mix, int count, Vec2 at) =>
            new() { Id = id, Name = id, Count = count, Mix = mix, Nationality = CrowdMade.NationalityAt(view, at), At = at, Seed = 3, Start = view.Clock.Seconds };
        p.H.S.Do(new SetMadeCrowd { Crowd = Made("m-a", MadeMixes.Soldiers, 8, new Vec2(0, 0)) });
        p.H.S.Do(new SetMadeCrowd { Crowd = Made("m-b", MadeMixes.Mob, 12, new Vec2(0.4, 0)) });
        p.H.Table.SetTool(Tool.Crowds);
        p.H.Table.Rig.Frame(Coords.ToWorld(new Vec2(0.2, 0)), 1);
        await r.Frames(6);
        int a = crowds.TownOf("m-a"), b = crowds.TownOf("m-b");
        Check.That(a >= 0 && b >= 0, "both crowds stand on the table");
        for (int i = 0; i < 8; i++) crowds.Picked.Add((a, i));
        return (p, crowds, a, b);
    }

    [NodeTest]
    static async Task Pieces_boxed_with_crowd_people_join_their_order_each_on_a_timed_order_to_its_place_while_orders_are_on(TestRunner r)
    {
        var (p, crowds, a, _) = await TwoCrowds(r);
        p.H.S.Do(new SpawnPiece { Layer = Layers.Umpire, Id = "c-joins", Def = CrowdPiece.DefId, Pos = new Vec2(0.2, -0.5), Look = CrowdWardrobe.Fresh() });
        await r.Frames(4);
        var node = p.H.Table.Pieces.NodeOf(Layers.Umpire, "c-joins") ?? throw new TestFailure("the piece stands on the table");
        async Task Box()
        {
            var at = p.H.Table.Rig.Screen(node.TablePosition());
            crowds.Tool.Press(at - new Vector2(8, 8), true, false);
            crowds.Tool.Motion(at + new Vector2(8, 8));
            crowds.Tool.Release(at + new Vector2(8, 8), true);
            await r.Frames(2);
        }
        await Box();
        Check.That(crowds.Tool.Pieces.Count == 0, "with Orders off a box round a piece leaves it out");
        p.H.S.Do(new AllowOrders { On = true });
        await r.Frames(2);
        await Box();
        Check.That(crowds.Tool.Pieces.Contains("c-joins") && crowds.Picked.Count == 8, $"with Orders on the piece joins the people picked ({crowds.Picked.Count})");
        var market = new Vec2(0.2, 0.8);
        var screen = p.H.Table.Rig.Screen(Coords.ToWorld(market));
        Check.That(crowds.Tool.Right(true, screen, market) && crowds.Tool.Right(false, screen, market), "a right-click opens the crowd's menu");
        await r.Frames(2);
        (Row(p.H.Table.GetTree().Root, "Go to") ?? throw new TestFailure("the menu offers Go to")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(4);
        var order = p.H.S.View.Crowds?.Orders?.SingleOrDefault() ?? throw new TestFailure("the order is kept");
        Check.That(order.Pieces is ["c-joins"] && order.Ranks == 9, "the order carries the piece after the eight people");
        var timed = p.H.S.View.Find(Layers.Umpire, "c-joins")!.Timed ?? throw new TestFailure("the piece goes on a timed order");
        Check.That((timed.End - market).Length < 20 * MapScale, "to its place round where the people go");
        float upm = (float)MapScale;
        var slots = order.Members[crowds.Roster(a).Thing].Select(i => CrowdOrders.Compile(order, i, order.Ranks, new Vec2(0, 0), 0, upm, market, (_, _) => null).Steps[^1].At);
        Check.That(slots.All(s => (s - timed.End).Length > 0.1 * MapScale), "a place of its own in the shape");
        Check.That(crowds.Tool.Right(true, screen, market) && crowds.Tool.Right(false, screen, market), "the menu opens again");
        await r.Frames(2);
        (Row(p.H.Table.GetTree().Root, "Gather") ?? throw new TestFailure("the menu offers Gather")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        (Row(p.H.Table.GetTree().Root, "Angry") ?? throw new TestFailure("Gather offers Angry")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(4);
        Check.Equal(RigMotion.Cheer, p.H.S.View.Find(Layers.Umpire, "c-joins")!.Act, "a rigged piece plays the order's act");
    }

    static async Task RightClick(TestRunner r, Opened p, CrowdLayer crowds, Vector3 at)
    {
        var screen = p.H.Table.Rig.Screen(at);
        var ground = Coords.FromWorld(at);
        Check.That(crowds.Tool.Right(true, screen, ground) && crowds.Tool.Right(false, screen, ground), "a right-click on the other crowd opens the menu");
        await r.Frames(2);
    }

    [NodeTest]
    static async Task The_menu_on_another_group_offers_block_escort_hold_and_release_and_on_a_fallen_person_heal(TestRunner r)
    {
        var (p, crowds, _, b) = await TwoCrowds(r);
        var root = p.H.Table.GetTree().Root;
        var them = crowds.Seen.First(s => s.Town == b);
        await RightClick(r, p, crowds, them.At);
        Check.That(new[] { "Block", "Escort", "Hold" }.All(n => Row(root, n) != null), "Block, Escort and Hold are offered against a group");
        Row(root, "Hold")!.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Rows(root, "Hold").Last().EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.Equal(12, p.H.S.View.Crowds?.Fates?.Values.Count(f => f.State == CrowdFates.Held && f.By != null) ?? 0, "all of them are held by the soldiers, the nearest first");
        await RightClick(r, p, crowds, them.At);
        var release = Row(root, "Release") ?? throw new TestFailure("the held can be released");
        release.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(p.H.S.View.Crowds?.Fates is not { Count: > 0 }, "released, they are nobody's");
        var key = CrowdPiece.Key("m-b", them.Person);
        p.H.S.Do(new SetCrowdFates { Fates = new() { [key] = new CrowdFate { State = CrowdFates.Down, At = p.H.S.View.Clock.Seconds } } });
        await r.Frames(3);
        await RightClick(r, p, crowds, crowds.Seen.First(s => s.Town == b && s.Person == them.Person).At);
        (Row(root, "Heal") ?? throw new TestFailure("a fallen person can be healed")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Rows(root, "Heal").Last().EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(p.H.S.View.Crowds?.Fates?[key].Until is { } rise && rise > p.H.S.View.Clock.Seconds, "healed, they rise when the minutes are up");
        Check.That(p.H.S.View.Crowds?.Orders?.Any(o => o.Act == RigMotion.Kneel) == true, "while the healers kneel by them");
    }

    [NodeTest]
    static async Task Far_from_the_table_s_middle_people_are_picked_where_they_are_drawn_and_the_nearest_have_faces(TestRunner r)
    {
        var p = await Open(r);
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        var at = new Vec2(12, -12);
        p.H.S.Do(new SetMadeCrowd { Crowd = new MadeCrowd { Id = "m-far", Count = 20, Mix = MadeMixes.Townsfolk, Nationality = CrowdMade.NationalityAt(p.H.S.View, at), At = at, Seed = 2 } });
        p.H.Table.SetTool(Tool.Crowds);
        if (p.H.Table.Rig.TopDown) p.H.Table.Rig.ToggleTopDown();
        p.H.Table.Rig.Frame(Coords.ToWorld(at), 0.3f);
        await r.Frames(8);
        for (int i = 0; i < 120 && crowds.Near == 0; i++) await r.Frames(1);
        try
        {
            Check.That(WorldShift.By != Vector3.Zero,$"the world is shifted under the camera ({WorldShift.By})");
            Check.That(crowds.Near > 0, "the people beside the camera are drawn whole");
            var one = crowds.Seen.First(s => crowds.Roster(s.Town).Thing == "m-far");
            var screen = p.H.Table.Rig.Screen(one.At);
            crowds.Tool.Press(screen, false, false);
            crowds.Tool.Release(screen, false);
            Check.That(crowds.Picked.Contains((one.Town, one.Person)), "a click picks the person drawn under it");
        }
        finally
        {
            p.H.Table.Rig.Frame(Coords.ToWorld(new Vec2(0, 0)), (float)Side);
            WorldShift.Set(Vector3.Zero);
            await r.Frames(2);
        }
    }

    [NodeTest]
    static async Task Follow_on_one_person_s_menu_keeps_the_camera_on_them_until_a_pan(TestRunner r)
    {
        var (p, crowds, a, _) = await TwoCrowds(r);
        crowds.Picked.Clear();
        crowds.Picked.Add((a, 0));
        var root = p.H.Table.GetTree().Root;
        var one = crowds.Seen.First(s => s.Town == a && s.Person == 0);
        var open = Coords.FromWorld(one.At) + new Vec2(0.2, 0.2);
        var screen = p.H.Table.Rig.Screen(Coords.ToWorld(open));
        Check.That(crowds.Tool.Right(true, screen, open) && crowds.Tool.Right(false, screen, open), "a right-click opens the menu of the one picked");
        await r.Frames(2);
        (Row(root, "Follow") ?? throw new TestFailure("one person picked can be followed")).EmitSignal(BaseButton.SignalName.Pressed);
        p.H.S.Do(new SetCrowdOrder { Order = new CrowdOrder { Id = "o-walk", Members = new() { ["m-a"] = [0] }, Do = CrowdCommands.GoTo, To = [new Vec2(4, 4)], Start = p.H.S.View.Clock.Seconds } });
        p.H.S.Do(new AdvanceClock());
        await r.Frames(8);
        var now = crowds.Seen.First(s => s.Town == a && s.Person == 0).At;
        var target = p.H.Table.Rig.Target;
        Check.That(crowds.Following && new Vector2(target.X - now.X, target.Z - now.Z).Length() < 0.05f, $"the camera keeps on them ({target} by {now})");
        p.H.Table.Rig.PanWorld(new Vector3(1, 0, 0));
        await r.Frames(3);
        Check.That(!crowds.Following, "a pan takes the camera back");
    }

    [NodeTest]
    static async Task A_crowd_told_to_kill_another_fells_the_number_stated_and_one_undo_takes_back_the_order_and_the_fallen(TestRunner r)
    {
        var (p, crowds, _, b) = await TwoCrowds(r);
        await RightClick(r, p, crowds, crowds.Seen.First(s => s.Town == b).At);
        var root = p.H.Table.GetTree().Root;
        var open = Row(root, "Kill") ?? throw new TestFailure("the menu offers Kill against them");
        Check.That(Row(root, "Brawl") != null && Row(root, "Seize") != null && Row(root, "Rout") != null, "beside Brawl, Seize and Rout");
        open.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Rows(root, "Kill").Last().EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.Equal(3, p.H.S.View.Crowds?.Fates?.Count ?? 0, "a quarter of them fall, the nearest first");
        Check.Equal(1, p.H.S.View.Crowds?.Orders?.Count ?? 0, "as the soldiers go at them");
        p.H.S.UndoLast();
        await r.Frames(3);
        Check.That(p.H.S.View.Crowds?.Fates == null && p.H.S.View.Crowds?.Orders == null, "one undo takes back the order and the fallen");
    }

    [NodeTest]
    static async Task The_agent_makes_a_crowd_orders_it_reads_the_groups_waits_for_them_and_states_what_befalls_them(TestRunner r)
    {
        Lighting.CrowdsOffered = true;
        try { await AgentWorksCrowds(r); }
        finally { Lighting.CrowdsOffered = false; }
    }

    [NodeTest]
    static async Task Until_crowds_are_offered_the_agent_has_no_crowds_tool_topic_or_switch(TestRunner r)
    {
        var p = await Open(r);
        var agent = new AgentEndpoint(new Settings()) { TableSession = () => p.H.S, TableHud = () => p.H.Hud };
        r.AddChild(agent);
        Check.That(!AgentGuide.Instructions.Contains("crowds") && !AgentGuide.HowTo(null, null).Contains("crowds:"), "the agent's guide names no crowds topic");
        var reply = await agent.Handle(AgentRecordTests.Call("crowds", "{}")) ?? "";
        Check.That(!reply.Contains("\"result\""), "the agent has no crowds tool: " + reply);
        await AgentRecordTests.Ask(agent, "set_light", """{"crowds":true}""");
        Check.That(!p.H.S.View.Lighting.Crowds, "set_light leaves the crowds off");
    }

    static async Task AgentWorksCrowds(TestRunner r)
    {
        var p = await Open(r);
        var agent = new AgentEndpoint(new Settings()) { TableSession = () => p.H.S, TableHud = () => p.H.Hud };
        r.AddChild(agent);
        var (off, said) = await AgentRecordTests.Ask(agent, "crowds", """{"action":"make","mix":"mob","count":12,"x":0,"z":0}""");
        Check.That(off && said.Contains("set_light crowds"), "with the crowds off it says how to turn them on: " + said);
        var (error, on) = await AgentRecordTests.Ask(agent, "set_light", """{"crowds":true}""");
        Check.That(!error && p.H.S.View.Lighting.Crowds, "set_light turns them on: " + on);
        var (_, made) = await AgentRecordTests.Ask(agent, "crowds", """{"action":"make","mix":"mob","count":12,"x":0,"z":0}""");
        var id = p.H.S.View.Crowds?.Made?.SingleOrDefault()?.Id ?? throw new TestFailure("the crowd is made: " + made);
        await r.Frames(4);
        var (_, given) = await AgentRecordTests.Ask(agent, "crowds", $$"""{"action":"order","id":"{{id}}","order":"goto","points":[[0.6,0]],"how":"run"}""");
        var order = p.H.S.View.Crowds?.Orders?.SingleOrDefault() ?? throw new TestFailure("the order is given: " + given);
        var (_, listed) = await AgentRecordTests.Ask(agent, "crowds", """{"action":"list"}""");
        Check.That(listed.Contains(order.Id) && listed.Contains(id), "list_crowds shows the crowd and its order: " + listed);
        p.H.S.Do(new AdvanceClock());
        var (_, waited) = await AgentRecordTests.Ask(agent, "wait_for", $$"""{"what":"crowd","id":"{{order.Id}}","seconds":5}""");
        Check.That(waited.Contains("all 12 are there"), "wait_for says when they are all there: " + waited);
        var (_, fell) = await AgentRecordTests.Ask(agent, "crowds", $$"""{"action":"fate","id":"{{id}}","count":3,"state":"dead"}""");
        Check.Equal(3, p.H.S.View.Crowds?.Fates?.Count ?? 0, "crowd_fates lays the stated dead: " + fell);
        Check.That(p.H.Net.Server!.Record.Any(e => e.Text.StartsWith("Mob · Go to", StringComparison.Ordinal)), "the order is in the umpires' record");
        Check.Equal(CrowdPaces.Run, order.Pace, "how sets its pace");
    }

    static async Task<(Opened P, SheetDef Sheet, int House)> PickedTown(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        var town = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0);
        p.H.S.Do(new LayBuilt { Thing = town });
        await r.Frames(2);
        p.Prefs.Do(BuildPrefs.Pick);
        int house = town.Parts.FindIndex(part => part.Class == "house");
        await Press(r, p, sheet, town.Parts[house]);
        return (p, sheet, house);
    }

    static async Task Press(TestRunner r, Opened p, SheetDef sheet, BuiltPart part)
    {
        p.H.Table.Build.Press(BuiltGeometry.ToWorld(sheet, new SheetPoint(part.At[0], part.At[1])), false);
        p.H.Table.Build.Release();
        await Settled(r, p);
    }

    static async Task Settled(TestRunner r, Opened p)
    {
        await r.Frames(3);
        p.Relief.Rebuild();
    }

    static BuiltThing Town(Opened p) => p.H.S.View.Built.Single();

    static int Index(OptionButton picker, string text) => Enumerable.Range(0, picker.ItemCount).First(i => picker.GetItemText(i) == text);

    [NodeTest]
    static async Task A_picked_town_and_building_show_what_the_place_is_as_laid_and_a_change_sets_it(TestRunner r)
    {
        var (p, sheet, house) = await PickedTown(r);
        var town = Town(p);
        double farming = PlaceZones.FarmingOf(town, town.Setting(BuiltThings.Scale, MapScale));
        Check.That(System.Math.Abs(p.Slider("Lives on").Value - farming) <= 0.05, $"Lives on shows the generator's share: {p.Slider("Lives on").Value} for {farming}");
        Check.That(p.Chip("State", "Peace").ButtonPressed && !p.Chip("State", "War").ButtonPressed, "an untouched town is at peace");
        Check.That(p.Picker("Held by").Text == Manners.Title(Manners.Of(town)), "it is held by its own culture: " + p.Picker("Held by").Text);
        Check.That(p.Faults.Length == 0, p.Faults);
        p.Chip("State", "War").EmitSignal(BaseButton.SignalName.Pressed);
        await Settled(r, p);
        Check.That(Town(p).Setting(PlaceZones.War, 0) >= 1 && p.Chip("State", "War").ButtonPressed, "War is stored and shown");
        p.Picker("Held by").EmitSignal(OptionButton.SignalName.ItemSelected, Index(p.Picker("Held by"), "Northern"));
        await Settled(r, p);
        Check.That(Town(p).Setting(PlaceZones.HeldBy, -1) == Manners.Northern && p.Picker("Held by").Text == "Northern", "Held by is stored and shown");
        All<Button>(p.Field("Coat"))[1].EmitSignal(BaseButton.SignalName.Pressed);
        await Settled(r, p);
        Check.That(Town(p).Settings.TryGetValue(PlaceZones.Coat, out double coat) && PlaceZones.CoatText(coat) == ColorChoices.All[1].Hex, "the coat is stored");
        await Press(r, p, sheet, Town(p).Parts[house]);
        Check.That(p.Rows.Contains("Wealth") && p.Picker("Culture").Text == Manners.Title(Manners.Of(town)) && p.Chip("Wealth", "Middling").ButtonPressed,
            "a picked house shows its culture and wealth as laid: " + string.Join(", ", p.Rows));
        p.Picker("Culture").EmitSignal(OptionButton.SignalName.ItemSelected, Index(p.Picker("Culture"), "Ottoman"));
        await Settled(r, p);
        p.Chip("Wealth", "Rich").EmitSignal(BaseButton.SignalName.Pressed);
        await Settled(r, p);
        var picked = Town(p).Parts[house];
        Check.That(picked is { Culture: "ottoman", Wealth: "rich", Kept: true }, $"the house keeps its own culture and wealth: {picked.Culture}, {picked.Wealth}");
        Check.That(p.Picker("Culture").Text == "Ottoman" && p.Chip("Wealth", "Rich").ButtonPressed && p.Faults.Length == 0, "and shows them " + p.Faults);
    }

    [NodeTest]
    static async Task A_town_s_culture_change_lays_it_again_in_one_undo(TestRunner r)
    {
        var (p, _, _) = await PickedTown(r);
        var before = Json.Serialize(Town(p));
        p.Picker("Culture").EmitSignal(OptionButton.SignalName.ItemSelected, Index(p.Picker("Culture"), "Northern"));
        await Settled(r, p);
        Check.That(Manners.Of(Town(p)) == Manners.Northern && Json.Serialize(Town(p)) != before, "the town is laid again in its new culture");
        p.H.S.UndoLast();
        await Settled(r, p);
        Check.That(Json.Serialize(Town(p)) == before, "one undo brings the town back as it was");
    }

    static BuiltPainter.Shape Drawn(Opened p, SheetDef sheet, int part)
    {
        var shapes = BuiltPainter.ShapesOf(Town(p), Ground.FullWidth(sheet), BuiltGeometry.FullHeight(sheet), (float)MapScale);
        Check.That(shapes.Count == Town(p).Parts.Count, "every part of the town is drawn");
        return shapes[part];
    }

    [NodeTest]
    static async Task A_house_s_wealth_redraws_it_on_the_map_and_raised_and_undo_draws_it_as_it_was(TestRunner r)
    {
        var (p, sheet, house) = await PickedTown(r);
        await Press(r, p, sheet, Town(p).Parts[house]);
        string style = p.H.S.View.Lighting.MapStyle;
        long laid = BuiltPainter.KeyOf(Town(p));
        var plain = RaisedLooks.Of(Drawn(p, sheet, house), style, HouseSideM, HouseLongM);
        p.Chip("Wealth", "Rich").EmitSignal(BaseButton.SignalName.Pressed);
        await Settled(r, p);
        var rich = Drawn(p, sheet, house);
        Check.That(rich.Class == "townhouse" && BuiltPainter.KeyOf(Town(p)) != laid, "a rich house is drawn as a town house: " + rich.Class);
        Check.That(RaisedLooks.Of(rich, style, HouseSideM, HouseLongM) != plain, "and raised as one");
        var at = BuiltGeometry.ToWorld(sheet, BuiltSite.Round(Town(p).Parts[house]).At.Stored);
        p.H.Table.Build.Zone.Brush([at], BrushReach, false);
        await Settled(r, p);
        Check.That(Drawn(p, sheet, house).Class == "house" && BuiltPainter.KeyOf(Town(p)) == laid, "brushed poorer it is a plain house again");
        p.H.Table.Build.Zone.Brush([at], BrushReach, false);
        await Settled(r, p);
        Check.That(Drawn(p, sheet, house).Class == "cottage" && RaisedLooks.Of(Drawn(p, sheet, house), style, HouseSideM, HouseLongM).Storeys == 1, "and poorer still a cottage of one storey");
        for (int undo = 0; undo < 3; undo++) p.H.S.UndoLast();
        await Settled(r, p);
        Check.That(Town(p).Parts[house].Wealth == null && BuiltPainter.KeyOf(Town(p)) == laid && RaisedLooks.Of(Drawn(p, sheet, house), style, HouseSideM, HouseLongM) == plain, "undone, it is drawn as laid");
    }

    const double BrushReach = 0.05;
    const float HouseSideM = 6, HouseLongM = 9;

    [NodeTest]
    static async Task A_plain_umpire_sees_what_a_place_is_but_cannot_change_it(TestRunner r)
    {
        var (p, sheet, house) = await PickedTown(r);
        p.H.S.Me.Role = Role.Umpire;
        await Settled(r, p);
        Check.That(p.Rows.Contains("State") && p.Chip("State", "War").Disabled && p.Picker("Held by").Disabled && !p.Slider("Lives on").Editable, "the rows are shown shut");
        Check.That(All<Button>(p.Field("Coat")).All(b => b.Disabled), "and the coat too");
        p.H.Table.Build.Zone.War(true);
        p.H.Table.Build.Zone.LivesOn(0);
        await Press(r, p, sheet, Town(p).Parts[house]);
        Check.That(p.Picker("Culture").Disabled && p.Chip("Wealth", "Rich").Disabled, "a house's rows are shut too");
        p.H.Table.Build.Zone.Wealth(WealthLevel.Rich);
        p.H.Table.Build.Zone.Culture("ottoman");
        await Settled(r, p);
        var town = Town(p);
        Check.That(town.Setting(PlaceZones.War, 0) == 0 && !town.Settings.ContainsKey(Settlements.Farming) && town.Parts[house] is { Culture: null, Wealth: null }, "nothing is set");
    }

    [NodeTest]
    static async Task A_town_has_traffic_by_day_and_a_rig_and_a_person_keep_their_orders_past_midnight(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        p.H.S.Do(new LayBuilt { Thing = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0) });
        long morning = p.H.S.View.Clock.Seconds / CrowdDay.Day * CrowdDay.Day + 10 * CalendarDef.SecondsInHour;
        p.H.S.Do(new SetClock { Turn = 0, Seconds = morning, TurnSeconds = 900 });
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        for (int i = 0; i < 300 && crowds.RigsSeen.Count == 0; i++) await r.Frames(1);
        Check.That(crowds.Rigs > 0 && crowds.RigsSeen.Count > 0, $"mid-morning the town has traffic ({crowds.Rigs} rigs out)");
        var seen = crowds.RigsSeen;
        var (at, town, rig) = seen.FirstOrDefault(s => seen.Count(o => (o.At - s.At).Length() < 1e-3f) == 1, seen[0]);
        var from = Coords.FromWorld(at);
        var members = new Dictionary<string, List<int>>();
        Check.Equal(1, crowds.AddRigsNear(members, from, 1e-3), "a cart, its team and its driver are one member of an order");
        var to = from + new Vec2(0.4, 0.1);
        p.H.S.Do(new SetCrowdOrder { Order = new CrowdOrder { Name = "Cart", Members = members, Do = CrowdCommands.GoTo, To = [to], Start = morning } });
        var walker = crowds.Seen[0];
        var stand = Coords.FromWorld(walker.At) + new Vec2(-0.3, 0.2);
        p.H.S.Do(new SetCrowdOrder { Order = new CrowdOrder { Name = "Walker", Members = crowds.MembersOf([(walker.Town, walker.Person)]), Do = CrowdCommands.GoTo, To = [stand], Start = morning } });
        double RigOff() => crowds.RigsSeen.Where(s => s.Town == town && s.Rig == rig).Select(s => (Coords.FromWorld(s.At) - to).Length).DefaultIfEmpty(double.MaxValue).Min();
        double WalkerOff() => crowds.Seen.Where(s => s.Town == walker.Town && s.Person == walker.Person).Select(s => (Coords.FromWorld(s.At) - stand).Length).DefaultIfEmpty(double.MaxValue).Min();
        p.H.S.Do(new SetClock { Turn = 0, Seconds = morning + 1800, TurnSeconds = 900 });
        await r.Frames(5);
        Check.That(RigOff() < 0.15 && WalkerOff() < 0.15, $"half an hour later the rig and the walker stand where they were sent ({RigOff():0.000} and {WalkerOff():0.000} units off)");
        p.H.S.Do(new SetClock { Turn = 0, Seconds = morning + 16 * CalendarDef.SecondsInHour, TurnSeconds = 900 });
        await r.Frames(5);
        Check.That(RigOff() < 0.15 && WalkerOff() < 0.15, $"past midnight both keep their orders ({RigOff():0.000} and {WalkerOff():0.000} units off)");
        Crowds(p, false);
    }

    [NodeTest]
    static async Task A_crowd_person_picked_speaks_from_the_Chat_log_with_a_bubble_over_them_and_scripts_on_the_host_find_them(TestRunner r)
    {
        var (p, crowds, a, _) = await TwoCrowds(r);
        crowds.Picked.Clear();
        crowds.Picked.Add((a, 0));
        var log = p.H.Hud.LogPanel;
        log.ShowPeople();
        await r.Frames(1);
        string name = crowds.Roster(a).Residents[0].Entry.Name;
        var to = log.Panel.FindChildren("*", nameof(OptionButton), true, false).OfType<OptionButton>().First(o => o.ItemCount >= 2 && o.GetItemText(1) == "Umpires");
        int at = Enumerable.Range(0, to.ItemCount).FirstOrDefault(i => to.GetItemText(i) == "Shout as " + name, -1);
        Check.That(at >= 0, "the Chat log offers to shout as the one person picked");
        to.Select(at);
        to.EmitSignal(OptionButton.SignalName.ItemSelected, at);
        var field = log.Panel.FindChildren("*", nameof(LineEdit), true, false).OfType<LineEdit>().First(f => f.MaxLength == Say.MostLength);
        field.Text = "Make way!";
        field.EmitSignal(LineEdit.SignalName.TextSubmitted, "Make way!");
        await r.Frames(3);
        var server = p.H.Net.Server ?? throw new TestFailure("the test table is hosted");
        Check.That(server.Log[^1] is Speak { Layer: CrowdPiece.Layer, Text: "Make way!", Loud: Earshot.Shout, Pos: not null } said && said.Name == name, "spoken as the person, placed where they stand");
        var bubbles = p.H.Table.GetTree().GetNodesInGroup(SpeechBubbles.GroupName);
        Check.Equal(1, bubbles.Count, "a bubble over them");
        var person = crowds.Person(a, 0) ?? throw new TestFailure("the person stands on the table");
        var over = ((Node3D)bubbles[0]).Position;
        var feet = Coords.ToWorld(person.At, crowds.HeightAt(a, person.At));
        Check.That(new Vector2(over.X - feet.X, over.Z - feet.Z).Length() < 0.01f && over.Y > feet.Y, "the bubble stands over the person");
        var answer = server.Request(p.H.S.Me.PeerId, new RunLua { Target = "", Code = "return #crowds.people{ town = 'm-a' } .. ' ' .. #crowds.made()" })
            .Select(o => o.Message).OfType<ScriptConsole>().SelectMany(c => c.Lines).LastOrDefault(l => l.Kind == "result")?.Text;
        Check.Equal("8 2", answer, "the host's scripts see the made crowds and who stands in them");
        Crowds(p, false);
    }

    [NodeTest]
    static async Task A_made_crowd_has_its_own_script_in_the_Script_window_and_its_people_speak_from_it(TestRunner r)
    {
        var (p, crowds, a, _) = await TwoCrowds(r);
        p.H.Hud.ShowScriptWindow(CrowdScript.Of("m-a"));
        await r.Frames(3);
        var window = p.H.Table.GetTree().Root.FindChildren("*", "Window", true, false).OfType<ScriptWindow>().Single();
        var list = window.FindChildren("*", nameof(ItemList), true, false).OfType<ItemList>().First();
        Check.That(Enumerable.Range(0, list.ItemCount).Any(i => list.GetItemText(i).StartsWith("m-a · made crowd", System.StringComparison.Ordinal)), "the made crowd has a row of its own");
        var code = window.FindChildren("*", nameof(CodeEdit), true, false).OfType<CodeEdit>().First(e => e.Editable);
        code.Text = "function on_turn() self.people()[1].speak('Forward!') end";
        window.FindChildren("*", nameof(Button), true, false).OfType<Button>().First(b => b.Text == "Save and reload").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(p.H.S.View.Crowds?.Scripts?.ContainsKey("m-a") == true, "the crowd keeps its script");
        p.H.S.Do(new AdvanceClock());
        await r.Frames(3);
        var server = p.H.Net.Server ?? throw new TestFailure("the test table is hosted");
        Check.That(server.Log.OfType<Speak>().LastOrDefault() is { Layer: CrowdPiece.Layer, Text: "Forward!" } said && said.Id.StartsWith("m-a:", System.StringComparison.Ordinal), "one of its people speaks on the turn");
        window.QueueFree();
        Crowds(p, false);
    }

    static async Task<(Opened P, CrowdLayer Crowds, string Town, CrowdsPanel Panel)> Peopled(TestRunner r)
    {
        var p = await Open(r);
        var sheet = p.H.S.View.Sheets.First(s => s.Id == "g");
        p.H.S.Do(new LayBuilt { Thing = Settlements.Lay(BuildTool.Site(p.H.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(0, 0))), TownReach, TownSeed, 1, 0, 0) });
        Crowds(p, true);
        var crowds = p.H.Table.Crowds;
        for (int i = 0; i < 60 && crowds.Seen.Count < 5; i++)
        {
            p.H.S.Do(new AdvanceClock());
            await r.Frames(3);
        }
        Check.That(crowds.Seen.Count >= 5, $"people are out of doors ({crowds.Seen.Count})");
        var panel = p.H.Hud.Crowds ?? throw new TestFailure("umpires have the Crowds panel");
        p.H.Hud.OpenPanel(CrowdsPanel.Key);
        await r.Frames(2);
        return (p, crowds, crowds.Roster(0).Thing, panel);
    }

    static Button Button(CrowdsPanel panel, string text) =>
        panel.Panel.FindChildren("*", nameof(Godot.Button), true, false).OfType<Button>().FirstOrDefault(b => b.Text == text && !b.IsQueuedForDeletion())
        ?? throw new TestFailure($"no {text} button");

    static OptionButton PickerWith(Control under, string item) =>
        under.FindChildren("*", nameof(OptionButton), true, false).OfType<OptionButton>().FirstOrDefault(o => Enumerable.Range(0, o.ItemCount).Any(i => o.GetItemText(i) == item))
        ?? throw new TestFailure($"no picker offers {item}");

    static void Pick(OptionButton picker, string item)
    {
        int at = Enumerable.Range(0, picker.ItemCount).First(i => picker.GetItemText(i) == item);
        picker.Select(at);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, at);
    }

    [NodeTest]
    static async Task The_Crowds_panel_puts_a_town_under_curfew_lists_what_is_in_force_and_finds_a_person(TestRunner r)
    {
        var (p, crowds, town, panel) = await Peopled(r);
        var other = Nationalities.Offered([]).First(n => n.Id != crowds.Roster(0).People.Id);
        Pick(PickerWith(panel.Panel, other.Name ?? other.Id), other.Name ?? other.Id);
        for (int i = 0; i < 10 && (crowds.TownOf(town) is not (>= 0 and var at) || crowds.Roster(at).People.Id != other.Id); i++) await r.Frames(3);
        Check.Equal(other.Id, crowds.Roster(crowds.TownOf(town)).People.Id, "the town's people are the nationality picked for it");
        Button(panel, "Curfew").EmitSignal(BaseButton.SignalName.Pressed);
        for (int i = 0; i < 10 && crowds.Watch.OutNow(town).Any(s => s.Calling != CrowdBaseline.Soldier); i++) await r.Frames(3);
        Check.Equal(CrowdTownSet.Curfew, p.H.S.View.Crowds?.Towns?.GetValueOrDefault(town)?.Day, "the town keeps its curfew");
        Check.That(crowds.Watch.OutNow(town).All(s => s.Calling == CrowdBaseline.Soldier), "only soldiers are out of doors");
        p.H.S.Do(new Undo());
        await r.Frames(3);
        panel.Show("In force");
        await r.Frames(1);
        var heads = panel.Panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().Select(l => l.Text).ToList();
        Check.That(heads.Contains(Ui.Spaced("Orders")) && heads.Contains(Ui.Spaced("Fates")) && heads.Contains(Ui.Spaced("Made crowds")), "In force lists orders, fates and made crowds");
        panel.Show("Find");
        await r.Frames(2);
        var who = crowds.Roster(0).Residents.First(e => e.Entry.Name.Length >= 3);
        var find = panel.Panel.FindChildren("*", nameof(LineEdit), true, false).OfType<LineEdit>().First(l => l.PlaceholderText == "Find");
        find.Text = who.Entry.Name;
        find.EmitSignal(LineEdit.SignalName.TextChanged, who.Entry.Name);
        await r.Frames(1);
        var hit = panel.Panel.FindChildren("*", nameof(Button), true, false).OfType<Button>().FirstOrDefault(b => b.Text.StartsWith(who.Entry.Name + " · ", StringComparison.Ordinal))
            ?? throw new TestFailure("the person is found by name");
        hit.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(1);
        Check.That(crowds.Picked.Count == 1 && p.H.Table.Tool == Tool.Crowds, "a found person is picked with the Crowds tool");
        Crowds(p, false);
    }

    [NodeTest]
    static async Task A_town_is_renamed_and_given_phrases_in_the_Crowds_panel_and_its_people_say_them(TestRunner r)
    {
        var (p, _, town, panel) = await Peopled(r);
        string was = CrowdScript.NameOf(p.H.S.View, town);
        var name = panel.Panel.FindChildren("*", nameof(LineEdit), true, false).OfType<LineEdit>().First(e => e.Text == was);
        name.Text = "Lindau";
        name.EmitSignal(LineEdit.SignalName.TextSubmitted, "Lindau");
        await r.Frames(3);
        Check.Equal("Lindau", p.H.S.View.Built.First(b => b.Id == town).Name, "the town takes its new name");
        Check.That(panel.Panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().Any(l => l.Text == "Lindau"), "the town's card shows its new name");
        panel.Panel.FindChildren("*", nameof(Button), true, false).OfType<Button>().First(b => b.TooltipText == "Add a phrase its people say").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        foreach (var phrase in new[] { "Fresh bread!", "Too dear." })
        {
            var fresh = panel.Panel.FindChildren("*", nameof(LineEdit), true, false).OfType<LineEdit>().Single(e => !e.IsQueuedForDeletion() && e.TooltipText == "A phrase its people say now and then");
            fresh.Text = phrase;
            fresh.EmitSignal(LineEdit.SignalName.TextSubmitted, phrase);
            await r.Frames(3);
        }
        Pick(PickerWith(panel.Panel, "every minute"), "every minute");
        await r.Frames(3);
        var talk = p.H.S.View.Crowds?.Towns?.GetValueOrDefault(town)?.Talk ?? throw new TestFailure("the town keeps its talk");
        Check.That(talk.Lines.SequenceEqual(new[] { "Fresh bread!", "Too dear." }) && talk.EveryMin == 1, "two phrases, said every minute: " + string.Join(" | ", talk.Lines));
        var server = p.H.Net.Server ?? throw new TestFailure("the test table is hosted");
        for (int i = 0; i < 20 && !server.Log.OfType<Speak>().Any(s => s.Layer == CrowdPiece.Layer); i++)
        {
            p.H.S.Do(new StepClock { Seconds = 30 });
            await r.Frames(3);
        }
        var said = server.Log.OfType<Speak>().LastOrDefault(s => s.Layer == CrowdPiece.Layer) ?? throw new TestFailure("someone says a phrase");
        Check.That(said.Text is "Fresh bread!" or "Too dear." && said.Id.StartsWith(town + ":", StringComparison.Ordinal), "one of the town's people says one of its phrases");
        Crowds(p, false);
    }

    [NodeTest]
    static async Task The_Crowds_panel_shows_a_nationality_as_a_tree_with_a_sample_person_and_Keep_sets_it_on_the_table(TestRunner r)
    {
        var (p, _, _, panel) = await Peopled(r);
        panel.Show("Nationalities");
        await r.Frames(3);
        var labels = panel.Panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().Select(l => l.Text).ToList();
        Check.That(labels.Contains("Skin") && labels.Contains("Faith") && labels.Contains("Holy day"), "who they are, their looks and their week come first");
        Button(panel, "Everything else…").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        var tree = panel.Panel.FindChildren("*", nameof(Tree), true, false).OfType<Tree>().Single();
        var rows = new List<string>();
        for (var item = tree.GetRoot().GetFirstChild(); item != null; item = item.GetNext()) rows.Add(item.GetText(0));
        Check.That(rows.Contains("Callings") && !rows.Contains("Skins"), "the rest of the record is a tree: " + string.Join(", ", rows));
        Check.That(panel.Panel.FindChildren("*", "SubViewportContainer", true, false).OfType<FigureTurntable>().Any(), "a sample person turns beside it");
        var server = p.H.Net.Server ?? throw new TestFailure("the test table is hosted");
        int before = server.Log.OfType<SetPeoples>().Count();
        Check.That(Button(panel, "Keep").Disabled, "Keep waits for a change");
        var monday = p.H.S.View.Clock.Cal.WeekDays[0];
        panel.Panel.FindChildren("*", nameof(Button), true, false).OfType<Button>().First(b => b.TooltipText == monday && !b.IsQueuedForDeletion()).EmitSignal(BaseButton.SignalName.Toggled, true);
        await r.Frames(3);
        Button(panel, "Keep").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(server.Log.OfType<SetPeoples>().Count() > before, "Keep sets the nationality on the table");
        Crowds(p, false);
    }

    [NodeTest]
    static async Task A_figure_dropped_from_the_Pieces_panel_onto_a_nationality_becomes_a_share_of_its_people(TestRunner r)
    {
        var (p, _, _, panel) = await Peopled(r);
        p.H.S.Store.RegisterDef(new PackManifest { Id = "testpack" }, new PieceDef { Id = "testpack.walker", Name = "Walker", Kind = "model", Rig = "rig" });
        panel.Show("Nationalities");
        await r.Frames(3);
        var zone = panel.Panel.FindChildren("*", nameof(VBoxContainer), true, false).OfType<VBoxContainer>().Single(v => v.TooltipText.StartsWith("Drag a figure here", StringComparison.Ordinal));
        var take = KindDrops.At(zone.GetGlobalRect().GetCenter()) ?? throw new TestFailure("the Figures section takes a piece dropped on it");
        take("testpack.walker");
        await r.Frames(3);
        Check.That(panel.Panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().Any(l => l.Text == "Walker"), "the figure has a row");
        Check.That(PickerWith(panel.Panel, "a quarter") != null, "a quarter of its people by default");
        var server = p.H.Net.Server ?? throw new TestFailure("the test table is hosted");
        Button(panel, "Keep").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(server.Log.OfType<SetPeoples>().LastOrDefault()?.Peoples.Values.Single()?.Kinds?.GetValueOrDefault("testpack.walker") == 0.25, "Keep sets it on the table as a quarter of its people");
        var again = panel.Panel.FindChildren("*", nameof(VBoxContainer), true, false).OfType<VBoxContainer>()
            .Single(v => v.TooltipText.StartsWith("Drag a figure here", StringComparison.Ordinal) && !v.IsQueuedForDeletion());
        KindDrops.At(again.GetGlobalRect().GetCenter())?.Invoke("testpack.flat");
        await r.Frames(2);
        Check.That(panel.Panel.FindChildren("*", nameof(Label), true, false).OfType<Label>().All(l => l.Text != "testpack.flat"), "a piece with no body is not taken as a figure");
        Crowds(p, false);
    }
}
