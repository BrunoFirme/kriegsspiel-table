using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class CaptureOverEffectTests
{
    const string U = Layers.Umpire;
    const int Steps = 6;

    static async Task Drag(TestRunner r, Vector2 from, Vector2 to)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = from, GlobalPosition = from });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left });
        await r.Frame();
        for (int i = 1; i <= Steps; i++)
        {
            var at = from.Lerp(to, i / (float)Steps);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / Steps, ButtonMask = MouseButtonMask.Left });
            await r.Frame();
        }
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to });
        await r.Frames(2);
    }

    [NodeTest]
    static async Task A_region_dragged_across_a_dust_cloud_is_captured_and_the_dust_stays_where_it_lies(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        await r.Frame();
        var dust = t.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "dust" });
        var lies = new Vec2(0, 0);
        var begins = new Vec2(-1.5, 0.4);
        t.S.Do(new SpawnPiece { Layer = U, Def = dust.Id, Id = "dust", Pos = lies });
        t.Table.Rig.Frame(Coords.ToWorld(lies), 12);
        await r.Frames(4);
        Vector2 Screen(Vec2 p) => t.Table.Rig.Cam.UnprojectPosition(Coords.ToWorld(p));
        var (from, to) = (Screen(begins), Screen(new Vec2(3.5, -3.5)));
        Check.That(t.Table.Pieces.Pick(begins, screen: from)?.Piece.Id == "dust", "the dust is what lies under the pointer where the drag begins");
        var asked = new List<Rect2>();
        t.Table.CaptureRequested += asked.Add;
        t.Table.Settings.CaptureBoxed = false;
        t.Table.SetTool(Tool.Capture);
        await r.Frame();

        await Drag(r, from, to);

        Check.Equal(1, asked.Count, "the region is asked for once");
        Check.That(asked[0].HasPoint((from + to) / 2) && asked[0].Size.X > (to - from).Abs().X / 2, $"and it is the one dragged: {asked[0]}");
        var after = t.S.View.Find(U, "dust")!;
        Check.That(after.Pos == lies && !t.Table.Hand.Holding && t.Table.Selection.Ids.Count == 0, $"the dust was neither picked up nor chosen: {after.Pos.X}, {after.Pos.Z}");
        Check.Equal(Tool.Select, t.Table.Tool, "and the tool is put away");
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }
}
