using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class MistFromAboveTests
{
    const string U = Layers.Umpire;
    const float Slack = 0.001f;

    static IEnumerable<Node> Within(Node n) => n.GetChildren().SelectMany(c => Within(c).Prepend(c));

    [NodeTest]
    static async Task Haze_and_mist_fade_into_the_ground_no_deeper_than_they_hang_above_it_so_a_view_straight_down_sees_them_whole(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        await r.Frame();
        var pack = t.S.Store.Pack(FirmeEffects.PackId)!;
        foreach (var name in new[] { "Battle haze", "Morning mist" })
        {
            var def = pack.Pieces.First(d => d.Name == name);
            t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = name, Pos = new Vec2(0, 0) });
            await r.Frames(3);
            var mist = Within(t.Node(name)).OfType<GpuParticles3D>().Single();
            var drawn = (StandardMaterial3D)mist.MaterialOverride;
            Check.That(drawn.ProximityFadeEnabled, name + " still blends into what it touches");
            Check.That(mist.Position.Y > 0 && drawn.ProximityFadeDistance <= mist.Position.Y + Slack,
                $"{name} hangs {mist.Position.Y} above the ground and fades within {drawn.ProximityFadeDistance} of it");
        }
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }
}
