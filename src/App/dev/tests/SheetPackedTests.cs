using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.App;

static class SheetPackedTests
{
    const int LoadFrames = 900, Channels = 4, Wide = 700, Deep = 300, SettleFrames = 20;
    const ulong LabelWaitMsec = 2200;
    const float Near = 1, Steep = -1.4f;
    internal const string Map = "pic", Package = "test";

    static string TilesOf(string root) => Path.Combine(root, Package, "tiles", Map);

    internal static void Painted(PackageStore store, int w, int h, bool holes)
    {
        var slicer = new TileSlicer(w, h, TilesOf(store.Root));
        var row = new byte[w * Channels];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool hole = holes && (x / 40 + y / 40) % 3 == 0;
                int i = x * Channels;
                (row[i], row[i + 1], row[i + 2], row[i + 3]) = ((byte)(x * 7 + y), (byte)(y * 5 + x / 3), (byte)((x ^ y) * 3), hole ? (byte)0 : (byte)255);
            }
            slicer.PushRows(row, 1);
        }
        slicer.Finish();
    }

    static string[] Tiles(string root, TileIndex index, int level)
    {
        var lv = index.Levels[level];
        var paths = new string[lv.Cols * lv.Rows];
        for (int y = 0; y < lv.Rows; y++)
            for (int x = 0; x < lv.Cols; x++)
                paths[y * lv.Cols + x] = Path.Combine(TilesOf(root), level.ToString(), $"{x}_{y}.{index.Ext}");
        return paths;
    }

    static async Task<SheetNode> Shown(TestRunner r, HudTests.Rig h)
    {
        Check.That(h.Table.Sheets.TryGet(h.S.View.Sheets[0].Id, out var node), "the sheet has a node");
        for (int i = 0; i < LoadFrames && !node.Loaded; i++) await r.Frame();
        Check.That(node.Loaded && node.Picture?.Texture != null, "the sheet's picture is shown");
        return node;
    }

    static async Task<string> Kept(TestRunner r, HudTests.Rig h, int level)
    {
        string file = SheetPacked.FileOf(SheetPacked.NameOf(Map, Path.Combine(TilesOf(h.S.Store.Root), "index.json"))!, level);
        for (int i = 0; i < LoadFrames && !File.Exists(file); i++) await r.Frame();
        Check.That(File.Exists(file), $"the finished picture of level {level} is kept in the picture cache");
        return file;
    }

    static async Task<SheetNode> LaidAgain(TestRunner r, HudTests.Rig h, SheetNode was)
    {
        h.Table.Sheets.Recut(h.S.View.Sheets[0].Id);
        await r.Frame();
        var again = await Shown(r, h);
        Check.That(again != was, "the sheet is laid again");
        return again;
    }

    static long WorkBegun()
    {
        RaisedTextures.Start();
        GroundPhotos.Start();
        return Assets.WorkersBegun;
    }

    [NodeTest]
    static async Task A_map_picture_built_once_is_kept_and_shown_again_without_being_built(TestRunner r)
    {
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: s => Painted(s, Wide, Deep, false));
        var node = await Shown(r, h);
        Check.Equal(0, node.Picture!.Level, "at full detail");
        await Kept(r, h, 0);
        await Kept(r, h, node.Picture.Coarsest);
        int built = SheetPicture.Composed, reused = SheetPicture.Reused;
        long begun = WorkBegun();
        var again = await LaidAgain(r, h, node);
        Check.Equal(0, again.Picture!.Level, "at full detail again");
        Check.Equal(built, SheetPicture.Composed, "nothing is built from its tiles the second time");
        int read = SheetPicture.Reused - reused;
        Check.That(read is 1 or 2, $"only kept pictures are read, the size the view calls for and the whole: {read} read");
        Check.Equal((long)read, Assets.WorkersBegun - begun, "each read is work a quit waits for");
        Check.That(again.Picture.Shape == node.Picture.Shape && again.Picture.HasAlpha == node.Picture.HasAlpha, "and it is the picture it was");
    }

    [NodeTest]
    static async Task A_kept_map_picture_cut_short_is_built_again_and_kept_whole(TestRunner r)
    {
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: s => Painted(s, Wide, Deep, false));
        var node = await Shown(r, h);
        string file = await Kept(r, h, 0);
        await Kept(r, h, node.Picture!.Coarsest);
        long whole = new FileInfo(file).Length;
        using (var cut = new FileStream(file, FileMode.Open, System.IO.FileAccess.Write, FileShare.None)) cut.SetLength(whole / 2);
        int built = SheetPicture.Composed, reused = SheetPicture.Reused;
        long begun = WorkBegun();
        var again = await LaidAgain(r, h, node);
        Check.Equal(0, again.Picture!.Level, "the sheet still comes to full detail");
        Check.Equal(built + 1, SheetPicture.Composed, "built from its tiles once more");
        for (int i = 0; i < LoadFrames && new FileInfo(file).Length != whole; i++) await r.Frame();
        Check.Equal(whole, new FileInfo(file).Length, "and the whole picture is kept in place of the half");
        Check.Equal((long)(SheetPicture.Reused - reused + 2), Assets.WorkersBegun - begun, "the reads, the build and the keeping are each work a quit waits for");
    }

    [NodeTest]
    static Task A_kept_picture_comes_back_as_it_was_made_and_only_for_the_picture_it_was_made_from(TestRunner r)
    {
        foreach (var (w, h, holes, parts) in new[] { (Wide, Deep, false, 1), (300, 500, true, 1), (8300, 40, false, 2) })
        {
            var root = Path.Combine(Path.GetTempPath(), "ktable-sheet-kept", Guid.NewGuid().ToString("N"));
            Painted(new PackageStore(root), w, h, holes);
            var index = TileIndex.Load(Path.Combine(TilesOf(root), "index.json"));
            var lv = index.Levels[0];
            var made = SheetPicture.Stitch(lv, index.TileSize, Tiles(root, index, 0), () => false);
            Check.That(made is { Packed: true } && made.Alpha == holes && made.Parts.Count == parts, $"a {w} × {h} picture packs in {parts} part(s), see-through {holes}");
            var data = Array.ConvertAll(made!.Imgs, img => img.GetData());
            string file = Path.Combine(root, "kept.packed");
            Check.That(SheetPacked.Write(file, made, lv), "it is kept");
            var back = SheetPacked.Read(file, lv);
            Check.That(back is { Packed: true } && back.Alpha == holes && back.Parts == made.Parts && back.Imgs.Length == parts, "and read back in the same shape");
            for (int i = 0; i < parts; i++)
                Check.That(back!.Imgs[i].GetData().AsSpan().SequenceEqual(data[i]) && back.Imgs[i].GetFormat() == made.Imgs[i].GetFormat(), $"part {i} comes back byte for byte");
            back!.Dispose();
            made.Dispose();
            Check.That(SheetPacked.Read(file, new TileLevel { Level = 0, W = lv.W - 1, H = lv.H, Cols = lv.Cols, Rows = lv.Rows }) == null, "it is not taken for a picture of another width");
            Check.That(SheetPacked.Read(file, new TileLevel { Level = 0, W = lv.W, H = lv.H + 1, Cols = lv.Cols, Rows = lv.Rows }) == null, "nor of another height");
            Check.That(SheetPacked.Read(Path.Combine(root, "none.packed"), lv) == null, "where nothing is kept nothing is read");
            var bytes = File.ReadAllBytes(file);
            foreach (int length in new[] { 0, 3, 47, 48, bytes.Length - 1 })
            {
                File.WriteAllBytes(file, bytes.AsSpan(0, length).ToArray());
                Check.That(SheetPacked.Read(file, lv) == null, $"a kept picture cut to {length} bytes is refused");
            }
            File.WriteAllBytes(file, [.. bytes, 0]);
            Check.That(SheetPacked.Read(file, lv) == null, "and so is one a byte too long");
            foreach (int at in new[] { 0, 4, 36, 40, 44 })
            {
                var changed = (byte[])bytes.Clone();
                changed[at] ^= 1;
                File.WriteAllBytes(file, changed);
                Check.That(SheetPacked.Read(file, lv) == null, $"a kept picture whose heading differs at byte {at} is refused");
            }
            BestEffort.DeleteFolder(root);
        }
        return Task.CompletedTask;
    }

    [NodeTest]
    static async Task A_sheet_that_shows_a_picture_is_never_written_over_while_more_detail_comes(TestRunner r)
    {
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: s => Painted(s, Wide, Deep, false));
        string key = "sheet:" + h.S.View.Sheets[0].Id;
        var node = await Shown(r, h);
        Check.That(h.Table.Labels.TextOf(key) == null, "a map that loads in a moment is never marked as loading");
        string kept = await Kept(r, h, 0), finest = Path.Combine(TilesOf(h.S.Store.Root), "0"), aside = finest + "-aside";
        File.Delete(kept);
        Directory.Move(finest, aside);
        h.S.Assets.RequestRemote = (_, _) => { };
        h.Table.Sheets.Recut(h.S.View.Sheets[0].Id);
        h.Table.Rig.Show(new CameraRig.View(Coords.ToWorld(h.S.View.Sheets[0].Pos), Near, h.Table.Rig.Now.Yaw, Steep, false));
        await r.Frames(4);
        Check.That(h.Table.Sheets.TryGet(h.S.View.Sheets[0].Id, out var waiting) && waiting != node && !waiting.Loaded, "a sheet whose full picture has yet to come is still loading");
        for (ulong since = Time.GetTicksMsec(); Time.GetTicksMsec() - since < LabelWaitMsec;)
        {
            await r.Frame();
            Check.That(h.Table.Labels.TextOf(key) == null, "nothing is written over a sheet while its detail comes: " + h.Table.Labels.TextOf(key));
        }
        Check.That(waiting.Picture is { Level: > 0 } && !waiting.Loaded && !waiting.Sharp, "though all the while it shows a smaller picture than the view calls for");
        Directory.Move(aside, finest);
        foreach (var file in Directory.GetFiles(finest)) h.S.Assets.FileArrived(Package, Path.Combine("tiles", Map, "0", Path.GetFileName(file)));
        for (int i = 0; i < LoadFrames && !waiting.Loaded; i++) await r.Frame();
        Check.That(waiting.Loaded && waiting.Picture!.Level == 0, "the picture comes in once its tiles arrive");
    }

    [NodeTest]
    static async Task A_sheet_that_shows_nothing_is_marked_as_loading_once_it_has_waited(TestRunner r)
    {
        var h = await HudTests.Host(r, sheets: 1, pictured: true, prepare: s => Painted(s, Wide, Deep, false));
        string id = h.S.View.Sheets[0].Id, key = "sheet:" + id, tiles = TilesOf(h.S.Store.Root);
        var node = await Shown(r, h);
        int coarsest = node.Picture!.Coarsest;
        await Kept(r, h, 0);
        await Kept(r, h, coarsest);
        await r.Frames(SettleFrames);
        string name = SheetPacked.NameOf(Map, Path.Combine(tiles, "index.json"))!;
        for (int level = 0; level <= coarsest; level++)
        {
            File.Delete(SheetPacked.FileOf(name, level));
            Directory.Move(Path.Combine(tiles, level.ToString()), Path.Combine(tiles, level + "-aside"));
        }
        h.S.Assets.RequestRemote = (_, _) => { };
        h.Table.Sheets.Recut(id);
        await r.Frames(4);
        Check.That(h.Table.Sheets.TryGet(id, out var empty) && empty != node && empty.Picture is { Level: < 0 }, "a sheet none of whose tiles are here shows nothing");
        Check.That(h.Table.Labels.TextOf(key) == null, "and is not marked in its first moments");
        ulong since = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - since < LabelWaitMsec) await r.Frame();
        Check.That(h.Table.Labels.TextOf(key)?.StartsWith("Loading map") == true, "it is marked once it has waited: " + h.Table.Labels.TextOf(key));
        string smallest = Path.Combine(tiles, coarsest.ToString());
        Directory.Move(Path.Combine(tiles, coarsest + "-aside"), smallest);
        foreach (var file in Directory.GetFiles(smallest)) h.S.Assets.FileArrived(Package, Path.Combine("tiles", Map, coarsest.ToString(), Path.GetFileName(file)));
        for (int i = 0; i < LoadFrames && empty.Picture!.Level < 0; i++) await r.Frame();
        await r.Frame();
        Check.That(empty.Picture!.Level >= 0 && !empty.Loaded, "its smallest picture comes in once that tile arrives, the whole still to come");
        Check.That(h.Table.Labels.TextOf(key) == null, "and the mark goes with the first picture");
    }
}
