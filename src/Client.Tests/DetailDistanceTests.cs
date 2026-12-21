using KTable.Client.Prefs;

namespace KTable.Client.Tests;

public class DetailDistanceTests
{
    [Fact]
    public void A_fresh_PC_stands_on_Usual_and_each_preset_is_read_back_by_its_name()
    {
        var s = new Settings();
        Assert.Equal("Usual", DetailDistance.Presets[DetailDistance.PresetOf(s)].Name);
        foreach (var (name, set) in DetailDistance.Presets)
        {
            set.Into(s);
            Assert.Equal(name, DetailDistance.Presets[DetailDistance.PresetOf(s)].Name);
            Assert.Equal(set, DetailDistance.Of(s));
        }
        Assert.Equal(new[] { "Low", "Usual", "High", "Everything" }, DetailDistance.Presets.Select(p => p.Name));
    }

    [Fact]
    public void A_row_moved_off_its_preset_leaves_no_preset_and_moved_back_finds_it_again()
    {
        var s = new Settings();
        s.RaisedDetailM = Settings.RaisedDetailUsual + 50;
        Assert.Equal(-1, DetailDistance.PresetOf(s));
        s.RaisedDetailM = Settings.RaisedDetailUsual;
        s.PieceDetail = 1.5f;
        Assert.Equal(-1, DetailDistance.PresetOf(s));
        s.PieceDetail = Settings.PieceDetailUsual;
        Assert.Equal(1, DetailDistance.PresetOf(s));
    }

    [Fact]
    public void Each_preset_reaches_at_least_as_far_as_the_one_before_it_and_Everything_has_no_limit_left()
    {
        for (int i = 1; i < DetailDistance.Presets.Length; i++)
        {
            var (near, far) = (DetailDistance.Presets[i - 1].Set, DetailDistance.Presets[i].Set);
            Assert.True(far.PieceDetail >= near.PieceDetail && far.LetteringReach >= near.LetteringReach && far.RaisedReachM >= near.RaisedReachM);
            Assert.True(far.RaisedDetailM >= near.RaisedDetailM && far.LampReachM >= near.LampReachM);
        }
        var all = DetailDistance.Presets[^1].Set;
        Assert.Equal((Settings.PieceDetailOff, Settings.ReachOff, Settings.RaisedReachOff, Settings.RaisedDetailMost, Settings.LampReachOff),
            (all.PieceDetail, all.LetteringReach, all.RaisedReachM, all.RaisedDetailM, all.LampReachM));
    }

    [Fact]
    public void Piece_detail_scales_how_far_a_model_keeps_its_shape_and_a_flat_piece_its_body()
    {
        Assert.Equal(1f, DetailDistance.LevelPixels(Settings.PieceDetailUsual));
        Assert.Equal(0.5f, DetailDistance.LevelPixels(2));
        Assert.Equal(4f, DetailDistance.LevelPixels(Settings.PieceDetailLeast));
        Assert.Equal(0f, DetailDistance.LevelPixels(Settings.PieceDetailOff));
        Assert.Equal(80f, DetailDistance.BodyRange(1, 1));
        Assert.Equal(30f, DetailDistance.BodyRange(0.1f, 1));
        Assert.Equal(1500f, DetailDistance.BodyRange(100, 1));
        Assert.Equal(160f, DetailDistance.BodyRange(1, 2));
        Assert.Equal(40f, DetailDistance.BodyRange(1, 0.5f));
        Assert.Equal(0f, DetailDistance.BodyRange(1, Settings.PieceDetailOff));
        Assert.True(DetailDistance.Unlimited(Settings.PieceDetailOff) && !DetailDistance.Unlimited(Settings.PieceDetailOff - 0.25f));
    }
}
