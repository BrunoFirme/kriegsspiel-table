using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class MapBoxExactTests
{
    const string U = Layers.Umpire;
    const double Wide = 40, Deep = 22.5, Tall = 3, Within = 0.75;
    const int Pixels = 2048, Reach = 40, Fewest = 100;
    const float Strong = 0.6f, Weak = 0.35f;

    static void Marks(PackageStore store)
    {
        var pack = new PackManifest { Id = "marks", Name = "Marks" };
        store.RegisterDef(pack, new PieceDef { Id = "flat", Name = "Flat", Size = new Size2(0.4, 0.4), Thickness = 0.02, Tint = "#FF0000", TintsPictures = true });
        store.RegisterDef(pack, new PieceDef { Id = "tall", Name = "Tall", Size = new Size2(0.4, 0.4), Thickness = Tall, Tint = "#0000FF", TintsPictures = true });
    }

    static (Vector2 middle, int count) Seen(Image img, Vector2 about, bool tall)
    {
        double x = 0, y = 0;
        int count = 0;
        for (int j = Math.Max(0, (int)about.Y - Reach); j < Math.Min(img.GetHeight(), (int)about.Y + Reach); j++)
            for (int i = Math.Max(0, (int)about.X - Reach); i < Math.Min(img.GetWidth(), (int)about.X + Reach); i++)
            {
                var p = img.GetPixel(i, j);
                if (!(tall ? p.B > Strong && p.R < Weak && p.G < Weak : p.R > Strong && p.G < Weak && p.B < Weak)) continue;
                x += i + 0.5;
                y += j + 0.5;
                count++;
            }
        return (count > 0 ? new Vector2((float)(x / count), (float)(y / count)) : Vector2.Zero, count);
    }

    [ScreenTest]
    static async Task A_picture_from_straight_above_puts_every_piece_on_its_own_pixel_from_edge_to_edge_however_tall_it_stands(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, packs: new[] { "marks" }, prepare: Marks);
        var placed = new List<(Vec2 at, bool tall)>();
        foreach (double across in new[] { -0.48, -0.25, 0, 0.25, 0.48 })
            foreach (double up in new[] { -0.45, 0, 0.45 })
            {
                var at = new Vec2(across * Wide, up * Deep);
                h.S.Do(new SpawnPiece { Layer = U, Def = up == 0 ? "tall" : "flat", Id = "m" + placed.Count, Pos = at });
                placed.Add((at, up == 0));
            }
        await r.Frames(10);
        var picture = MapView.Picture(Wide, Deep, Pixels);
        var img = await MapView.Shot(h.Hud, h.Table, new Vec2(0, 0), Deep, picture) ?? throw new TestFailure("the picture is taken");
        Check.Equal(picture, new Vector2I(img.GetWidth(), img.GetHeight()), "at the size asked");
        foreach (var (at, tall) in placed)
        {
            var want = MapView.Pixel(at, new Vec2(0, 0), Wide, Deep, picture);
            var (middle, count) = Seen(img, want, tall);
            Check.That(count > Fewest && Math.Abs(middle.X - want.X) < Within && Math.Abs(middle.Y - want.Y) < Within,
                FormattableString.Invariant($"the {(tall ? "tall" : "flat")} piece at {at.X:0.##}, {at.Z:0.##} shows at {want.X:0.0}, {want.Y:0.0}: {count} pixels about {middle.X:0.0}, {middle.Y:0.0}"));
        }
    }
}
