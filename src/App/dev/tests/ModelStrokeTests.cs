using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace KTable.App;

static class ModelStrokeTests
{
    const int Shapes = 8;
    const float Apart = 1.6f, Middle = 0.5f, ViewDistance = 3, BrushReach = 0.15f;

    static bool Painted(ModelStudio m, string part) => m.Views[part].Paint.Any(b => b != 0);

    [ScreenTest]
    static async Task A_brush_stroke_keeps_for_undo_the_shape_it_painted_and_not_the_whole_model(TestRunner r)
    {
        var h = await StudioTests.Open(r);
        await h.Studio.NewModelPiece("Cavalry", ModelImport.Primitive("box"), "box");
        var m = h.Studio.Model!;
        var first = m.Doc.Parts.Single();
        first.Pos = new[] { 0f, Middle, 0f };
        for (int i = 1; i < Shapes; i++)
        {
            m.SelPartId = null;
            m.AddShape("box", "Shape " + i);
            m.SelPart!.Pos = new[] { 0f, Middle + i * Apart, 0f };
        }
        m.SelPartId = null;
        m.RefreshSelection();
        await m.Settle();
        var aim = m.Stand.Transform * new Vector3(0, Middle, 0);
        m.Camera.Target = aim;
        m.Camera.Dist = ViewDistance;
        m.Camera.Face(0, 0);
        m.SetTool("paint");
        m.Ink = new Color(1, 0, 0);
        m.P.ModelBrush = 2 * BrushReach * m.Stand.Scale.X;
        await r.Frames(2);
        var hit = m.Tools.Ray(m.Cam.UnprojectPosition(aim)) ?? throw new TestFailure("nothing of the model is under the aim");
        Check.Equal(first.Id, hit.part, "the aim is on the first shape");
        long all = m.Views.Values.Sum(v => (long)v.Paint.Length + v.Finish.Length);
        long before = System.GC.GetTotalAllocatedBytes(true);
        m.BeginBrush();
        m.Tools.Stamp(hit);
        m.EndStroke();
        long kept = System.GC.GetTotalAllocatedBytes(true) - before;
        Check.That(Painted(m, first.Id), "the stroke painted the shape aimed at");
        Check.That(kept < all / 2, $"the stroke set aside only what it painted: {kept >> 20} MB on a model whose paint is {all >> 20} MB");
        m.Undo();
        Check.That(!Painted(m, first.Id), "undo takes the stroke off");
        m.Redo();
        Check.That(Painted(m, first.Id), "redo lays it again");

        var other = m.Views.Values.First(v => v.Part.Id != first.Id);
        m.BeginStroke(other);
        m.Tools.FillPart(other);
        m.EndStroke();
        Check.That(Painted(m, other.Part.Id), "a fill covers its shape");
        m.Undo();
        Check.That(!Painted(m, other.Part.Id) && Painted(m, first.Id), "undo takes the fill off and leaves the stroke before it");
        m.DiscardUnsaved();
    }
}
