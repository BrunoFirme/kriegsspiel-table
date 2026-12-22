using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace KTable.App;

static class SameIconTests
{
    static readonly string[] Shared = { "trash", "plus", "pin", "lock", "lock-open", "select", "ruler", "frame", "eye", "eye-off", "undo", "redo", ToolStrip.View3d };

    [NodeTest]
    static async Task The_studio_draws_its_3D_switch_as_the_table_does_and_keeps_it_in_step(TestRunner r)
    {
        var studio = (await StudioTests.Open(r)).Studio;
        studio.SetView("table");
        await r.Frames(4);
        var tile = WindowTests.Descendants(studio).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.TooltipText.StartsWith(ToolStrip.View3dName))
            ?? throw new TestFailure("the Try it strip has the 3D switch under the table's name");
        Check.Equal(ToolStrip.View3d, tile.GetChildren().OfType<ToolIcon>().First().Kind, "it is the tile the table's strip draws");
        Check.That(tile.TooltipText.Contains(ToolStrip.View3dTip), "with the table's words: " + tile.TooltipText);
        var rig = studio.T.Rig;
        Check.Equal(!rig.TopDown, tile.ButtonPressed, "lit while the table is in 3D");
        bool was = rig.TopDown;
        rig.ToggleTopDown();
        Check.That(rig.TopDown != was && tile.ButtonPressed == !rig.TopDown, "a key that turns the view keeps the tile in step");
        tile.EmitSignal(BaseButton.SignalName.Pressed);
        Check.That(rig.TopDown == was && tile.ButtonPressed == !rig.TopDown, "and a click on it turns the view back");
    }

    [ScreenTest]
    static async Task An_action_drawn_in_the_studio_and_at_the_table_is_one_picture(TestRunner r)
    {
        const int Side = 40;
        var view = new SubViewport { Size = new Vector2I(Side * Shared.Length, Side * 2), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        r.AddChild(view);
        var back = new ColorRect { Color = Colors.Black, Size = view.Size };
        view.AddChild(back);
        for (int i = 0; i < Shared.Length; i++)
        {
            foreach (var (row, icon) in new (int, ToolIcon)[] { (0, new ToolIcon { Kind = Shared[i] }), (1, new StudioIcon { Kind = Shared[i] }) })
            {
                var cell = new Control { Position = new Vector2(i * Side, row * Side), Size = new Vector2(Side, Side) };
                cell.AddChild(icon);
                back.AddChild(cell);
            }
        }
        await r.Frames(6);
        var seen = view.GetTexture().GetImage();
        view.QueueFree();
        for (int i = 0; i < Shared.Length; i++)
        {
            int lit = 0, apart = 0;
            for (int x = 0; x < Side; x++)
            {
                for (int y = 0; y < Side; y++)
                {
                    Color table = seen.GetPixel(i * Side + x, y), inStudio = seen.GetPixel(i * Side + x, Side + y);
                    if (table.R > 0.3f) lit++;
                    if (!table.IsEqualApprox(inStudio)) apart++;
                }
            }
            Check.That(lit > 0, $"{Shared[i]} is drawn at the table");
            Check.That(apart == 0, $"{Shared[i]} is one picture at the table and in the studio: {apart} dots differ");
        }
    }
}
