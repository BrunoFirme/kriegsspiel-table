using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Effects;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class EffectStrengthTests
{
    const string U = Layers.Umpire;
    const double Close = 0.001;
    static readonly Vector2 At = new(300, 300);

    static string Std(string name) => FirmeEffects.PackId + "." + name;

    [NodeTest]
    static async Task The_standard_effects_come_once_each_and_the_ones_merged_open_at_the_size_and_strength_they_had(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { FirmeEffects.PackId }, prepare: StandardPacks.Ensure);
        await r.Frame();
        var pack = t.S.Store.Pack(FirmeEffects.PackId)!;
        var merged = new (string Was, string Now, float W, float H)[]
        {
            ("torpedo-track-light", "torpedo-track", 0.3f, 10), ("torpedo-track-faint", "torpedo-track", 0.3f, 10), ("torpedo-spread-light", "torpedo-spread", 3, 10),
            ("torpedo-spread-faint", "torpedo-spread", 3, 10), ("rain-shower", "rain", 12, 12), ("heavy-rain", "rain", 12, 12), ("cavalry-melee", "melee", 4, 2.5f),
            ("burning-farm", "burning-buildings", 2, 2), ("burning-village", "burning-buildings", 5, 5),
        };
        foreach (var (was, now, w, h) in merged)
        {
            Check.That(pack.Pieces.All(d => d.Id != Std(was)), $"{was} is no longer a piece of its own");
            Check.Equal(Std(now), t.S.Store.Def(Std(was))?.Id, $"{was} is found under {now}");
            t.S.Do(new SpawnPiece { Layer = U, Def = Std(was), Id = was, Pos = new Vec2(0, 0) });
            await r.Frames(3);
            var node = t.Node(was);
            Check.Equal(Std(now), node.Piece.Def, $"{was} is placed as {now}");
            Check.That(System.Math.Abs(node.Footprint.X - w) < Close && System.Math.Abs(node.Footprint.Y - h) < Close, $"{was} covers what it covered: {node.Footprint}");
            Check.That(node.Emitters > 0, $"{was} plays");
        }
        Check.That(t.Errors.Count == 0, "no command refused: " + string.Join("; ", t.Errors));
    }

    static List<string> Sliders(PopupPanel card) => WindowTests.Descendants(card).OfType<HSlider>().Where(s => s.IsVisibleInTree())
        .Select(s => WindowTests.Descendants(s.GetParent().GetParent()).OfType<Label>().First().Text).ToList();

    [NodeTest]
    static async Task An_effect_s_card_has_its_strength_under_Play_and_a_prop_keeps_its_fire_s_under_Options(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, prepare: StandardPacks.Ensure, packs: new[] { FirmeEffects.PackId });
        PopupPanel Card() => WindowTests.Descendants(h.Hud.Ctx.Root).OfType<PopupPanel>().First(p => p.Visible);
        async Task<List<string>> Of(params string[] kinds)
        {
            foreach (var k in kinds) if (h.S.View.Find(U, k) == null) h.S.Do(new SpawnPiece { Layer = U, Def = Std(k), Id = k, Pos = new Vec2(0, 0) });
            await r.Frames(3);
            h.Hud.Menus.Shown?.Pop.Hide();
            await r.Frames(3);
            h.Table.Selection.Set(kinds);
            h.Hud.Menus.Show(At, h.Table.Pieces.NodeOf(U, kinds[0]));
            await r.Frames(3);
            return Sliders(Card());
        }
        foreach (var (kind, sliders) in new[]
        {
            ("rain", "Intensity"), ("torpedo-track", "Intensity"), ("melee", "Intensity"), ("embers", "Intensity"), ("morning-mist", "Smoke"), ("cavalry-dust", "Dust"), ("burning-buildings", "Intensity, Smoke"),
            ("bivouac", ""),
        })
            Check.Equal(sliders, string.Join(", ", await Of(kind)), $"what the first page of {kind} offers");
        Check.Equal("Intensity", string.Join(", ", await Of("rain", "torpedo-track")), "two effects share one slider");
        var slider = WindowTests.Descendants(Card()).OfType<HSlider>().First(s => s.IsVisibleInTree());
        slider.Value = 2;
        await r.Frames(3);
        Check.That(h.S.View.Find(U, "rain")!.Intensity is 2 && h.S.View.Find(U, "torpedo-track")!.Intensity is 2, "and it sets both");
        await Of("bivouac");
        h.Hud.Menus.Shown!.Open(MenuCards.OptionsPage);
        await r.Frames(3);
        Check.That(Sliders(Card()).Contains("Intensity") && Sliders(Card()).Contains("Smoke"), "a prop with a fire has them under Options");
        Card().Hide();
    }

    [NodeTest]
    static async Task Every_effect_on_the_shelf_can_be_made_weaker_or_stronger(TestRunner r)
    {
        foreach (var p in FirmeEffects.Presets)
            Check.That(EffectKinds.HasIntensity(p.Fx) || EffectKinds.HasSmokeSetting(p.Fx), p.Name);
        var twins = FirmeEffects.Presets.GroupBy(p => (p.Fx.Kind, EffectKinds.Mode(p.Fx), p.Fx.Color, p.W, p.H)).Where(g => g.Count() > 1 && g.Key.Kind is "wake" or "rain" or "melee" or "fire").ToList();
        Check.That(twins.Count == 0, "no two differ by strength alone: " + string.Join("; ", twins.Select(g => string.Join(", ", g.Select(p => p.Name)))));
        await r.Frame();
    }
}
