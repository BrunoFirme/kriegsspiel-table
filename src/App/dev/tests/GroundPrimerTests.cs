using System.IO;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Protocol;

namespace KTable.App;

static class GroundPrimerTests
{
    const double GroundSide = 100, MetresPerUnit = 50, SettleSeconds = 2;

    [NodeTest]
    static Task The_ground_is_prepared_once_for_a_build_and_a_card_and_again_for_another(TestRunner r)
    {
        string folder = Path.Combine(Path.GetTempPath(), "ktable-primer-" + System.Guid.NewGuid().ToString("N")), file = Path.Combine(folder, "ground-prepared.txt");
        Directory.CreateDirectory(folder);
        try
        {
            string first = GroundPrimer.Made("0.9.97 beta, release build aaaa"), next = GroundPrimer.Made("0.9.98 beta, release build bbbb");
            Check.That(first != next, "another build is another preparation");
            Check.That(GroundPrimer.Stale(first, file), "nothing prepared yet");
            GroundPrimer.Mark(first, file);
            Check.That(!GroundPrimer.Stale(first, file), "the same build on the same card is prepared");
            Check.That(GroundPrimer.Stale(next, file), "an update prepares again");
            Check.That(GroundPrimer.Line.Split(' ').Length <= 4, "the line on the curtain is short");
        }
        finally { Directory.Delete(folder, true); }
        return Task.CompletedTask;
    }

    [ScreenTest]
    static async Task Ground_added_after_the_preparation_compiles_nothing_for_its_tiles(TestRunner r)
    {
        await GroundPrimer.Prepare(r);
        var h = await HudTests.Host(r, pieces: 0);
        h.S.Do(new SetCalibration { UnitsPerMeter = 1 / MetresPerUnit, Units = h.S.View.Calibration.Units });
        await r.Seconds(SettleSeconds);
        ulong before = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
        h.Hud.Map.Reliefs.AddBlank(GroundSide, GroundSide);
        await r.Seconds(SettleSeconds);
        Check.That(h.S.View.Sheets.Count == 1, "the ground is on the table");
        Check.That(GroundTiles.DeepestBaked >= 0, "its tiles were painted");
        ulong after = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
        Check.Equal(before, after, "2D programs compiled while the ground was added");
    }
}
