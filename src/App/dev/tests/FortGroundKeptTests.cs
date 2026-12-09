using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class FortGroundKeptTests
{
    const double Side = 40, PerMetre = 0.02;

    [NodeTest]
    static async Task A_village_built_beside_a_fort_leaves_the_fort_s_ground_as_it_was_shaped_and_does_not_shape_it_again(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        var flat = ReliefGrid.Flat(Side, Side);
        var (sha, _) = ReliefImport.Save(flat, t.S.Store.Root);
        t.S.Relief.Remember(sha, flat);
        t.S.Do(new AddSheet { Sheet = new SheetDef { Id = "g", Name = "Ground", Image = "", Package = UploadAsset.ReliefPackage, Size = new Size2(Side, Side), Relief = sha, Height = 1 } });
        t.S.Do(new SetCalibration { UnitsPerMeter = PerMetre });
        await r.Frames(8);
        var sheet = t.S.View.Sheets[0];
        var site = BuildTool.Site(t.S, sheet);
        var fort = Forts.Lay(site, sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(-8, -8))), 4, 2, 5, 1, 0);
        t.S.Do(new LayBuilt { Thing = fort });
        await r.Frames(4);
        var body = Forts.Bodies(fort, PerMetre).First();
        var crest = BuiltGeometry.ToWorld(sheet, new SheetPoint(BuiltGeometry.Stored((body.Trace[0].X + body.Trace[1].X) / 2), BuiltGeometry.Stored((body.Trace[0].Y + body.Trace[1].Y) / 2)));
        double rampart = t.S.Ground.At(crest);
        Check.That(rampart > 0.05, $"the fort's rampart stands up out of the flat ground: {rampart}");
        var forts = t.S.Relief.Forts;
        long recalled = forts.Recalled;
        int laid = t.S.Relief.TimesLaid;
        Check.That(forts.Count > 0, "the fort's shaped ground is kept");

        var village = Settlements.Lay(site, sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(12, 12))), 2, 3, 0.5, 0, 0);
        t.S.Do(new LayBuilt { Thing = village });
        await r.Frames(4);

        Check.Equal(rampart, t.S.Ground.At(crest), "the rampart stands exactly as high as before");
        Check.That(t.S.Relief.TimesLaid > laid, "the sheet's works were fitted again for the village");
        Check.That(forts.Recalled > recalled, "and the fort's ground was laid as kept, not shaped again");
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }
}
