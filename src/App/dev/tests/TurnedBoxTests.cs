using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class TurnedBoxTests
{
    const float Long = 0.6f, Short = 0.1f, Near = 0.001f;

    const string Script = """
        function on_load()
          self.input{ x = 0, z = 0, w = 0.6, h = 0.1, rot = 90, on_change = "typed" }
        end
        function typed(who, value, index, piece, typing) end
        """;

    static (float across, float along) Reach(Basis b) => (Mathf.Abs(b.X.X) + Mathf.Abs(b.Z.X), Mathf.Abs(b.X.Z) + Mathf.Abs(b.Z.Z));

    static MeshInstance3D[] Planes(PieceNode node) => node.GetChildren().OfType<MeshInstance3D>().Where(m => m.Mesh == PieceWidgets.UnitPlane).ToArray();

    [NodeTest]
    static Task A_plane_turned_a_quarter_on_a_face_lies_along_the_other_side(TestRunner r)
    {
        foreach (var back in new[] { false, true })
        {
            var (across, along) = Reach(PieceWidgets.OnFace(0, 0, Long, Short, Mathf.Pi / 2, back, 0, 0).Basis);
            Check.That(Mathf.Abs(across - Short) < Near && Mathf.Abs(along - Long) < Near, $"turned a quarter, back {back}: {across} across, {along} along");
            var (plainAcross, plainAlong) = Reach(PieceWidgets.OnFace(0, 0, Long, Short, 0, back, 0, 0).Basis);
            Check.That(Mathf.Abs(plainAcross - Long) < Near && Mathf.Abs(plainAlong - Short) < Near, $"not turned, back {back}: {plainAcross} across, {plainAlong} along");
        }
        return Task.CompletedTask;
    }

    [NodeTest]
    static async Task An_input_box_turned_a_quarter_is_drawn_along_its_text(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1);
        await r.Frames(2);
        var node = t.Table.Pieces.Nodes.First();
        var before = Planes(node);
        t.S.Do(new SetScript { Layer = Layers.Umpire, Id = node.Piece.Id, Text = Script });
        await r.Frames(3);
        var boxes = Planes(node).Except(before).ToArray();
        Check.Equal(1, boxes.Length, "one box drawn for the input");
        float k = (float)node.Piece.Scale;
        var (across, along) = Reach(boxes[0].Transform.Basis);
        Check.That(Mathf.Abs(across - Short * k) < Near && Mathf.Abs(along - Long * k) < Near, $"the box: {across} across, {along} along, at scale {k}");
        t.Table.QueueFree();
    }
}
