using System.Threading.Tasks;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class StickyTests
{
    const string U = Layers.Umpire;
    const double OnTop = 0.17;

    static async Task Carry(TestRunner r, OfflineTable t, string id, Vec2 from, Vec2 to)
    {
        t.Table.Selection.Set(new[] { id });
        t.Table.Hand.Start(from);
        t.Table.Hand.Move(to);
        await r.Seconds(0.25);
        t.Table.Hand.Drop();
        await r.Frames(10);
    }

    static Vec2 At(OfflineTable t, string id) => t.S.View.Find(U, id)!.Pos;

    static bool Attached(OfflineTable t, string carrier, string id) => t.S.View.Find(U, carrier)!.Attached.Contains(id);

    static OfflineTable BlockAndMarker(TestRunner r) => OfflineTable.Make(r, pieces: 0, prepare: s =>
    {
        var pack = new PackManifest { Id = "test", Name = "Test" };
        s.RegisterDef(pack, new PieceDef { Id = "block", Name = "Block", Kind = "flat", Size = new Size2(3, 1), Thickness = 0.3 });
        s.RegisterDef(pack, new PieceDef { Id = "marker", Name = "Marker", Kind = "flat", Size = new Size2(0.4, 0.4), Thickness = 0.05 });
    }, arrange: g => g.Layers[U] = new() { new PieceInstance { Id = "b", Def = "block", Pos = new Vec2(0, 0) }, new PieceInstance { Id = "m", Def = "marker", Pos = new Vec2(5, 5) } });

    [NodeTest]
    static async Task A_marker_dropped_on_a_block_is_never_attached_and_rides_every_way_the_block_is_moved(TestRunner r)
    {
        const double Near = 0.05;
        var t = BlockAndMarker(r);
        await r.Frames(3);
        await Carry(r, t, "m", new Vec2(5, 5), new Vec2(1, 0.2));
        await r.Seconds(0.3);
        Check.That(t.S.View.Find(U, "m")!.Y > 0.2 && !Attached(t, "b", "m"), "the marker lies on the block and is not attached to it");
        var laid = At(t, "m");
        t.Table.Selection.Set(new[] { "b" });
        t.Table.Poses.Turn(new[] { t.Node("b") }, 90);
        var turned = new Vec2(laid.Z, -laid.X);
        Check.That((Coords.FromWorld(t.Node("m").Position) - turned).Length < Near, $"it is seen turning with the block before the turn is sent: {Coords.FromWorld(t.Node("m").Position)} for {turned}");
        t.Table.Poses.Flush();
        await r.Frames(4);
        Check.That((At(t, "m") - turned).Length < Near && System.Math.Abs(t.S.View.Find(U, "m")!.RotDeg - 90) < 0.1, $"and has turned with it: {At(t, "m")}");
        t.Table.Poses.Nudge(new Vec2(4, 0));
        t.Table.Poses.Flush();
        await r.Frames(4);
        Check.That((At(t, "m") - (turned + new Vec2(4, 0))).Length < Near, $"it goes along when the block is nudged: {At(t, "m")}");
        t.S.Do(new MovePiece { Layer = U, Id = "b", Pos = new Vec2(4, 9), RotDeg = 90 });
        await r.Frames(4);
        Check.That((At(t, "m") - (turned + new Vec2(4, 9))).Length < Near && t.S.View.Find(U, "m")!.Y > 0.2, $"and when the agent or a number moves it: {At(t, "m")}");
        Check.That(!Attached(t, "b", "m"), "and none of it attached the marker");
        t.S.UndoLast();
        await r.Frames(4);
        Check.That((At(t, "m") - (turned + new Vec2(4, 0))).Length < Near && (At(t, "b") - new Vec2(4, 0)).Length < Near, $"one undo takes both back: {At(t, "m")}");
        await Carry(r, t, "m", At(t, "m"), new Vec2(-6, -6));
        await Carry(r, t, "b", At(t, "b"), new Vec2(9, 9));
        Check.That((At(t, "m") - new Vec2(-6, -6)).Length < 0.3, $"taken off, it stays where it was put when the block goes: {At(t, "m")}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_marker_attached_on_purpose_stays_so_on_its_block_and_is_let_go_when_taken_off_it(TestRunner r)
    {
        var t = BlockAndMarker(r);
        await r.Frames(3);
        await Carry(r, t, "m", new Vec2(5, 5), new Vec2(1, 0.2));
        await r.Seconds(0.3);
        t.S.Do(new Attach { Layer = U, Parent = "b", Child = "m" });
        await Carry(r, t, "m", At(t, "m"), new Vec2(-1, 0));
        await r.Seconds(0.3);
        Check.That(Attached(t, "b", "m"), "shifted about on the block it stays attached");
        await Carry(r, t, "m", At(t, "m"), new Vec2(6, 6));
        await r.Seconds(0.3);
        Check.That(!Attached(t, "b", "m"), "set down off the block it is let go");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_piece_resting_on_another_rides_with_it_only_while_that_one_is_sticky(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 2);
        await r.Frame();
        t.S.Do(new MovePiece { Layer = U, Id = "p2", Pos = new Vec2(1, 0), Stack = 1, Y = OnTop });
        await r.Frames(5);
        await Carry(r, t, "p1", new Vec2(1, 0), new Vec2(1, 4));
        Check.That((At(t, "p2") - new Vec2(1, 4)).Length < 0.3, $"rides along while sticky: {At(t, "p2")}");

        t.S.Do(new SetPieceOption { Layer = U, Id = "p1", Name = PieceOptions.NotSticky, Value = true });
        await r.Frames(2);
        await Carry(r, t, "p1", new Vec2(1, 4), new Vec2(6, 4));
        Check.That((At(t, "p1") - new Vec2(6, 4)).Length < 0.3, $"the lower one moved: {At(t, "p1")}");
        Check.That((At(t, "p2") - new Vec2(1, 4)).Length < 0.3, $"stays where it lay once the lower one is not sticky: {At(t, "p2")}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }
}
