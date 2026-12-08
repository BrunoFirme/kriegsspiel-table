using System.Threading.Tasks;
using Godot;
using KTable.Client.Studio;

namespace KTable.App;

static class StudioPickTests
{
    [ScreenTest]
    static async Task The_colour_picker_reads_the_colour_under_it_without_flattening_the_whole_picture(TestRunner r)
    {
        var h = await StudioTests.Open(r);
        h.Studio.Select(h.Studio.Pack.Pieces[0], frame: true);
        await h.Studio.SetViewAsync("paint");
        await r.Frames(6);
        var c = h.Studio.Canvas;
        c.AddLayer(new ArtLayer { Name = "Signs", Kind = "paint" });
        var layer = c.Sel!;
        float w = c.R.Doc.W, t = c.R.Doc.H;
        layer.Ops.Add(new PaintOp { K = "shape", P = new() { 0, 0, w / 2, 0, w / 2, t / 2, 0, t / 2 }, W = 0, Fc = "#ff0000ff", S = "rect" });
        layer.Ops.Add(new PaintOp { K = "shape", P = new() { w / 2, t / 2, w, t / 2, w, t, w / 2, t }, W = 0, Fc = "#0000ffff", S = "rect" });
        c.Refresh(layer);
        await r.Frames(4);
        Color? picked = null;
        c.InkPicked += (ink, _) => picked = ink;
        await c.Pick(new Vector2(w / 4, t / 4), false);
        Check.That(picked is { R: > 0.9f, G: < 0.1f, B: < 0.1f }, $"over the red quarter it picks red: {picked}");
        await c.Pick(new Vector2(w * 3 / 4, t * 3 / 4), false);
        Check.That(picked is { B: > 0.9f, R: < 0.1f }, $"over the blue quarter it picks blue: {picked}");
        Check.That(!c.Flattened, "neither pick flattened the whole picture to read one dot");
        picked = null;
        await c.Pick(new Vector2(w * 2, t * 2), false);
        Check.That(picked == null, "off the picture it picks nothing");
    }
}
