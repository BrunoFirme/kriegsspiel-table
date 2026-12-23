using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class RainFromAboveTests
{
    const string U = Layers.Umpire;
    const float Close = 0.01f, FarthestPull = 1;

    static IEnumerable<Node> Within(Node n) => n.GetChildren().SelectMany(c => Within(c).Prepend(c));

    [NodeTest]
    static async Task A_view_straight_down_draws_rain_as_drops_landing_and_staying_put_and_a_tilted_one_as_streaks(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        try
        {
            await r.Frame();
            var rain = t.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "rain" });
            t.S.Do(new SpawnPiece { Layer = U, Def = rain.Id, Id = "rain", Pos = new Vec2(0, 0) });
            await r.Frames(3);
            var emitters = Within(t.Node("rain")).OfType<GpuParticles3D>().ToList();
            var ripples = emitters.Where(e => e.Layers == Table.FromAboveLayer).ToList();
            Check.Equal(1, ripples.Count, "one layer of the rain is for the view straight down");
            var streaks = emitters.Where(e => e.Layers == Table.TiltedLayer).ToList();
            Check.Equal(1, streaks.Count, "one layer is for every other view");
            Check.That(emitters.Count > 2 && emitters.Except(ripples).Except(streaks).All(e => e.Layers == Table.WorldLayer), "the mist under it is drawn for both");
            Check.That(ripples[0].DrawPass1 is QuadMesh { Orientation: PlaneMesh.OrientationEnum.Y }, "the ripples lie flat");

            var cam = t.Table.Rig.Cam;
            Check.That((cam.CullMask & Table.FromAboveLayer) == 0, "a tilted view does not draw the ripples");
            Check.That((cam.CullMask & Table.TiltedLayer) != 0 && (Table.CapturedLike(cam) & Table.TiltedLayer) != 0, "it draws the streaks, and so does a picture of it");
            t.Table.Rig.ToggleTopDown();
            await r.Frame();
            Check.That((cam.CullMask & Table.FromAboveLayer) != 0, "the view straight down draws them");
            Check.That((Table.CapturedLike(cam) & Table.FromAboveLayer) != 0, "and so does a picture taken of it");
            Check.That((cam.CullMask & Table.TiltedLayer) == 0 && (Table.CapturedLike(cam) & Table.TiltedLayer) == 0, "neither draws the streaks, which the wind would carry sideways");
            t.Table.Rig.ToggleTopDown();
            await r.Frame();
            Check.That((cam.CullMask & Table.FromAboveLayer) == 0, "tilted again, they are gone");
            Check.That((Table.CapturedLike(cam) & Table.FromAboveLayer) == 0, "from its pictures too");

            var landing = (ParticleProcessMaterial)ripples[0].ProcessMaterial;
            var falling = (ParticleProcessMaterial)streaks[0].ProcessMaterial;
            foreach (double from in new[] { 270.0, 0.0 })
            {
                t.S.Do(new SetWind { Wind = new Wind { From = from, Strength = 4 } });
                await r.Frames(3);
                Check.That(landing.Gravity.Length() < Close && landing.InitialVelocityMax < Close, $"in a wind from {from} a ripple stays where its drop landed: {landing.Gravity}");
                Check.That(falling.Gravity.Dot(EffectFx.WindHeading) > FarthestPull, $"and the falling streaks still lean with it: {falling.Gravity}");
            }
        }
        finally
        {
            EffectFx.SetWind(new Wind());
        }
    }

    [NodeTest]
    static async Task Rain_left_out_of_a_picture_and_put_back_keeps_each_part_to_the_views_that_draw_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        await r.Frame();
        var rain = t.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "rain" });
        t.S.Do(new SpawnPiece { Layer = U, Def = rain.Id, Id = "rain", Pos = new Vec2(0, 0) });
        await r.Frames(3);
        var node = t.Node("rain");
        var ripples = Within(node).OfType<GpuParticles3D>().Single(e => e.Layers == Table.FromAboveLayer);
        var streaks = Within(node).OfType<GpuParticles3D>().Single(e => e.Layers == Table.TiltedLayer);
        t.Table.Sighting.LeaveOut(node, true);
        Check.Equal(Table.TiltedOutOfPictureLayer, streaks.Layers, "left out of a picture, the streaks still show on a tilted table only");
        Check.Equal(Table.FromAboveLayer, ripples.Layers, "left out of a picture, the ripples stay on their own layer");
        t.Table.Sighting.LeaveOut(node, false);
        Check.Equal(Table.FromAboveLayer, ripples.Layers, "put back after the picture, a tilted view still does not draw them");
        Check.Equal(Table.TiltedLayer, streaks.Layers, "and the streaks are back in the picture");
    }
}
