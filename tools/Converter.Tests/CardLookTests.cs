using KTable.Core.Model;
using SkiaSharp;

namespace KTable.Converter.Tests;

public sealed class CardLookTests : ConverterHarness
{
    [Fact]
    public void A_card_whose_picture_is_seen_through_comes_over_cut_along_its_picture_and_a_solid_or_specked_one_keeps_its_card_shape()
    {
        const int Cell = 20, Radius = 8;
        var cfg = TempConfig();
        const string Counters = "http://a/counters.png", Back = "http://a/back.png";
        static bool OnDisc(int x, int y) => (x - Cell / 2) * (x - Cell / 2) + (y - Cell / 2) * (y - Cell / 2) < Radius * Radius;
        LocalPicture(cfg, Counters, 3 * Cell, Cell, (x, y) => (x / Cell) switch
        {
            0 => OnDisc(x, y) ? SKColors.Red : SKColors.Transparent,
            1 => SKColors.Green,
            _ => x == 2 * Cell && y == 0 ? SKColors.Transparent : SKColors.Blue,
        });
        LocalPicture(cfg, Back, 8, 8, (_, _) => SKColors.Gray);
        var rep = new Report();
        var defs = new DefFactory(cfg, new AssetStore(cfg, rep), rep);
        var pack = new PackOut(cfg.Output, "t", "T", "t", null);
        PieceDef Counter(string name, int cell) => defs.DefFor(new ModuleObj(ConverterTests.Card(name, 3, cell, Counters, Back, 3, 1)), pack)!.Def;

        var (disc, solid, specked) = (Counter("Disc", 0), Counter("Solid", 1), Counter("Specked", 2));

        Assert.Equal(("alpha", "rounded", "rounded"), (disc.Shape, solid.Shape, specked.Shape));
        using var cut = SKBitmap.Decode(Path.Combine(pack.Dir, pack.M.Assets[disc.Image!].File));
        Assert.Equal((0, 255), (cut.GetPixel(0, 0).Alpha, cut.GetPixel(Cell / 2, Cell / 2).Alpha));
        Assert.True(1.0 / (Cell * Cell) < DefFactory.SeenThroughShare);
        Assert.Equal((disc.Size, new Size2(disc.Size.H / 2, disc.Size.H / 2)), (solid.Size, disc.LocalUnit!.Value));
        Assert.Null(solid.LocalUnit);
        Assert.NotNull(disc.Back);
    }
}
