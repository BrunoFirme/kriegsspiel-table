using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.App;

static class SheetWholeTests
{
    const int W = 2048, H = 1536, Channels = 4, TileSide = 256, SettleFrames = 20;
    const double Wide = 20, MostOff = 8;
    const float JpegQuality = 0.9f;
    const ulong LoadMsec = 60000;

    static string Scratch()
    {
        var root = Path.Combine(Path.GetTempPath(), "ktable-sheet-whole", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    static Image Painted(int w, int h)
    {
        var data = new byte[w * h * Channels];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * Channels;
                (data[i], data[i + 1], data[i + 2], data[i + 3]) = ((byte)(x * 3 + y), (byte)(y * 5 + x / 7), (byte)((x ^ y) * 3), 255);
            }
        return Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
    }

    static string Saved(string root, string name, int w, int h)
    {
        using var img = Painted(w, h);
        string path = Path.Combine(root, name);
        if (name.EndsWith(".png", StringComparison.Ordinal)) img.SavePng(path);
        else img.SaveJpg(path, JpegQuality);
        return path;
    }

    static (string Tiles, TileIndex Index, string Sha) Imported(string root, string picture)
    {
        var (package, sha, _, _) = SheetImporter.Import(picture, root);
        string tiles = Path.Combine(root, package, "tiles", sha);
        return (tiles, TileIndex.Load(Path.Combine(tiles, "index.json")), sha);
    }

    static bool Same(string a, string b) => File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    [NodeTest]
    static Task A_picture_is_kept_as_it_came_and_only_its_small_sizes_are_cut_into_tiles(TestRunner r)
    {
        var root = Scratch();
        string picture = Saved(root, "map.png", W, H);
        var (tiles, index, _) = Imported(root, picture);
        Check.That(Same(Path.Combine(tiles, "whole.png"), picture), "the picture is in the map's folder byte for byte");
        Check.That(index.Whole == "whole.png" && index.Tiled == 1 && index.Levels.Count == 4, $"its index says so, and that tiles begin at half size: {index.Whole} {index.Tiled} {index.Levels.Count}");
        Check.That(index.Levels[0] is { W: W, H: H } && index.FromWhole(0) && !index.FromWhole(1), "the full size comes from the picture, the half size from tiles");
        Check.That(!Directory.Exists(Path.Combine(tiles, "0")), "no tiles are cut at the full size");
        Check.Equal(12, Directory.GetFiles(Path.Combine(tiles, "1")).Length, "tiles of the half size");
        Check.That(Directory.Exists(Path.Combine(tiles, "2")) && Directory.Exists(Path.Combine(tiles, "3")), "and of the smaller sizes");
        Check.That(!Directory.Exists(Path.Combine(root, SheetImporter.Package, "assets")), "no second copy of the picture is kept");
        using var half = SheetPicture.Opened(picture, 1)!;
        using var corner = SheetPicture.Tile(Path.Combine(tiles, "1", "0_0.webp"))!;
        using var cut = half.GetRegion(new Rect2I(0, 0, TileSide, TileSide));
        Check.That(corner.GetData().AsSpan().SequenceEqual(cut.GetData()), "a preview of a picture that lost nothing is exact");
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_jpeg_is_kept_byte_for_byte_and_its_previews_are_stored_the_jpeg_s_way(TestRunner r)
    {
        var root = Scratch();
        string picture = Saved(root, "map.jpg", W, H);
        var (tiles, index, _) = Imported(root, picture);
        Check.That(index.Whole == "whole.jpg" && Same(Path.Combine(tiles, "whole.jpg"), picture), "the JPEG is in the map's folder byte for byte");
        string first = Path.Combine(tiles, "1", "0_0.webp"), exact = Path.Combine(root, "exact.webp");
        using var tile = SheetPicture.Tile(first)!;
        using var half = SheetPicture.Opened(picture, 1)!;
        using var cut = half.GetRegion(new Rect2I(0, 0, TileSide, TileSide));
        cut.SaveWebp(exact);
        long stored = new FileInfo(first).Length, lossless = new FileInfo(exact).Length;
        Check.That(stored < lossless / 2, $"a preview of a JPEG takes {stored} bytes where an exact one takes {lossless}");
        byte[] a = tile.GetData(), b = cut.GetData();
        long off = 0;
        for (int i = 0; i < a.Length; i++) off += Math.Abs(a[i] - b[i]);
        Check.That(off / (double)a.Length < MostOff, $"and stays close to the picture: {off / (double)a.Length:0.00} levels off on average");
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_small_picture_and_one_too_wide_for_one_texture_are_cut_into_tiles_at_every_size_as_before(TestRunner r)
    {
        var root = Scratch();
        var (small, smallIndex, sha) = Imported(root, Saved(root, "small.png", 800, 600));
        Check.That(smallIndex.Whole == null && smallIndex.Tiled == 0 && Directory.GetFiles(Path.Combine(small, "0")).Length == 12, "a picture of few tiles is all tiles");
        Check.That(File.Exists(Path.Combine(root, SheetImporter.Package, "assets", sha + ".png")), "with the picture kept beside them as before");
        var (wide, wideIndex, _) = Imported(root, Saved(root, "wide.png", 8300, 40));
        Check.That(wideIndex.Whole == null && Directory.GetFiles(Path.Combine(wide, "0")).Length == 33, "a picture wider than one texture is all tiles too");
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task The_picture_kept_whole_gives_the_same_full_size_as_tiles_cut_from_it(TestRunner r)
    {
        var root = Scratch();
        string picture = Saved(root, "map.png", W, H), cutDir = Path.Combine(root, "cut");
        using var img = Painted(W, H);
        var slicer = new TileSlicer(W, H, cutDir);
        byte[] all = img.GetData(), row = new byte[W * Channels];
        for (int y = 0; y < H; y++)
        {
            Array.Copy(all, y * W * Channels, row, 0, row.Length);
            slicer.PushRows(row, 1);
        }
        var cut = slicer.Finish();
        var lv = cut.Levels[0];
        var paths = new string[lv.Cols * lv.Rows];
        for (int y = 0; y < lv.Rows; y++)
            for (int x = 0; x < lv.Cols; x++)
                paths[y * lv.Cols + x] = Path.Combine(cutDir, "0", $"{x}_{y}.{cut.Ext}");
        var fromTiles = SheetPicture.Stitch(lv, cut.TileSize, paths, () => false);
        var fromWhole = SheetPicture.Shrunk(lv, picture, 0, () => false);
        Check.That(fromTiles is { Packed: true } && fromWhole is { Packed: true } && fromTiles.Alpha == fromWhole.Alpha && fromTiles.Parts == fromWhole.Parts, "both come packed alike");
        Check.That(fromTiles!.Imgs[0].GetData().AsSpan().SequenceEqual(fromWhole!.Imgs[0].GetData()), "and hold the same picture byte for byte");
        var half = SheetPicture.Shrunk(cut.Levels[1], picture, 1, () => false);
        Check.That(half is { Packed: true } && half.Imgs[0].GetWidth() == W / 2 && half.Imgs[0].GetHeight() == H / 2, "the half size comes from the same picture");
        Check.That(SheetPicture.Shrunk(cut.Levels[1], picture, 0, () => false) == null, "a picture of another size than its index says is refused");
        Check.That(SheetPicture.Shrunk(lv, Path.Combine(root, "none.png"), 0, () => false) == null, "and so is one that is not there");
        fromTiles.Dispose();
        fromWhole.Dispose();
        half!.Dispose();
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }

    static bool Calm(OfflineTable t) => t.Table.Sheets.Settled && t.Table.Sheets.Nodes.All(n => n.Picture is { Busy: false, Behind: false });

    static async Task Until(TestRunner r, Func<bool> done, Func<string> otherwise)
    {
        for (ulong since = Time.GetTicksMsec(); !done(); await r.Frame())
            if (Time.GetTicksMsec() - since > LoadMsec) throw new TestFailure(otherwise());
    }

    static async Task Forgotten(TestRunner r)
    {
        string kept = Path.Combine(KTable.Client.Caches.Display, "sheets");
        for (int last = -1, calm = 0; calm < SettleFrames; await r.Frame())
        {
            int files = Directory.Exists(kept) ? Directory.GetFiles(kept).Length : 0;
            calm = files == last ? calm + 1 : 0;
            last = files;
        }
        if (Directory.Exists(kept)) Directory.Delete(kept, true);
    }

    [NodeTest]
    static async Task A_sheet_kept_whole_comes_to_full_detail_and_without_its_picture_shows_its_largest_preview(TestRunner r)
    {
        string sha = "", tiles = "";
        var t = OfflineTable.Make(r, pieces: 0, prepare: s => (tiles, _, sha) = Imported(s.Root, Saved(s.Root, "map.png", W, H)),
            arrange: g => g.Sheets.Add(new SheetDef { Id = "s0", Image = sha, Package = SheetImporter.Package, Size = new Size2(Wide, Wide * H / W) }));
        await Until(r, () => Calm(t) && t.Table.Sheets.Nodes.Any(n => n.Picture is { Level: 0 }), () => "the sheet never came whole: " + t.Table.Sheets.Stats());
        await Forgotten(r);
        File.Move(Path.Combine(tiles, "whole.png"), Path.Combine(tiles, "aside.png"));
        t.Table.Sheets.Recut("s0");
        SheetNode? node = null;
        await Until(r, () => t.Table.Sheets.TryGet("s0", out node!) && node.Picture is { Level: 1, Busy: false, Stuck: true }, () => "the sheet never settled on its preview: " + t.Table.Sheets.Stats());
        Check.That(node!.Loaded && t.Table.Sheets.Settled, "a sheet whose picture is gone shows its largest preview and holds nothing up");
    }

    [NodeTest]
    static async Task A_picture_still_coming_from_the_host_is_shown_whole_once_it_arrives(TestRunner r)
    {
        string own = "";
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: s =>
        {
            var (tiles, _, _) = Imported(s.Root, Saved(s.Root, "map.png", W, H));
            own = Path.Combine(s.Root, SheetPackedTests.Package, "tiles", SheetPackedTests.Map);
            Directory.CreateDirectory(Path.GetDirectoryName(own)!);
            Directory.Move(tiles, own);
        });
        string id = h.S.View.Sheets[0].Id, whole = Path.Combine(own, "whole.png"), later = Path.Combine(own, "later.png");
        for (ulong since = Time.GetTicksMsec(); !(h.Table.Sheets.TryGet(id, out var first) && first.Picture is { Level: 0, Busy: false }); await r.Frame())
            if (Time.GetTicksMsec() - since > LoadMsec) throw new TestFailure("the sheet never came whole: " + h.Table.Sheets.Stats());
        await Forgotten(r);
        File.Move(whole, later);
        h.S.Assets.RequestRemote = (_, _) => { };
        h.Table.Sheets.Recut(id);
        await r.Frames(SettleFrames);
        Check.That(h.Table.Sheets.TryGet(id, out var waiting) && waiting.Picture is { Level: > 0 } && !waiting.Loaded, "while its picture is on the way the sheet shows a preview: " + h.Table.Sheets.Stats());
        File.Move(later, whole);
        h.S.Assets.FileArrived(SheetPackedTests.Package, Path.Combine("tiles", SheetPackedTests.Map, "whole.png"));
        for (ulong since = Time.GetTicksMsec(); waiting.Picture!.Level != 0; await r.Frame())
            if (Time.GetTicksMsec() - since > LoadMsec) throw new TestFailure("the picture arrived and the sheet never came whole: " + h.Table.Sheets.Stats());
        Check.That(waiting.Loaded, "and comes whole once the picture has arrived");
    }

    [NodeTest]
    static Task A_sheet_kept_whole_is_exported_and_pictured_from_its_picture(TestRunner r)
    {
        var root = Scratch();
        var (_, index, sha) = Imported(root, Saved(root, "map.png", W, H));
        var sheet = new SheetDef { Id = "a", Name = "a", Image = sha, Package = SheetImporter.Package, RotDeg = 180, Size = new Size2(W / 10.0, H / 10.0) };
        var sources = new List<SheetExport.Source> { new(sheet, index) };
        Check.That(SheetExportFile.Needed(sources[0]).ToList() is [var only] && only.EndsWith("whole.png", StringComparison.Ordinal), "the export needs one file of it, the picture");
        string png = Path.Combine(root, "out.png");
        SheetExportFile.Write(sources, SheetExport.FrameOf(sources), (package, rel) => Path.Combine(root, package, rel), png, () => false);
        using var read = Image.LoadFromFile(png);
        using var painted = Painted(W, H);
        Check.Equal((W, H), (read.GetWidth(), read.GetHeight()), "size of the exported picture");
        foreach (var (x, y) in new[] { (0, 0), (W - 1, H - 1), (1234, 777), (W - 1, 0), (300, 1500) })
            Check.Equal(painted.GetPixel(x, y).ToRgba32(), read.GetPixel(x, y).ToRgba32(), $"the exported picture at {x},{y}");
        var scenario = new Scenario { Id = "local.whole", Name = "Whole" };
        scenario.Sheets.Add(sheet);
        using var cover = ScenarioCards.Covering(new PackageStore(root), scenario, new Vector2I(W - 100, H - 100));
        Check.That(cover != null && cover.GetWidth() == W && cover.GetPixel(1234, 777).ToRgba32() == painted.GetPixel(1234, 777).ToRgba32(), "a title picture that needs the full size is taken from the picture too");
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_table_saved_as_a_scenario_takes_the_picture_kept_whole_with_it(TestRunner r)
    {
        var root = Scratch();
        var (_, _, sha) = Imported(root, Saved(root, "map.png", W, H));
        var game = new GameState { Name = "Whole" };
        game.Sheets.Add(new SheetDef { Id = "s-1", Name = "Map", Image = sha, Package = SheetImporter.Package });
        var dir = ScenarioFiles.SaveTable(new PackageStore(root), game, "Whole", null);
        string own = Path.Combine(root, "scenarios", dir, "tiles", sha);
        Check.That(File.Exists(Path.Combine(own, "whole.png")) && File.Exists(Path.Combine(own, "index.json")) && File.Exists(Path.Combine(own, "1", "0_0.webp")), "the scenario's folder holds the picture, its index and its previews");
        Check.That(!Directory.Exists(Path.Combine(own, "0")), "and no tiles of the full size");
        BestEffort.DeleteFolder(root);
        return Task.CompletedTask;
    }
}
