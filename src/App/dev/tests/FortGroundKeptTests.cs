using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class FortGroundKeptTests
{
    const double Side = 40, PerMetre = 0.02, Stands = 0.05;
    const int SettleFrames = 4;

    static async Task<OfflineTable> Flat(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        var flat = ReliefGrid.Flat(Side, Side);
        var (sha, _) = ReliefImport.Save(flat, t.S.Store.Root);
        t.S.Relief.Remember(sha, flat);
        t.S.Do(new AddSheet { Sheet = new SheetDef { Id = "g", Name = "Ground", Image = "", Package = UploadAsset.ReliefPackage, Size = new Size2(Side, Side), Relief = sha, Height = 1 } });
        t.S.Do(new SetCalibration { UnitsPerMeter = PerMetre });
        await r.Frames(SettleFrames * 2);
        return t;
    }

    static BuiltThing Fort(OfflineTable t, Vec2 at)
    {
        var sheet = t.S.View.Sheets[0];
        return Forts.Lay(BuildTool.Site(t.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, at)), 4, 2, 5, 1, 0);
    }

    static Vec2 Crest(OfflineTable t, BuiltThing fort)
    {
        var body = Forts.Bodies(fort, PerMetre).First();
        return BuiltGeometry.ToWorld(t.S.View.Sheets[0], new SheetPoint(BuiltGeometry.Stored((body.Trace[0].X + body.Trace[1].X) / 2), BuiltGeometry.Stored((body.Trace[0].Y + body.Trace[1].Y) / 2)));
    }

    static bool AsLaidTheLongWay(OfflineTable t)
    {
        var sheet = t.S.View.Sheets[0];
        var things = t.S.View.Built.Where(b => b.Sheet == sheet.Id).ToList();
        var afresh = Earthworks.Shaped(t.S.Relief.Grid(sheet)!, things, Ground.FullWidth(sheet), BuiltGeometry.FullHeight(sheet), PerMetre, Ground.FullWidth(sheet) * sheet.Height);
        return t.S.Relief.Shaped(sheet)!.H.AsSpan().SequenceEqual(afresh.H);
    }

    [NodeTest]
    static async Task A_village_built_beside_a_fort_leaves_the_fort_s_ground_as_it_was_shaped_and_does_not_shape_it_again(TestRunner r)
    {
        var t = await Flat(r);
        var sheet = t.S.View.Sheets[0];
        var fort = Fort(t, new Vec2(-8, -8));
        t.S.Do(new LayBuilt { Thing = fort });
        await t.GroundShaped(r);
        var crest = Crest(t, fort);
        double rampart = t.S.Ground.At(crest);
        Check.That(rampart > Stands, $"the fort's rampart stands up out of the flat ground: {rampart}");
        var forts = t.S.Relief.Forts;
        long recalled = forts.Recalled;
        int laid = t.S.Relief.TimesLaid;
        Check.That(forts.Count > 0, "the fort's shaped ground is kept");

        var village = Settlements.Lay(BuildTool.Site(t.S, sheet), sheet.Id, Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(12, 12))), 2, 3, 0.5, 0, 0);
        t.S.Do(new LayBuilt { Thing = village });
        Check.That(!t.S.Relief.Shaping, "a village beside a fort leaves nothing to shape aside");
        await r.Frames(SettleFrames);

        Check.Equal(rampart, t.S.Ground.At(crest), "the rampart stands exactly as high as before");
        Check.That(t.S.Relief.TimesLaid > laid, "the sheet's works were fitted again for the village");
        Check.That(forts.Recalled > recalled, "and the fort's ground was laid as kept, not shaped again");
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_fort_laid_leaves_the_ground_as_it_was_until_its_own_is_shaped_aside_and_then_stands_as_the_long_way_shapes_it(TestRunner r)
    {
        var t = await Flat(r);
        var fort = Fort(t, new Vec2(-8, -8));
        var crest = Crest(t, fort);
        t.S.Do(new LayBuilt { Thing = fort });
        Check.That(t.S.Relief.Shaping, "a new fort's ground is shaped aside");
        Check.Equal(0.0, t.S.Ground.At(crest), "and until it is shaped the ground stands as it was");
        await t.GroundShaped(r);
        double rampart = t.S.Ground.At(crest);
        Check.That(rampart > Stands, $"then the rampart stands up out of the flat ground: {rampart}");
        Check.That(AsLaidTheLongWay(t), "and the whole ground is what the earthworks laid the long way make of it");

        string laid = t.S.View.Built.Single().Id;
        t.S.Do(new RemoveBuilt { Id = laid });
        Check.That(!t.S.Relief.Shaping, "taking the fort away shapes nothing aside");
        await r.Frames(SettleFrames);
        Check.Equal(0.0, t.S.Ground.At(crest), "and the ground lies flat again");

        long recalled = t.S.Relief.Forts.Recalled;
        t.S.Do(new LayBuilt { Thing = fort });
        Check.That(!t.S.Relief.Shaping && t.S.Relief.Forts.Recalled > recalled, "laid again as it was, its kept ground is laid at once");
        await r.Frames(SettleFrames);
        Check.Equal(rampart, t.S.Ground.At(crest), "and the rampart stands as high as the first time");
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }

    static List<Vector3[]> Vertices(Node surface) => surface.GetChildren().OfType<MeshInstance3D>().Where(m => m.Mesh != null && m.Mesh.GetSurfaceCount() > 0)
        .Select(m => m.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array()).ToList();

    [ScreenTest]
    static async Task A_fort_laid_beside_another_patches_only_its_own_ground_and_draws_it_as_the_sheet_built_whole_would(TestRunner r)
    {
        var t = await Flat(r);
        var sheet = t.S.View.Sheets[0];
        t.S.Do(new LayBuilt { Thing = Fort(t, new Vec2(-8, -8)) });
        await t.GroundShaped(r);
        Check.That(t.Table.Sheets.TryGet(sheet.Id, out var node), "the sheet is on the table");
        var surface = node.GetChildren().OfType<ReliefSurface>().Single();
        int built = node.Built, patched = node.Patched;

        var second = Fort(t, new Vec2(9, 9));
        var crest = Crest(t, second);
        t.S.Do(new LayBuilt { Thing = second });
        await t.GroundShaped(r);
        Check.That(t.S.Ground.At(crest) > Stands, $"the second fort's rampart stands: {t.S.Ground.At(crest)}");
        Check.That(node.Built == built && node.Patched > patched, $"its ground is patched and the sheet is not built whole again: built {node.Built - built} times, patched {node.Patched - patched}");
        Check.That(surface.Differing(sheet, t.S.Relief.Shaped(sheet)!) is { Empty: true }, "nothing drawn differs from the shaped ground");
        Check.That(AsLaidTheLongWay(t), "the shaped ground is what the earthworks laid the long way make of it");

        var drawn = Vertices(surface);
        node.Reground();
        await r.Frames(SettleFrames);
        var whole = Vertices(surface);
        Check.That(node.Built == built + 1 && drawn.Count > 1 && drawn.Count == whole.Count, $"the sheet built whole has as many pieces of ground: {drawn.Count} and {whole.Count}");
        int unlike = Enumerable.Range(0, drawn.Count).Count(i => !drawn[i].AsSpan().SequenceEqual(whole[i]));
        Check.That(unlike == 0, $"the patched ground has the points of the ground built whole: {unlike} of {drawn.Count} pieces differ");
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }
}
