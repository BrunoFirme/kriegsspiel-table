using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class ModelFlipTests
{
    const string U = Layers.Umpire;
    const float Rise = 0.3f, Near = 0.02f;
    const double FlipSeconds = 0.6;

    static void Block(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "blocks", "assets");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "block.obj"), new[]
        {
            "v -0.5 0 -0.5", "v 0.5 0 -0.5", "v 0.5 0 0.5", "v -0.5 0 0.5",
            "v -0.5 0.3 -0.5", "v 0.5 0.3 -0.5", "v 0.5 0.3 0.5", "v -0.5 0.3 0.5",
            "f 1 2 3 4", "f 5 8 7 6", "f 1 5 6 2", "f 2 6 7 3", "f 3 7 8 4", "f 4 8 5 1",
        });
        var pack = new PackManifest { Id = "blocks", Name = "Blocks" };
        pack.Assets["block"] = new AssetEntry { File = "assets/block.obj", Kind = "mesh" };
        store.RegisterDef(pack, new PieceDef { Id = "block", Name = "Regiment", Kind = "model", Mesh = "block", Size = new Size2(1, 1), Thickness = Rise, Shape = "box" });
    }

    static (float Low, float High, bool Upright) Standing(PieceNode n)
    {
        var model = n.GetChildren().OfType<MeshInstance3D>().First(m => m.Mesh is ArrayMesh);
        var box = model.GlobalTransform * model.Mesh.GetAabb();
        return (box.Position.Y, box.End.Y, model.GlobalTransform.Basis.Y.Y > 0);
    }

    [NodeTest]
    static async Task A_model_block_turns_over_with_Flip_and_rests_on_the_table_upside_down(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: Block, arrange: g =>
        {
            g.Layers[U].Add(new PieceInstance { Id = "regiment", Def = "block", Pos = new Vec2(3, 2) });
            g.Layers[U].Add(new PieceInstance { Id = "turned", Def = "block", Pos = new Vec2(6, 2), FaceDown = true });
        });
        await r.Frames(20);
        var up = Standing(t.Node("regiment"));
        Check.That(up.Upright && up.High - up.Low > Rise - Near, $"it starts upright, {up.High - up.Low:0.00} tall");
        var opened = Standing(t.Node("turned"));
        Check.That(!opened.Upright && Mathf.Abs(opened.Low - up.Low) < Near, $"a block already turned over opens resting on the table: {opened.Low:0.00} against {up.Low:0.00}");
        t.Table.Selection.Set(new[] { "regiment" });
        t.Table.FlipSelection();
        await r.Seconds(FlipSeconds);
        Check.That(t.S.View.Find(U, "regiment")!.FaceDown, "Flip turns a model over as it does a token");
        var down = Standing(t.Node("regiment"));
        Check.That(!down.Upright, "the model is drawn upside down");
        Check.That(Mathf.Abs(down.Low - up.Low) < Near && Mathf.Abs(down.High - up.High) < Near, $"it rests where it stood: {down.Low:0.00}..{down.High:0.00} against {up.Low:0.00}..{up.High:0.00}");
        t.S.UndoLast();
        await r.Seconds(FlipSeconds);
        Check.That(!t.S.View.Find(U, "regiment")!.FaceDown && Standing(t.Node("regiment")).Upright, "undo stands it up again");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task The_right_click_card_offers_Flip_on_a_model_block(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, prepare: Block);
        h.S.Do(new SpawnPiece { Layer = U, Id = "regiment", Def = "block", Pos = new Vec2(3, 2) });
        await r.Frames(20);
        var node = h.Table.Pieces.NodeOf(U, "regiment") ?? throw new TestFailure("the block is on the table");
        h.Table.Selection.Set(new[] { "regiment" });
        h.Hud.Menus.Show(new Vector2(300, 300), node);
        await r.Frames(2);
        var card = WindowTests.Descendants(h.Hud.Ctx.Root).OfType<PopupPanel>().FirstOrDefault(p => p.Visible) ?? throw new TestFailure("no right-click card is up");
        var flip = WindowTests.Descendants(card).OfType<Button>().FirstOrDefault(b => WindowTests.Descendants(b).OfType<Label>().Any(l => l.Text == "Flip"))
            ?? throw new TestFailure("no row reads Flip");
        flip.EmitSignal(BaseButton.SignalName.Pressed);
        await r.Seconds(FlipSeconds);
        Check.That(h.S.View.Find(U, "regiment")!.FaceDown, "the row turns the block over");
    }
}
