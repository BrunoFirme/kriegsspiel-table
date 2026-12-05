using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using Json = KTable.Core.Json;

namespace KTable.App;

static class SheetRefusedTests
{
    const int TileSide = 256, LoadFrames = 120, PastAnyCard = 40000, Small = 64;

    static void TwoLevelPicture(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "test", "tiles", "pic");
        var index = new TileIndex { TileSize = TileSide, SourceW = 2 * TileSide, SourceH = TileSide, Ext = "png" };
        index.Levels.Add(new TileLevel { Level = 0, W = 2 * TileSide, H = TileSide, Cols = 2, Rows = 1 });
        index.Levels.Add(new TileLevel { Level = 1, W = TileSide, H = TileSide / 2, Cols = 1, Rows = 1 });
        foreach (var lv in index.Levels)
        {
            Directory.CreateDirectory(Path.Combine(dir, lv.Level.ToString()));
            for (int x = 0; x < lv.Cols; x++)
            {
                using var img = Image.CreateEmpty(Math.Min(TileSide, lv.W - x * TileSide), lv.H, false, Image.Format.Rgba8);
                img.Fill(new Color(0.4f, 0.6f, 0.3f));
                img.SavePng(Path.Combine(dir, lv.Level.ToString(), $"{x}_0.png"));
            }
        }
        Json.Save(Path.Combine(dir, "index.json"), index);
    }

    static async Task<(HudTests.Rig h, SheetNode node)> Loaded(TestRunner r, Predicate<Texture2DArray> onCard)
    {
        SheetPicture.OnCard = onCard;
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: TwoLevelPicture);
        Check.That(h.Table.Sheets.TryGet(h.S.View.Sheets[0].Id, out var node), "the sheet has a node");
        for (int i = 0; i < LoadFrames && !node.Loaded; i++) await r.Frame();
        Check.That(node.Loaded && node.Picture != null, "the sheet's picture settled");
        return (h, node);
    }

    [NodeTest]
    static async Task A_map_picture_the_card_refuses_at_full_detail_shows_at_the_finest_level_it_holds(TestRunner r)
    {
        try
        {
            var (h, node) = await Loaded(r, t => t.GetWidth() < 2 * TileSide);
            var pic = node.Picture!;
            Check.Equal(1, pic.Level, "the coarser level the card held is shown");
            Check.That(pic.Texture != null && !pic.Unshown, "with its picture on the card");
            Check.That(h.Hud.Top.Said!.Text.Contains("only at lower detail"), "the top line says so: " + h.Hud.Top.Said.Text);
            pic.Want(0);
            Check.That(pic.Target == 1 && pic.Done, "a later plan does not ask the card again for the level it refused");
        }
        finally { SheetPicture.OnCard = SheetPicture.Held; }
    }

    [NodeTest]
    static async Task A_map_picture_the_card_refuses_at_every_level_stays_unpictured_and_is_named_on_the_top_line(TestRunner r)
    {
        try
        {
            var (h, node) = await Loaded(r, _ => false);
            var pic = node.Picture!;
            Check.That(pic.Unshown && pic.Texture == null && pic.Level < 0, "no picture is kept that the card does not hold");
            Check.That(h.Hud.Top.Said!.Text.Contains("refused map"), "the top line names the refusal: " + h.Hud.Top.Said.Text);
            pic.Want(0);
            await r.Frames(4);
            Check.That(pic.Unshown && pic.Done, "and it is not asked for again");
        }
        finally { SheetPicture.OnCard = SheetPicture.Held; }
    }

    [ScreenTest]
    static Task A_picture_wider_than_any_card_allows_is_seen_as_refused(TestRunner r)
    {
        Check.That(!SheetPicture.Held(Made(PastAnyCard)), "a texture the card could not make is caught though the engine reports it made");
        Check.That(SheetPicture.Held(Made(Small)), "an ordinary texture is held");
        return Task.CompletedTask;

        static Texture2DArray Made(int w)
        {
            using var img = Image.CreateEmpty(w, Small, false, Image.Format.Rgba8);
            var texture = new Texture2DArray();
            Check.Equal(Error.Ok, texture.CreateFromImages(new Godot.Collections.Array<Image> { img }), "the engine reports the texture made");
            return texture;
        }
    }
}
