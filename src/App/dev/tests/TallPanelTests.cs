using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class TallPanelTests
{
    const float Slack = 1;
    static readonly Vector2I Low = new(1280, 640), High = new(1600, 1400);

    static List<T> Under<T>(Node node) where T : Node => WindowTests.Descendants(node).OfType<T>().ToList();

    static async Task In(TestRunner r, Vector2I size, Func<Task> check)
    {
        var root = r.GetTree().Root;
        var was = root.Size;
        try
        {
            root.Size = size;
            await r.Frames(4);
            Check.Equal((Vector2)size, root.GetVisibleRect().Size, "the window's size");
            await check();
        }
        finally
        {
            root.Size = was;
            await r.Frames(4);
        }
    }

    static async Task<(HudTests.Rig Rig, FloatPanel Panel)> Buildings(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0);
        h.S.Do(new SetCalibration { UnitsPerMeter = 0.02 });
        await r.Frames(4);
        var prefs = h.Table.Settings.Build;
        prefs.Do(BuildPrefs.Things);
        prefs.Block = "barracks";
        h.Table.SetTool(Tool.Build);
        h.Hud.OpenPanel("relief");
        h.Hud.Relief!.Rebuild();
        await r.Frames(6);
        return (h, h.Hud.Relief.Panel);
    }

    static ScrollContainer Room(FloatPanel panel) => (ScrollContainer)panel.Body.GetParent();

    static void Inside(FloatPanel panel, string what)
    {
        var window = panel.GetViewportRect();
        Check.That(panel.Position.Y >= panel.Ceiling - Slack && panel.GetRect().End.Y <= window.End.Y + Slack, $"{what} is inside the window: {panel.GetRect()} of {window}, under {panel.Ceiling}");
    }

    static void Wheel(FloatPanel panel, Vector2 at, MouseButton way) =>
        panel.GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = way, Pressed = true, Factor = 1, Position = at, GlobalPosition = at }, true);

    [NodeTest]
    static async Task The_buildings_scroll_to_the_last_of_them_in_a_window_too_low_to_show_them_all(TestRunner r)
    {
        var (h, panel) = await Buildings(r);
        await In(r, Low, async () =>
        {
            Inside(panel, "the panel");
            var room = Room(panel);
            Button Last() => Under<Button>(panel.Body).Last(b => b.IsVisibleInTree());
            bool Seen(Control c) => room.GetGlobalRect().Grow(Slack).Encloses(c.GetGlobalRect());
            Check.That(!Seen(Last()), "the last building is below what shows at first");
            float gap = room.GetVScrollBar().GetGlobalRect().Position.X - panel.Body.GetGlobalRect().End.X;
            Check.That(gap >= Ui.Px(Ui.Gap.Tight) - Slack, $"the scroll bar stands clear of the tiles: {gap}");
            for (int i = 0; i < 40 && !Seen(Last()); i++)
            {
                Wheel(panel, room.GetGlobalRect().GetCenter(), MouseButton.WheelDown);
                await r.Frames(1);
            }
            Check.That(Seen(Last()), $"the wheel brings the last building into view: {Last().GetGlobalRect()} in {room.GetGlobalRect()}");
            int at = room.ScrollVertical;
            string picked = h.Table.Settings.Build.Block;
            Last().EmitSignal(BaseButton.SignalName.Pressed);
            await r.Frames(6);
            Check.That(h.Table.Settings.Build.Block != picked && h.Table.Build.Placing, "it is picked, and the next click on the map places it");
            Check.Equal(at, room.ScrollVertical, "how far down the panel is, once it is picked");
            Inside(panel, "the panel with it picked");
        });
    }

    [NodeTest]
    static async Task A_panel_follows_the_window_lower_and_higher_and_scrolls_only_when_it_must(TestRunner r)
    {
        var (_, panel) = await Buildings(r);
        bool Scrolls() => Room(panel).GetVScrollBar().Visible;
        await In(r, High, async () =>
        {
            float whole = panel.Size.Y;
            Check.That(!Scrolls(), $"a high window shows it all: {panel.Size}");
            r.GetTree().Root.Size = Low;
            await r.Frames(6);
            Inside(panel, "the panel in the lower window");
            Check.That(Scrolls() && panel.Size.Y < whole, $"a low window scrolls it: {panel.Size}");
            r.GetTree().Root.Size = High;
            await r.Frames(6);
            Check.That(!Scrolls() && Mathf.IsEqualApprox(whole, panel.Size.Y), $"made high again the window shows it all: {panel.Size.Y} of {whole}");
        });
    }

    [NodeTest]
    static async Task The_wheel_over_a_slider_scrolls_a_panel_that_scrolls_and_leaves_the_slider(TestRunner r)
    {
        var (h, panel) = await Buildings(r);
        h.Table.Settings.Build.Do(BuildPrefs.Places);
        h.Table.Settings.Build.Place = BuiltKinds.Settlement;
        h.Hud.Relief!.Rebuild();
        await In(r, new Vector2I(1280, 420), async () =>
        {
            var room = Room(panel);
            HSlider Slider() => Under<HSlider>(panel.Body).First();
            room.EnsureControlVisible(Slider());
            await r.Frames(3);
            var (value, at) = (Slider().Value, room.ScrollVertical);
            Wheel(panel, Slider().GetGlobalRect().GetCenter(), MouseButton.WheelDown);
            await r.Frames(3);
            Check.Equal(value, Slider().Value, "the slider under the pointer");
            Check.That(room.ScrollVertical > at, $"the panel scrolls: {at} to {room.ScrollVertical}");
        });
    }

    [NodeTest]
    static async Task Every_tool_panel_stays_inside_a_low_window(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 2);
        await In(r, Low, async () =>
        {
            foreach (var key in h.Hud.Panels.Keys.ToList())
            {
                h.Hud.OpenPanel(key);
                await r.Frames(5);
                if (!h.Hud.Panels[key].Visible) continue;
                Inside(h.Hud.Panels[key], key);
                h.Hud.ClosePanel(key);
                await r.Frames(1);
            }
        });
    }

    [NodeTest]
    static async Task The_buildings_have_a_Find_box_that_shows_what_matches_from_every_section(TestRunner r)
    {
        var (_, panel) = await Buildings(r);
        var names = KTable.Core.Model.Catalogue.All.Select(e => e.Name).ToHashSet();
        List<string> Tiles() => Under<Button>(panel.Body).Where(b => b.IsVisibleInTree() && !b.IsQueuedForDeletion() && names.Contains(b.TooltipText)).Select(b => b.TooltipText).ToList();
        var find = Under<LineEdit>(panel.Body).Single(l => l.PlaceholderText == "Find" && l.IsVisibleInTree());
        var first = Tiles();
        Check.That(first.Count > 3 && !first.Contains("Gasholder"), $"the section open at first shows its own buildings: {first.Count}");
        async Task Type(string text)
        {
            find.Text = text;
            find.EmitSignal(LineEdit.SignalName.TextChanged, text);
            await r.Frames(3);
        }
        await Type("gas");
        Check.That(Tiles().SequenceEqual(new[] { "Gasholder" }), $"typing finds a building of another section by its name: {string.Join(", ", Tiles())}");
        Check.That(find.IsInsideTree() && find.Text == "gas", "the box stays as it is while the list changes");
        await Type("zzzz");
        Check.That(Tiles().Count == 0 && Under<Label>(panel.Body).Any(l => l.IsVisibleInTree() && !l.IsQueuedForDeletion() && l.Text == PartPalette.NothingFound), "what matches nothing says so");
        await Type("");
        Check.That(Tiles().SequenceEqual(first), "and an empty box shows the open section again");
    }
}
