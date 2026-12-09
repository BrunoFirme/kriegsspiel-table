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
    const float Close = 0.01f;

    static IEnumerable<Node> Within(Node n) => n.GetChildren().SelectMany(c => Within(c).Prepend(c));

    static float AlongTheWind() => Mathf.RadToDeg(Mathf.Atan2(EffectFx.WindHeading.X, EffectFx.WindHeading.Z));

    [NodeTest]
    static async Task Rain_has_dashes_lying_along_the_wind_that_only_a_view_straight_down_draws(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        try
        {
            await r.Frame();
            var rain = t.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "rain" });
            t.S.Do(new SpawnPiece { Layer = U, Def = rain.Id, Id = "rain", Pos = new Vec2(0, 0) });
            await r.Frames(3);
            var emitters = Within(t.Node("rain")).OfType<GpuParticles3D>().ToList();
            var dashes = emitters.Where(e => e.Layers == Table.FromAboveLayer).ToList();
            Check.Equal(1, dashes.Count, "one layer of the rain is for the view straight down");
            Check.That(emitters.Count > 1 && emitters.Where(e => e != dashes[0]).All(e => (e.Layers & Table.FromAboveLayer) == 0), "the rest of it is drawn for every view");
            Check.That(dashes[0].DrawPass1 is QuadMesh { Orientation: PlaneMesh.OrientationEnum.Y } lying && lying.Size.Y > lying.Size.X, "the dashes lie flat, longer than wide");

            var cam = t.Table.Rig.Cam;
            Check.That((cam.CullMask & Table.FromAboveLayer) == 0, "a tilted view does not draw the dashes");
            t.Table.Rig.ToggleTopDown();
            await r.Frame();
            Check.That((cam.CullMask & Table.FromAboveLayer) != 0, "the view straight down draws them");
            Check.That((Table.CapturedLike(cam) & Table.FromAboveLayer) != 0, "and so does a picture taken of it");
            t.Table.Rig.ToggleTopDown();
            await r.Frame();
            Check.That((cam.CullMask & Table.FromAboveLayer) == 0, "tilted again, they are gone");
            Check.That((Table.CapturedLike(cam) & Table.FromAboveLayer) == 0, "from its pictures too");

            var falling = (ParticleProcessMaterial)dashes[0].ProcessMaterial;
            foreach (double from in new[] { 270.0, 0.0 })
            {
                t.S.Do(new SetWind { Wind = new Wind { From = from, Strength = 2 } });
                await r.Frames(3);
                var pull = falling.Gravity;
                var heading = EffectFx.WindHeading;
                Check.That(Mathf.Abs(falling.AngleMin - AlongTheWind()) < Close && Mathf.Abs(falling.AngleMax - AlongTheWind()) < Close, $"in a wind from {from} the dashes lie along it: {falling.AngleMin} against {AlongTheWind()}");
                Check.That(Mathf.Abs(pull.Y) < Close && pull.Length() > 1 && pull.Normalized().Dot(heading) > 1 - Close, $"and slide the way it blows: {pull} against {heading}");
            }
        }
        finally
        {
            EffectFx.SetWind(new Wind());
        }
    }

    [NodeTest]
    static async Task Rain_left_out_of_a_picture_and_put_back_keeps_its_dashes_to_the_view_straight_down(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        await r.Frame();
        var rain = t.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "rain" });
        t.S.Do(new SpawnPiece { Layer = U, Def = rain.Id, Id = "rain", Pos = new Vec2(0, 0) });
        await r.Frames(3);
        var node = t.Node("rain");
        var dashes = Within(node).OfType<GpuParticles3D>().Single(e => e.Layers == Table.FromAboveLayer);
        t.Table.Sighting.LeaveOut(node, true);
        Check.Equal(Table.FromAboveLayer, dashes.Layers, "left out of a picture, the dashes stay on their own layer");
        t.Table.Sighting.LeaveOut(node, false);
        Check.Equal(Table.FromAboveLayer, dashes.Layers, "put back after the picture, a tilted view still does not draw them");
    }
}
