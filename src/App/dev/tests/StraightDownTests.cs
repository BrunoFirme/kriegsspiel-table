using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class StraightDownTests
{
    const float Even = 0.001f, QuarterTurn = Mathf.Pi / 2;
    const int MostFrames = 240;

    static Vector2 Seen(CameraRig rig, double x, double z) => rig.Cam.UnprojectPosition(Coords.ToWorld(new Vec2(x, z)));

    static async Task Settle(TestRunner r, CameraRig rig)
    {
        for (int i = 0; i < MostFrames && rig.Gliding; i++) await r.Frame();
        await r.Frame();
    }

    [NodeTest]
    static async Task Tilted_all_the_way_down_the_3D_view_looks_straight_down_and_a_square_on_the_map_is_a_square_on_the_screen(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        var rig = t.Table.Rig;
        rig.Frame(Coords.ToWorld(new Vec2(0, 0)), 20);
        foreach (float turned in new[] { 0f, QuarterTurn })
        {
            rig.Face(Mathf.Pi + turned, -Mathf.Pi);
            await Settle(r, rig);
            Check.That(!rig.TopDown && rig.Cam.Projection == Camera3D.ProjectionType.Perspective, "it is still the 3D view");
            float far = Seen(rig, -5, 5).DistanceTo(Seen(rig, 5, 5)), near = Seen(rig, -5, -5).DistanceTo(Seen(rig, 5, -5));
            float left = Seen(rig, -5, -5).DistanceTo(Seen(rig, -5, 5)), right = Seen(rig, 5, -5).DistanceTo(Seen(rig, 5, 5));
            Check.That(Mathf.Abs(far / near - 1) < Even && Mathf.Abs(left / right - 1) < Even && Mathf.Abs(far / left - 1) < Even,
                $"turned {turned}, the square's sides are as long as each other on the screen: {far}, {near}, {left}, {right}");
        }
        var across = Seen(rig, 5, 0) - Seen(rig, -5, 0);
        Check.That(Mathf.Abs(across.X) < Mathf.Abs(across.Y) * Even * 10, $"and a quarter turn still turns the map a quarter: {across}");
    }
}
