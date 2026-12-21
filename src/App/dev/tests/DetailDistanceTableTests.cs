using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class DetailDistanceTableTests
{
    const string U = Layers.Umpire;

    static T Beside<T>(Node within, string label) where T : Control =>
        WindowTests.Descendants(within).OfType<Label>().First(l => l.Text == label).GetParent().GetChildren().OfType<T>().First();

    static string Shown(Node within, string label) =>
        WindowTests.Descendants(within).OfType<Label>().First(l => l.Text == label).GetParent().GetChildren().OfType<LineEdit>().First().Text;

    [NodeTest]
    static async Task The_detail_distance_row_sets_its_five_rows_and_reads_Custom_once_one_is_moved(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var cfg = h.Hud.Ctx.Cfg;
        var root = h.Hud.GetTree().Root;
        try
        {
            DetailDistance.Presets[1].Set.Into(cfg);
            h.Table.ApplyGraphics();
            var before = WindowTests.Descendants(root).OfType<Window>().Where(w => w.Visible).ToList();
            ((IHudShell)h.Hud).ShowSettings();
            await r.Frames(3);
            var window = WindowTests.Descendants(root).OfType<Window>().Where(w => w.Visible).Except(before).First();
            var pick = Beside<OptionButton>(window, "Detail distance");
            Check.Equal("Usual", pick.Text, "a PC on its usual distances reads Usual");
            int everything = DetailDistance.Presets.Length - 1;
            pick.Select(everything);
            pick.EmitSignal(OptionButton.SignalName.ItemSelected, everything);
            await r.Frames(2);
            Check.That(cfg.PieceDetail == Settings.PieceDetailOff && cfg.RaisedDetailM == Settings.RaisedDetailMost && cfg.LetteringReach == Settings.ReachOff,
                $"Everything takes each row to its far end: {cfg.PieceDetail}, {cfg.RaisedDetailM}, {cfg.LetteringReach}");
            Check.That(Beside<HSlider>(window, "Piece detail").Value == Settings.PieceDetailOff && Beside<HSlider>(window, "Building detail").Value == Settings.RaisedDetailMost,
                "and the rows show where it put them");
            Check.Equal("no limit", Shown(window, "Piece detail"), "the far end of Piece detail reads no limit");
            Check.Equal(0f, h.Table.GetViewport().MeshLodThreshold, "a model then keeps its full shape at any distance");
            Check.Equal(Settings.PieceDetailOff, h.S.Art.Look.Detail, "and the pieces on the table take it at once");
            pick.Select(0);
            pick.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            await r.Frames(2);
            Check.That(Beside<HSlider>(window, "Lettering reach").Value < Settings.ReachOff && Beside<HSlider>(window, "Lamp reach").Value < Settings.LampReachOff,
                "Low pulls lettering and lamps in");
            Check.Equal(2f, h.Table.GetViewport().MeshLodThreshold, "and lets a model go lighter at half the usual distance");
            Check.Equal(DetailDistance.Presets[0].Set.LetteringReach, h.S.Art.Look.LetteringReach, "the lettering follows the preset with no second click");
            Beside<HSlider>(window, "Building detail").Value = Settings.RaisedDetailUsual + 100;
            await r.Frames(2);
            Check.Equal("Custom", pick.Text, "a row moved by hand leaves the presets");
            Check.Equal(-1, pick.Selected, "with none of them picked");
            Beside<HSlider>(window, "Building detail").Value = DetailDistance.Presets[0].Set.RaisedDetailM;
            await r.Frames(2);
            Check.Equal("Low", pick.Text, "and moved back it reads its preset again");
            window.QueueFree();
        }
        finally
        {
            DetailDistance.Presets[1].Set.Into(cfg);
            cfg.Save();
            h.Table.ApplyGraphics();
        }
    }

    [NodeTest]
    static async Task Piece_detail_moves_where_a_flat_piece_turns_to_its_print_and_no_limit_never_turns_it(TestRunner r)
    {
        var h = await HudTests.Host(r);
        var cfg = h.Hud.Ctx.Cfg;
        static int Prints(PieceNode n) => WindowTests.Descendants(n).OfType<GeometryInstance3D>().Count(g => g.Visible && g.VisibilityRangeBegin > 0);
        static bool BodyEndsAt(PieceNode n, float range) =>
            WindowTests.Descendants(n).OfType<GeometryInstance3D>().Any(g => g.VisibilityRangeBegin == 0 && Mathf.IsEqualApprox(g.VisibilityRangeEnd, range));
        try
        {
            DetailDistance.Presets[1].Set.Into(cfg);
            h.Table.ApplyGraphics();
            h.Table.Selection.Set(new[] { "p1" });
            var node = h.Table.Pieces.NodeOf(U, "p1") ?? throw new TestFailure("the piece is on the table");
            float usual = node.BodyRange();
            Check.That(usual > 0 && Prints(node) >= 1 && BodyEndsAt(node, usual), $"as usual a flat piece is a body out to {usual} and a print beyond");
            cfg.PieceDetail = 2;
            h.Table.ApplyGraphics();
            await r.Frames(2);
            var twice = h.Table.Pieces.NodeOf(U, "p1")!;
            Check.That(Mathf.IsEqualApprox(twice.BodyRange(), usual * 2) && BodyEndsAt(twice, usual * 2), $"at 2× its body reaches twice as far: {twice.BodyRange()}");
            Check.That(h.Table.Selected.Contains("p1"), "the piece stays selected through the change");
            cfg.PieceDetail = Settings.PieceDetailOff;
            h.Table.ApplyGraphics();
            await r.Frames(2);
            var always = h.Table.Pieces.NodeOf(U, "p1")!;
            Check.That(always.BodyRange() == 0 && Prints(always) == 0, "with no limit the body never ends and no print is drawn in its place");
        }
        finally
        {
            DetailDistance.Presets[1].Set.Into(cfg);
            cfg.Save();
            h.Table.ApplyGraphics();
        }
    }
}
