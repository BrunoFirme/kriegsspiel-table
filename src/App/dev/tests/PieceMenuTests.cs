using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class PieceMenuTests
{
    const string U = Layers.Umpire;
    static readonly Vector2 At = new(300, 300);

    static PopupPanel Card(HudTests.Rig h) =>
        WindowTests.Descendants(h.Hud.Ctx.Root).OfType<PopupPanel>().FirstOrDefault(p => p.Visible) ?? throw new TestFailure("no right-click card is up");

    static Button Row(PopupPanel card, string text) =>
        WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text == text))
        ?? throw new TestFailure($"no row reads {text}");

    static readonly string[] Everyday = { "Centre on it", "Rotate 180°", "Flip", "Lock", "Options", "Cut", "Copy", "Delete", "Properties…" };
    static readonly string[] OnTheOptionsPage = { "Flying", "Collision", "Holds pieces", "Carry stack", "Box-select", "Move distance", "Shadow", "Favourite" };

    static float Tall(PopupPanel card) => WindowTests.Descendants(card).OfType<ScrollContainer>().First().GetChild<Control>(0).GetCombinedMinimumSize().Y;

    [NodeTest]
    static async Task Centre_on_it_glides_the_view_onto_the_piece_and_keeps_the_zoom(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.S.Do(new MovePiece { Layer = U, Id = "p2", Pos = new Vec2(40, 25) });
        await r.Frames(3);
        float zoom = h.Table.Rig.Distance;
        var node = h.Table.Pieces.NodeOf(U, "p2") ?? throw new TestFailure("the piece is on the table");
        h.Table.Selection.Set(new[] { "p2" });
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        Row(Card(h), "Centre on it").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Seconds(2);
        var aim = Coords.ToWorld(new Vec2(40, 25));
        Check.That(new Vector2(h.Table.Rig.Target.X - aim.X, h.Table.Rig.Target.Z - aim.Z).Length() < 0.01f, $"the view is on the piece: {h.Table.Rig.Target} for {aim}");
        Check.That(Mathf.IsEqualApprox(h.Table.Rig.Distance, zoom, 0.01f), $"at the zoom it had: {zoom} then {h.Table.Rig.Distance}");
    }

    [NodeTest]
    static async Task Lock_on_the_card_pins_the_piece_and_the_card_then_offers_Unlock(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        Row(Card(h), "Lock").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(h.S.View.Find(U, "p1")!.Locked, "Lock pins the piece");
        h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
        await r.Frames(2);
        var card = Card(h);
        Check.That(Row(card, "Unlock").IsVisibleInTree() && !WindowTests.Descendants(card).OfType<Label>().Any(l => l.Text == "Lock"), "a locked piece's card offers Unlock in its place");
        Row(card, "Unlock").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(!h.S.View.Find(U, "p1")!.Locked, "Unlock frees it");
    }

    static Button PinOf(PopupPanel card, string key) =>
        WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => b.HasMeta(MenuCard.PinMeta) && b.GetMeta(MenuCard.PinMeta).AsString() == key && b.IsVisibleInTree())
        ?? throw new TestFailure($"no pin for {key} is in view");

    static bool InView(PopupPanel card, string text) =>
        WindowTests.Descendants(card).OfType<Button>().Any(b => b.IsVisibleInTree() && WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text == text));

    static Button Seen(PopupPanel card, string text) =>
        WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text == text))
        ?? throw new TestFailure($"no row in view reads {text}");

    [NodeTest]
    static async Task A_pinned_option_shows_on_the_first_page_beside_its_own_kind_and_unpinning_takes_it_back(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var pins = h.Hud.Ctx.Cfg.PinnedOptions;
        const string Turn = MenuCards.OptionKey + PieceOptions.NoTurn;
        try
        {
            pins.Clear();
            h.Table.Selection.Set(new[] { "p1" });
            var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
            h.Hud.Menus.Show(At, node);
            await r.Frames(2);
            Check.That(!InView(Card(h), MenuCards.LockRotation), "nothing is pinned to begin with");
            Row(Card(h), MenuCards.OptionsPage).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Check.Equal(MenuCard.PinTip, PinOf(Card(h), Turn).TooltipText, "an option not pinned offers the pin");
            const string Shadow = MenuCards.OptionKey + PieceOptions.NoShadow;
            static bool Lit(Button pin) => Mathf.IsEqualApprox(pin.Modulate.A, MenuCard.PinPinned);
            static bool Faint(Button pin) => Mathf.IsEqualApprox(pin.Modulate.A, MenuCard.PinAtRest);
            static bool Clear(Button pin) => Mathf.IsEqualApprox(pin.Modulate.A, MenuCard.PinPointedAt);
            float rest = MenuCard.PinAtRest, pointed = MenuCard.PinPointedAt, full = MenuCard.PinPinned;
            Check.That(rest > 0 && rest < 0.25f && pointed > 2 * rest && pointed < full, $"a pin is very faint at rest, clearer when pointed at, full when pinned: {rest}, {pointed}, {full}");
            Check.That(Faint(PinOf(Card(h), Turn)) && Faint(PinOf(Card(h), Shadow)) && Faint(PinOf(Card(h), MenuCards.SizesKey)), "at rest every pin is drawn very faintly");
            h.Hud.Menus.Shown!.PointAt(Seen(Card(h), MenuCards.LockRotation).GetGlobalRect().GetCenter());
            Check.That(Clear(PinOf(Card(h), Turn)) && Faint(PinOf(Card(h), Shadow)), "pointing at an option draws its pin clearly and leaves the others faint");
            h.Hud.Menus.Shown!.PointAt(Seen(Card(h), MenuCards.Sizes).GetGlobalRect().GetCenter());
            Check.That(Clear(PinOf(Card(h), MenuCards.SizesKey)) && Faint(PinOf(Card(h), Turn)), "Sizes takes a pin too, and the pin left behind goes faint again");
            PinOf(Card(h), Turn).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            var card = Card(h);
            Check.That(pins.Contains(Turn), "the pin is kept in the settings");
            Check.That(InView(card, MenuCards.LockRotation) && !InView(card, "Rotate 180°"), "the card stays on its Options page");
            Check.Equal(MenuCard.UnpinTip, PinOf(card, Turn).TooltipText, "and the option's pin now takes it off");
            Check.That(Lit(PinOf(card, Turn)) && Faint(PinOf(card, Shadow)), "a pinned option's pin is drawn in full");
            Check.That(!h.S.View.Find(U, "p1")!.NoTurn, "pinning does not set the option");
            PinOf(card, MenuCards.TintKey).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Card(h).Hide();
            await r.Frames(2);
            pins.Add(Shadow);
            h.Hud.Menus.Show(At, node);
            await r.Frames(3);
            card = Card(h);
            static float NameLeft(Node within, string name) => WindowTests.Descendants(within).OfType<Label>().First(l => l.IsVisibleInTree() && l.Text == name).GlobalPosition.X;
            float edge = NameLeft(Seen(card, "Lock"), "Lock");
            Check.That(Mathf.Abs(NameLeft(Seen(card, MenuCards.LockRotation), MenuCards.LockRotation) - edge) < 0.5f, "a pinned option's name starts where the card's other rows start");
            Check.That(Mathf.Abs(NameLeft(card, "Tint") - edge) < 0.5f, "and so does a pinned block's name");
            var shadow = Seen(card, "Shadow");
            var tick = WindowTests.Descendants(shadow).OfType<Label>().FirstOrDefault(l => l.Text == "✓");
            Check.That(tick != null && tick.GlobalPosition.X > NameLeft(shadow, "Shadow") && Mathf.Abs(NameLeft(shadow, "Shadow") - edge) < 0.5f, "a pinned tick starts at that edge too and carries its tick at its end");
            float locked = Seen(card, "Lock").GlobalPosition.Y, kept = Seen(card, MenuCards.LockRotation).GlobalPosition.Y, options = Seen(card, MenuCards.OptionsPage).GlobalPosition.Y;
            Check.That(locked < kept && kept < options, $"Lock rotation stands under Lock and above Options: {locked}, {kept}, {options}");
            float tint = PinOf(card, MenuCards.TintKey).GlobalPosition.Y, centre = Seen(card, "Centre on it").GlobalPosition.Y;
            Check.That(tint < centre, $"Tint stands under the description, above the actions: {tint}, {centre}");
            Check.That(Lit(PinOf(card, Turn)) && Lit(PinOf(card, MenuCards.TintKey)), "on the first page what is pinned shows its pin in full");
            Seen(card, MenuCards.LockRotation).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Check.That(h.S.View.Find(U, "p1")!.NoTurn, "the pinned tick sets the option from the first page");
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(3);
            Check.That(InView(Card(h), MenuCards.UnlockRotation) && !InView(Card(h), MenuCards.LockRotation), "set, the pinned row offers Unlock rotation, as Lock offers Unlock");
            h.Hud.Menus.Shown!.Open(MenuCards.OptionsPage);
            await r.Frames(3);
            Check.That(InView(Card(h), MenuCards.LockRotation) && !InView(Card(h), MenuCards.UnlockRotation), "on the Options page it stays a tick under its own name");
            Card(h).Hide();
            await r.Frames(2);
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(3);
            Seen(Card(h), MenuCards.UnlockRotation).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Check.That(!h.S.View.Find(U, "p1")!.NoTurn, "and Unlock rotation frees its turning again");
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(3);
            PinOf(Card(h), Turn).EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Check.That(!pins.Contains(Turn) && !InView(Card(h), MenuCards.LockRotation), "unpinned on the first page, it is on the Options page alone again");
        }
        finally
        {
            pins.Clear();
            h.Hud.Ctx.Cfg.Save();
        }
    }

    static List<(string Key, float Right)> PinEdges(PopupPanel card) =>
        WindowTests.Descendants(card).OfType<Button>().Where(b => b.HasMeta(MenuCard.PinMeta) && b.IsVisibleInTree())
            .Select(b => (b.GetMeta(MenuCard.PinMeta).AsString(), b.GetGlobalRect().End.X)).ToList();

    [NodeTest]
    static async Task Every_pin_on_the_card_stands_in_one_column(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var pins = h.Hud.Ctx.Cfg.PinnedOptions;
        const string Option = MenuCards.OptionKey, Shadow = Option + PieceOptions.NoShadow;
        string[] blocks = { MenuCards.TintKey, MenuCards.SizesKey, MenuCards.AltitudeKey };
        try
        {
            h.S.Do(new SetPieceOption { Layer = U, Id = "p1", Name = PieceOptions.Flies, Value = true });
            h.S.Do(new SetTint { Layer = U, Id = "p1", Value = "#C0392B" });
            h.Table.Selection.Set(new[] { "p1" });
            pins.Clear();
            pins.AddRange(blocks.Concat(new[] { Shadow, Option + PieceOptions.NoTurn, Option + PieceOptions.Flies }));
            await r.Frames(2);
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(3);
            void InOneColumn(string page, float at)
            {
                var edges = PinEdges(Card(h));
                foreach (var key in blocks) Check.That(edges.Any(e => e.Key == key), $"{key} has a pin on the {page}");
                var astray = edges.Where(e => blocks.Contains(e.Key) && Mathf.Abs(e.Right - at) > 0.5f).ToList();
                Check.That(astray.Count == 0, $"on the {page} the pins end at {at}, but {string.Join(", ", astray.Select(e => $"{e.Key} at {e.Right}"))}");
            }
            var first = PinEdges(Card(h));
            float edge = first.First(e => e.Key == Shadow).Right;
            Check.That(first.Where(e => e.Key.StartsWith(Option, StringComparison.Ordinal)).All(e => Mathf.Abs(e.Right - edge) < 0.5f), "the pinned rows' own pins end at one edge");
            InOneColumn("first page", edge);
            h.Hud.Menus.Shown!.Open(MenuCards.OptionsPage);
            await r.Frames(3);
            InOneColumn("Options page", PinEdges(Card(h)).Where(e => e.Key.StartsWith(Option, StringComparison.Ordinal)).Max(e => e.Right));
            foreach (var pin in WindowTests.Descendants(Card(h)).OfType<Button>().Where(b => b.HasMeta(MenuCard.PinMeta) && b.IsVisibleInTree() && b.GetParent() is Button))
            {
                var row = pin.GetParent<Button>();
                Check.That(row.GetGlobalRect().Grow(0.5f).Encloses(pin.GetGlobalRect()), $"the pin of {pin.GetMeta(MenuCard.PinMeta)} keeps inside its row");
                var name = WindowTests.Descendants(row).OfType<Label>().First(l => l.SizeFlagsHorizontal == Control.SizeFlags.ExpandFill);
                float needs = name.GetThemeFont("font").GetStringSize(name.Text, HorizontalAlignment.Left, -1, name.GetThemeFontSize("font_size")).X;
                Check.That(needs <= name.Size.X + 0.5f, $"{name.Text} reads whole beside its pin: it needs {needs} and has {name.Size.X}");
            }
        }
        finally
        {
            pins.Clear();
            h.Hud.Ctx.Cfg.Save();
        }
    }

    [NodeTest]
    static async Task The_piece_card_keeps_the_everyday_rows_and_turns_to_an_options_page_for_the_rest(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        var card = Card(h);
        var size = Fmt.Footprint(node.Footprint.X, node.Footprint.Y, h.S.View);
        Check.That(size.Contains(" × ", StringComparison.Ordinal) && Reads(card, size), "beside its name the card says how big the piece is: " + size);
        foreach (var row in Everyday) Check.That(Row(card, row).IsVisibleInTree(), $"{row} is on the card");
        foreach (var tick in OnTheOptionsPage) Check.That(!Row(card, tick).IsVisibleInTree(), $"{tick} waits on the Options page");
        Check.That(WindowTests.Descendants(card).OfType<LineEdit>().Count(e => e.IsVisibleInTree()) == 1 && WindowTests.Descendants(card).OfType<TextEdit>().Count(e => e.IsVisibleInTree()) == 1,
            "the label and description sit on the card");
        float main = Tall(card);
        Row(card, "Options").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(card.Visible && !Row(card, "Rotate 180°").IsVisibleInTree(), "Options turns the same card to its page");
        foreach (var tick in OnTheOptionsPage)
            Check.That(Row(card, tick).IsVisibleInTree() && Row(card, tick).TooltipText.Length > 0, $"{tick} is on the page and says what it does on hover");
        var flying = Row(card, "Flying");
        var collision = Row(card, "Collision");
        Check.That(flying.GetParent() is GridContainer && collision.GetParent() == flying.GetParent(), "the ticks share one grid");
        Check.That(Mathf.IsEqualApprox(flying.Position.Y, collision.Position.Y) && collision.Position.X > flying.Position.X, $"two to a row: {flying.Position} and {collision.Position}");
        Row(card, "‹  Options").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(3);
        Check.That(Row(card, "Rotate 180°").IsVisibleInTree() && !flying.IsVisibleInTree(), "the back row turns it back");
        Check.That(Mathf.IsEqualApprox(Tall(card), main), $"to the card as it was: {main} then {Tall(card)}");
        card.Hide();
    }

    [NodeTest]
    static async Task The_label_and_description_typed_on_the_card_land_on_the_piece(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        var card = Card(h);
        var box = WindowTests.Descendants(card).OfType<LineEdit>().Single();
        Check.Equal((node.Def?.Name, ""), (box.PlaceholderText, box.Text), "the card's head is the label box, showing the kind's name while it has no label");
        float Fill() => ((StyleBoxFlat)box.GetThemeStylebox("normal")).BgColor.A;
        float resting = Fill();
        box.EmitSignal(Control.SignalName.MouseEntered);
        float hovered = Fill();
        box.EmitSignal(Control.SignalName.MouseExited);
        Check.That(resting > 0 && hovered > resting && Mathf.IsEqualApprox(Fill(), resting), $"the head reads as a box at rest and lifts on hover: {resting}, {hovered}, {Fill()}");
        box.Text = "3rd Battalion";
        box.EmitSignal(LineEdit.SignalName.TextSubmitted, box.Text);
        await r.Frames(2);
        Check.Equal("3rd Battalion", h.S.View.Find(U, "p1")!.Label, "Enter in the label box names the piece");
        Check.That(!GodotObject.IsInstanceValid(card) || !card.Visible, "and closes the card");
        h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
        await r.Frames(2);
        card = Card(h);
        Check.Equal("3rd Battalion", WindowTests.Descendants(card).OfType<LineEdit>().Single().Text, "the card shows the label it has");
        WindowTests.Descendants(card).OfType<TextEdit>().Single().Text = "Held in reserve";
        card.Hide();
        await r.Frames(2);
        Check.Equal("Held in reserve", h.S.View.Find(U, "p1")!.Note, "closing the card keeps the description typed");
    }

    [NodeTest]
    static async Task A_label_or_description_typed_for_several_pieces_is_asked_about_with_their_number_and_lands_on_them_all_as_one_undo(TestRunner r)
    {
        const int Settle = 4;
        var h = await HudTests.Host(r, pieces: 3);
        string[] ids = ["p1", "p2", "p3"];
        h.S.Do(new SetLabel { Layer = U, Id = "p1", Value = "Old" });
        await r.Frames(2);
        h.Table.Selection.Set(ids);
        string?[] Labels() => ids.Select(id => h.S.View.Find(U, id)!.Label).ToArray();
        IEnumerable<Node> Everything() => WindowTests.Descendants(r.GetTree().Root);
        Button? Asking(string text) => Everything().OfType<ConfirmationDialog>().Where(d => d.Visible).Select(d => d.GetOkButton()).FirstOrDefault(b => b.Text == text);
        bool Reads(string title, string? told = null) => Everything().OfType<ConfirmationDialog>().Any(d => d.Visible && d.Title == title && (told == null || d.DialogText == told));
        async Task<PopupPanel> Opened()
        {
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(2);
            return Card(h);
        }
        LineEdit Box(PopupPanel on) => WindowTests.Descendants(on).OfType<LineEdit>().Single(e => e.IsVisibleInTree());

        var card = await Opened();
        Check.Equal(("", "3 pieces"), (Box(card).Text, Box(card).PlaceholderText), "pieces labelled apart show an empty label box that counts them");
        card.Hide();
        await r.Frames(Settle);
        Check.That(Asking("Label") == null && Asking("Clear") == null, "nothing typed, nothing asked");

        card = await Opened();
        Box(card).Text = "2nd Brigade";
        Box(card).EmitSignal(LineEdit.SignalName.TextSubmitted, "2nd Brigade");
        await r.Frames(Settle);
        Check.That(Labels().SequenceEqual(new[] { "Old", null, null }), "nothing changes before the answer");
        Check.That(Reads("Label 3 pieces", "2nd Brigade"), "the question says how many pieces it labels and with what");
        (Asking("Label") ?? throw new TestFailure("the card asks before labelling several pieces")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(Labels().All(l => l == "2nd Brigade"), "the label lands on every picked piece: " + string.Join(", ", Labels()));
        h.S.UndoLast();
        await r.Frames(Settle);
        Check.That(Labels().SequenceEqual(new[] { "Old", null, null }), "one undo takes it back from them all: " + string.Join(", ", Labels()));

        h.S.Do(new SetLabel { Layer = U, Id = "p1", Value = "" });
        h.S.Do(new SetLabel { Layer = U, Id = "p2", Value = "Guard" });
        h.S.Do(new SetLabel { Layer = U, Id = "p3", Value = "Guard" });
        await r.Frames(2);
        card = await Opened();
        Box(card).Text = "Guard";
        WindowTests.Descendants(card).OfType<TextEdit>().Single().Text = "Held in reserve";
        card.Hide();
        await r.Frames(Settle);
        Check.That(Reads("Label and describe 3 pieces"), "a label one piece lacks and a description for all three is asked as one change");
        (Asking("Change") ?? throw new TestFailure("label and description are asked about together")).EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(Labels().All(l => l == "Guard") && ids.All(id => h.S.View.Find(U, id)!.Note == "Held in reserve"), "both land on all three");

        card = await Opened();
        Check.Equal("Guard", Box(card).Text, "a label they share shows in the box");
        Box(card).Text = "";
        card.Hide();
        await r.Frames(Settle);
        Check.That(Reads("Clear the label of 3 pieces") && Asking("Clear") != null, "emptying the box asks to clear the label");
    }

    static void Tap(Key key, char ch = '\0')
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = ch, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = ch, Pressed = false });
    }

    [NodeTest]
    static async Task Esc_closes_the_card_and_drops_the_label_and_description_typed(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.S.Do(new SetLabel { Layer = U, Id = "p1", Value = "Kept" });
        h.Table.Selection.Set(new[] { "p1" });
        h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
        await r.Frames(2);
        var card = Card(h);
        var box = WindowTests.Descendants(card).OfType<LineEdit>().Single();
        WindowTests.Descendants(card).OfType<TextEdit>().Single().Text = "Dropped";
        box.GrabFocus();
        box.Text = "Typed";
        Tap(Key.Escape);
        await r.Frames(3);
        Check.That(!GodotObject.IsInstanceValid(card) || !card.Visible, "Esc closes the card");
        Check.Equal("Kept", h.S.View.Find(U, "p1")!.Label, "the label stays as it was");
        Check.Equal(null, h.S.View.Find(U, "p1")!.Note, "and no description is set");
    }

    [NodeTest]
    static async Task Deleting_from_the_card_after_typing_sends_nothing_for_the_piece_gone(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var errors = new List<string>();
        h.S.Error += errors.Add;
        try
        {
            h.Table.Selection.Set(new[] { "p1" });
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
            await r.Frames(2);
            var card = Card(h);
            WindowTests.Descendants(card).OfType<LineEdit>().Single().Text = "Gone soon";
            WindowTests.Descendants(card).OfType<TextEdit>().Single().Text = "Gone too";
            Row(card, "Delete").EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(3);
            Check.That(h.S.View.Find(U, "p1") == null, "Delete takes the piece away");
            Check.That(errors.Count == 0, "and nothing refused is reported: " + string.Join(" | ", errors));
        }
        finally { h.S.Error -= errors.Add; }
    }

    [NodeTest]
    static async Task Keys_typed_in_the_card_fields_never_reach_the_piece(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var before = h.S.View.Find(U, "p1")!;
        var (rot, scale, pos) = (before.RotDeg, before.Scale, before.Pos);
        h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "p1"));
        await r.Frames(2);
        var card = Card(h);
        var box = WindowTests.Descendants(card).OfType<LineEdit>().Single();
        var note = WindowTests.Descendants(card).OfType<TextEdit>().Single();
        foreach (var field in new Control[] { box, note })
        {
            field.GrabFocus();
            await r.Frames(1);
            foreach (var (key, ch) in new[] { (Key.Q, 'q'), (Key.E, 'e'), (Key.Equal, '='), (Key.Minus, '-'), (Key.Bracketleft, '['), (Key.Bracketright, ']') }) Tap(key, ch);
            Tap(Key.Backspace);
            Tap(Key.Left);
            Tap(Key.Delete);
            await r.Frames(2);
        }
        var after = h.S.View.Find(U, "p1");
        Check.That(after != null, "Del and Backspace in a field never delete the piece");
        Check.Equal((rot, scale, pos), (after!.RotDeg, after.Scale, after.Pos), "Q/E, = −, [ ] never turn, size or step it");
        Check.Equal("qe=-", box.Text, "the keys went into the label");
        Check.Equal("qe=-", note.Text, "and into the description");
        card.Hide();
    }

    static bool Reads(PopupPanel card, string text) => WindowTests.Descendants(card).OfType<Label>().Any(l => l.Text == text);

    static async Task<PopupPanel> OptionsOf(TestRunner r, HudTests.Rig h, PieceNode node)
    {
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        var card = Card(h);
        Row(card, "Options").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        return card;
    }

    [NodeTest]
    static async Task The_piece_card_offers_snapping_only_over_a_grid_and_a_tick_for_the_shadow(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
        h.S.Do(new SetGrid { Grid = new GridDef { Kind = "none" } });
        await r.Frames(2);
        var card = await OptionsOf(r, h, node);
        Check.That(!Reads(card, "Snap to grid"), "with no grid there is no snapping to offer");
        Row(card, "Shadow").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.That(h.S.View.Find(U, "p1")!.NoShadow, "unticked, the piece casts no shadow");
        if (GodotObject.IsInstanceValid(card)) card.Hide();
        h.S.Do(new SetGrid { Grid = new GridDef { Kind = "square", Pitch = 10 } });
        await r.Frames(2);
        card = await OptionsOf(r, h, node);
        Check.That(Row(card, "Snap to grid").IsVisibleInTree(), "over a grid each piece has its own snapping");
        Row(card, "Snap to grid").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(true, h.S.View.Find(U, "p1")!.Snaps, "on a grid that does not snap, the tick makes this piece snap");
        if (GodotObject.IsInstanceValid(card)) card.Hide();
    }

    static async Task<PopupPanel> CardOf(TestRunner r, HudTests.Rig h, PieceNode node)
    {
        h.Hud.Menus.Show(At, node);
        await r.Frames(2);
        return Card(h);
    }

    static void Close(PopupPanel card)
    {
        if (GodotObject.IsInstanceValid(card)) card.Hide();
    }

    static bool Shows(PopupPanel card, string text) => WindowTests.Descendants(card).OfType<Label>().Any(l => l.Text == text && l.IsVisibleInTree());

    [NodeTest]
    static async Task A_unit_s_card_offers_taking_control_and_directing_only_once_someone_is_at_the_table_in_person(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.Table.Selection.Set(new[] { "p1" });
        var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
        var card = await CardOf(r, h, node);
        Check.That(!Shows(card, "Take control"), "on a plain table a unit's card has no Take control to misclick");
        Close(card);
        card = await OptionsOf(r, h, node);
        Check.That(Shows(card, "Take control"), "it waits on the Options page");
        Check.That(!Reads(card, Ui.Spaced("Directed by")), "with no directing there");
        Close(card);
        h.S.OnPeers(new PeerList { Peers = [.. h.S.Peers, new PeerInfo { PeerId = 5, Name = "Ann", Role = Role.Player }] });
        await r.Frames(2);
        card = await CardOf(r, h, node);
        Check.That(Shows(card, "Take control") && Shows(card, "Assign to Ann"), "with a player at the table the unit can be taken or given from the card");
        Close(card);
        card = await OptionsOf(r, h, node);
        Check.That(!Shows(card, "Take control"), "and the Options page no longer repeats it");
        Check.That(Reads(card, Ui.Spaced("Directed by")), "and directed");
        Close(card);
    }

    static void LifeSized(PackageStore store) =>
        store.RegisterDef(new PackManifest { Id = "test", Name = "Test" }, new PieceDef { Id = "figure", Name = "Figure", Tags = new() { PieceDef.LifeSizeTag } });

    [NodeTest]
    static async Task A_life_size_figure_s_card_offers_taking_control_on_any_table(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, prepare: LifeSized);
        h.S.Do(new SpawnPiece { Layer = U, Def = "figure", Id = "f1", Pos = new Vec2(0, 0) });
        await r.Frames(3);
        h.Table.Selection.Set(new[] { "f1" });
        var card = await CardOf(r, h, h.Table.Pieces.NodeOf(U, "f1") ?? throw new TestFailure("the figure is on the table"));
        Check.That(Reads(card, "Take control"), "a life-size figure can be walked with no player at the table");
        Close(card);
    }

    const int Least = 0, Most = 7, Start = 6;

    static void Counted(PackageStore store) =>
        store.RegisterDef(new PackManifest { Id = "test", Name = "Test" },
            new PieceDef { Id = "counted", Name = "Counted", Counters = new() { new CounterDef { Name = "Strength", Min = Least, Max = Most, Default = Start } } });

    [NodeTest]
    static async Task A_counter_steps_up_and_down_on_one_row_while_the_card_stays_up(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, prepare: Counted);
        h.S.Do(new SpawnPiece { Layer = U, Def = "counted", Id = "c1", Pos = new Vec2(0, 0) });
        await r.Frames(3);
        h.Table.Selection.Set(new[] { "c1" });
        h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, "c1") ?? throw new TestFailure("the counted piece is on the table"));
        await r.Frames(2);
        var card = Card(h);
        Button Step(string tip) => WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => b.TooltipText == tip) ?? throw new TestFailure($"no {tip} button");
        int Value() => h.S.View.Find(U, "c1")!.Counters.GetValueOrDefault("Strength", Start);
        Check.That(Reads(card, "Strength") && Reads(card, Start.ToString()), "one row names the counter and its value");
        Step("Strength +1").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(Most, Value(), "+ raises it");
        Check.That(card.Visible && Step("Strength +1").Disabled && Reads(card, Most.ToString()), "the card stays up, shows the new value and + stops at the top");
        Step("Strength −1").EmitSignal(BaseButton.SignalName.Pressed);
        Step("Strength −1").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(2);
        Check.Equal(Start - 1, Value(), "− lowers it, a step a press");
        card.Hide();
    }

    [NodeTest]
    static async Task A_flying_piece_s_altitude_can_be_typed_beside_its_slider(TestRunner r)
    {
        var h = await HudTests.Host(r);
        h.S.Do(new SetPieceOption { Layer = U, Id = "p1", Name = PieceOptions.Flies, Value = true });
        await r.Frames(2);
        h.Table.Selection.Set(new[] { "p1" });
        var card = await OptionsOf(r, h, h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table"));
        var box = WindowTests.Descendants(card).OfType<LineEdit>().FirstOrDefault(b => b.Editable && b.IsVisibleInTree()) ?? throw new TestFailure("the altitude has no box to type in");
        int steps = h.S.MyUndoable.Count;
        box.Text = "12.5";
        box.EmitSignal(Control.SignalName.FocusExited);
        await r.Frames(2);
        Check.Equal(12.5, h.S.View.Find(U, "p1")!.Altitude, "the typed altitude is the piece's");
        Check.Equal(steps + 1, h.S.MyUndoable.Count, "and it is one step to undo");
        if (GodotObject.IsInstanceValid(card)) card.Hide();
    }
}
