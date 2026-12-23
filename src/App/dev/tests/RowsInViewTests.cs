using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace KTable.App;

static class RowsInViewTests
{
    const int Count = 400, RoomHigh = 300;

    static (ScrollContainer Room, RowsInView List, List<int> Made) Listed(TestRunner r)
    {
        var room = new ScrollContainer { CustomMinimumSize = new Vector2(200, RoomHigh), Size = new Vector2(200, RoomHigh) };
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var made = new List<int>();
        var list = new RowsInView(Count, Ui.Gap.Hair, place =>
        {
            made.Add(place);
            return new Button { Text = "Row " + place };
        });
        box.AddChild(new Label { Text = "Rows" });
        box.AddChild(list);
        room.AddChild(box);
        r.AddChild(room);
        return (room, list, made);
    }

    static List<string> Shown(RowsInView list) => list.GetChildren().OfType<Button>().Where(b => !b.IsQueuedForDeletion()).Select(b => b.Text).ToList();

    [NodeTest]
    static async Task A_long_list_builds_the_rows_in_view_follows_the_scroll_and_holds_none_while_hidden(TestRunner r)
    {
        var (room, list, made) = Listed(r);
        await r.Frames(3);
        float high = new Button { Text = "Row" }.GetCombinedMinimumSize().Y;
        Check.That(list.Built is > 0 and < Count / 4, $"{list.Built} of {Count} rows are built");
        Check.Equal("Row 0", Shown(list)[0], "from the top");
        Check.That(list.CustomMinimumSize.Y > Count * high, $"the list is as tall as all its rows: {list.CustomMinimumSize.Y}");
        Check.That(Shown(list).SequenceEqual(Shown(list).OrderBy(name => int.Parse(name[4..]))), "the rows lie in order");
        Check.That(list.Size.X > 0 && list.GetChildren().OfType<Button>().All(row => Mathf.IsEqualApprox(row.Size.X, list.Size.X)), $"every row is as wide as the list: {list.Size.X}");
        room.ScrollVertical = (int)room.GetVScrollBar().MaxValue;
        await r.Frames(3);
        Check.That(list.Built < Count / 4 && Shown(list)[^1] == "Row " + (Count - 1) && !Shown(list).Contains("Row 0"), $"scrolled to the end, the last rows are built and the first are gone: {string.Join(", ", Shown(list))}");
        var last = list.GetChildren().OfType<Button>().Single(b => b.Text == "Row " + (Count - 1));
        Check.That(Mathf.IsEqualApprox(last.GetGlobalRect().End.Y, list.GetGlobalRect().End.Y), "the last row ends where the list ends");
        int before = made.Count;
        await r.Frames(5);
        Check.Equal(before, made.Count, "left alone, no row is built again");
        room.Visible = false;
        await r.Frames(2);
        Check.Equal(0, list.Built, "hidden, it holds no rows");
        room.Visible = true;
        await r.Frames(2);
        Check.That(list.Built > 0 && Shown(list)[^1] == "Row " + (Count - 1), "shown again, the rows in view are back");
    }

    [NodeTest]
    static async Task The_rows_in_view_are_built_again_at_a_new_interface_size(TestRunner r)
    {
        await UiScaleTests.Sized(r, 1f, async () =>
        {
            var (_, list, _) = Listed(r);
            await r.Frames(3);
            float tall = list.CustomMinimumSize.Y;
            Ui.SetScale(1.5f, r.GetTree().Root);
            await r.Frames(2);
            var rows = list.GetChildren().OfType<Button>().Where(b => !b.IsQueuedForDeletion()).ToList();
            float high = new Button { Text = "Row" }.GetCombinedMinimumSize().Y;
            Check.That(rows.Count == list.Built && list.Built is > 0 and < Count / 4, $"{rows.Count} rows are built at the new size");
            Check.That(rows.All(row => Mathf.IsEqualApprox(row.Size.Y, high) && Mathf.IsEqualApprox(row.Size.X, list.Size.X)), "each as high as a button is at that size and as wide as the list");
            Check.That(Mathf.IsEqualApprox(rows[1].Position.Y - rows[0].Position.Y, high + Ui.Px(Ui.Gap.Hair)), "a row and its gap apart");
            Check.That(list.CustomMinimumSize.Y > tall, "and the whole list is taller");
        });
    }

    [NodeTest]
    static async Task A_grip_on_rows_that_are_gone_rests(TestRunner r)
    {
        var (room, list, _) = Listed(r);
        await r.Frames(2);
        var grip = new RowGrip(list, r, "row:", ["a", "b"], 0, "", (_, _) => { });
        grip.Sync();
        room.Free();
        grip.Sync();
        Check.That(!GodotObject.IsInstanceValid(list), "the rows went before their grip did");
    }
}
