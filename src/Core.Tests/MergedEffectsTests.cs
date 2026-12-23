using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Core.Tests;

public class MergedEffectsTests
{
    const string U = Layers.Umpire, Std = "std.effects.";

    [Theory]
    [InlineData("torpedo-track-light", "torpedo-track", 0.4768, 1, 1, 1)]
    [InlineData("torpedo-track-faint", "torpedo-track", 0.25, 1, 1, 1)]
    [InlineData("torpedo-spread-light", "torpedo-spread", 0.4768, 1, 1, 1)]
    [InlineData("torpedo-spread-faint", "torpedo-spread", 0.25, 1, 1, 1)]
    [InlineData("rain-shower", "rain", null, 1, 1, 1)]
    [InlineData("heavy-rain", "rain", 2.2, 1, 1, 1)]
    [InlineData("cavalry-melee", "melee", 1.6, 1, 4.0 / 3, 5.0 / 3)]
    [InlineData("burning-farm", "burning-buildings", null, 1, 1, 1)]
    [InlineData("burning-village", "burning-buildings", 2.0, 2.5, 1, 1)]
    public void A_saved_piece_of_a_merged_kind_opens_as_the_one_kind_at_its_strength_and_size(string was, string now, double? intensity, double scale, double wide, double deep)
    {
        var p = Json.Deserialize<PieceInstance>($$"""{ "id": "p-000001", "def": "{{Std + was}}", "scale": 2, "wide": 1.5 }""");
        Assert.Equal((Std + now, intensity), (p.Def, p.Intensity));
        Assert.Equal((2 * scale, 1.5 * wide, deep), (p.Scale, p.WideBy, p.DeepBy));
        Assert.Contains(Std + was, MergedEffects.Earlier(Std + now));
        var again = Json.Deserialize<PieceInstance>(Json.Serialize(p));
        Assert.Equal((p.Def, p.Intensity, p.Scale, p.WideBy, p.DeepBy), (again.Def, again.Intensity, again.Scale, again.WideBy, again.DeepBy));
    }

    [Fact]
    public void A_piece_of_another_pack_or_of_a_kind_that_was_not_merged_is_left_alone()
    {
        foreach (var def in new[] { "user.mine.heavy-rain", Std + "torpedo-track", Std + "melee", Std + "snowfall", "heavy-rain" })
        {
            var p = Json.Deserialize<PieceInstance>(Json.Serialize(new PieceInstance { Id = "p-000001", Def = def }));
            Assert.Equal((def, null, 1.0), (p.Def, p.Intensity, p.Scale));
        }
    }

    [Fact]
    public void An_intensity_a_heavy_rain_already_had_counts_on_top_and_stays_in_range()
    {
        PieceInstance Read(double intensity) => Json.Deserialize<PieceInstance>(Json.Serialize(new PieceInstance { Id = "p-000001", Def = Std + "rain", Intensity = intensity }).Replace("effects.rain", "effects.heavy-rain"));
        Assert.Equal(1.1, Read(0.5).Intensity!.Value, 9);
        Assert.Equal(EffectIntensity.Most, Read(3).Intensity);
    }

    [Fact]
    public void A_spawn_or_a_change_of_kind_naming_a_merged_piece_takes_its_strength_and_size_and_undo_gives_all_back()
    {
        var g = CoreSamples.State();
        Assert.Null(StateMachine.Apply(g, new SpawnPiece { Layer = U, Id = "p-000901", Def = Std + "heavy-rain" }, out _));
        Assert.Equal((Std + "rain", (double?)2.2), (g.Find(U, "p-000901")!.Def, g.Find(U, "p-000901")!.Intensity));
        var p = g.Find(U, "p-000001")!;
        var was = (p.Def, p.Intensity, p.Scale, p.WideBy, p.DeepBy);
        foreach (var kind in new[] { "burning-village", "cavalry-melee" })
        {
            Assert.Null(StateMachine.Apply(g, new SetDef { Layer = U, Id = p.Id, Def = Std + kind }, out var back));
            Assert.NotNull(p.Intensity);
            Assert.NotEqual((was.Scale, was.WideBy), (p.Scale, p.WideBy));
            Assert.Null(StateMachine.Apply(g, back!, out _));
            Assert.Equal(was, (p.Def, p.Intensity, p.Scale, p.WideBy, p.DeepBy));
        }
    }
}
