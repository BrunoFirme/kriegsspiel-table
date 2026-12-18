using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core;
using KTable.Core.Model;
using Json = KTable.Core.Json;

namespace KTable.App;

static class ScenarioCards
{
    static System.Threading.Tasks.Task? _cardRead;

    public static void ReadSoon(PackageStore store) => _cardRead = System.Threading.Tasks.Task.Run(() =>
    {
        try
        {
            bool backdrop = false;
            foreach (var (id, path) in store.ListScenarios())
            {
                var s = Card(path).s;
                if (s != null) ThumbImage(store, s, CardWidth, Path.GetDirectoryName(path));
                if (s?.Sheets.Count > 0 && !backdrop) backdrop = ThumbImage(store, s, BackdropWidth) != null;
                var live = Main.AutosavePath(id);
                if (File.Exists(live)) Save(live);
            }
            foreach (var mp in Main.Saves.Mirrors()) Save(mp);
        }
        catch (Exception e) { GD.PrintErr("[lobby] reading the scenarios' cards: " + e.Message); }
    });

    public static SaveCard Save(string path) => CardReader.Save(path);

    static readonly Dictionary<string, (DateTime at, Image? img, ImageTexture? tex)> _thumbs = new();

    public static void WaitForEarlyRead()
    {
        BestEffort.Try(() => _cardRead?.Wait());
        _cardRead = null;
    }

    public static (Scenario? s, int pieces) Card(string path) => CardReader.Card(path);

    public const int CardWidth = 512, BackdropWidth = 1400;

    public static ImageTexture? Thumb(PackageStore store, Scenario s, int maxW, string? folder = null)
    {
        var key = ThumbKey(store, s, maxW, folder, out var at);
        if (key == null) return null;
        lock (_thumbs)
            if (_thumbs.TryGetValue(key, out var c) && c.at == at && c.tex != null) return c.tex;
        var img = ThumbImage(store, s, maxW, folder);
        if (img == null) return null;
        var tex = ImageTexture.CreateFromImage(img);
        lock (_thumbs) _thumbs[key] = (at, img, tex);
        return tex;
    }

    static string? ThumbKey(PackageStore store, Scenario s, int maxW, string? folder, out DateTime at)
    {
        at = default;
        if (folder != null && ScenarioFolder.Picture(folder) is { } own)
        {
            at = File.GetLastWriteTimeUtc(own);
            return $"{own}|{maxW}";
        }
        var sh = s.Sheets.FirstOrDefault();
        if (sh == null) return null;
        var source = sh.HasPicture ? Path.Combine(store.TilesDir(sh), "index.json") : GroundCard.FileFor(sh);
        if (!File.Exists(source)) return null;
        at = File.GetLastWriteTimeUtc(source);
        return $"{source}|{maxW}|{sh.RotDeg}";
    }

    public static Image? ThumbImage(PackageStore store, Scenario s, int maxW, string? folder = null)
    {
        var key = ThumbKey(store, s, maxW, folder, out var at);
        if (key == null) return null;
        lock (_thumbs)
            if (_thumbs.TryGetValue(key, out var c) && c.at == at) return c.img;
        var img = folder != null && ScenarioFolder.Picture(folder) is { } own ? Fitted(own, maxW) : StitchThumb(store, s, maxW);
        lock (_thumbs) _thumbs[key] = (at, img, null);
        return img;
    }

    static Image? StitchThumb(PackageStore store, Scenario s, int maxW) =>
        Stitched(store, s, idx => idx.Levels.FirstOrDefault(l => l.W <= maxW && !idx.FromWhole(l.Level)) ?? idx.Levels[^1], maxW);

    public static Image? Covering(PackageStore store, Scenario s, Vector2I cover, string? folder = null)
    {
        if (folder != null && ScenarioFolder.Picture(folder) is { } own) return Fitted(own, int.MaxValue);
        return Stitched(store, s, idx => idx.Levels.Where(l => l.W >= cover.X && l.H >= cover.Y).MinBy(l => l.W) ?? idx.Levels.MaxBy(l => l.W)!, int.MaxValue);
    }

    static Image? Stitched(PackageStore store, Scenario s, Func<TileIndex, TileLevel> level, int maxW)
    {
        try
        {
            var sh = s.Sheets.FirstOrDefault();
            if (sh == null) return null;
            var img = sh.HasPicture ? StitchTiles(store.TilesDir(sh), level) : Fitted(GroundCard.FileFor(sh), maxW);
            if (img == null) return null;
            NorthUp(img, sh);
            return img;
        }
        catch (Exception e) { Diagnostics.Write(LogLevel.Warning, $"[cards] no thumbnail for {s.Id}: {e.Message}"); return null; }
    }

    const double TurnedNear = 45, FacingTop = 180;

    public static void NorthUp(Image img, SheetDef sh)
    {
        bool turned = Math.Abs(((sh.RotDeg % 360) + 360) % 360 - FacingTop) < TurnedNear;
        if (turned == sh.HasPicture) return;
        img.FlipX();
        img.FlipY();
    }

    static Image StitchTiles(string dir, Func<TileIndex, TileLevel> level)
    {
        var idx = TileIndex.Load(Path.Combine(dir, "index.json"));
        var lv = level(idx);
        if (idx.FromWhole(lv.Level)) return SheetPicture.Opened(Path.Combine(dir, idx.Whole!), lv.Level) ?? Image.CreateEmpty(lv.W, lv.H, false, Image.Format.Rgba8);
        var img = Image.CreateEmpty(lv.W, lv.H, false, Image.Format.Rgba8);
        for (int y = 0; y < lv.Rows; y++)
            for (int x = 0; x < lv.Cols; x++)
            {
                var tile = Path.Combine(dir, lv.Level.ToString(), $"{x}_{y}.{idx.Ext}");
                if (!ContentLimits.PictureAllowed(tile) || Image.LoadFromFile(tile) is not { } t) continue;
                t.Convert(Image.Format.Rgba8);
                img.BlitRect(t, new Rect2I(0, 0, t.GetWidth(), t.GetHeight()), new Vector2I(x * idx.TileSize, y * idx.TileSize));
            }
        return img;
    }

    public static Image? Fitted(string file, int maxW)
    {
        if (!ContentLimits.PictureAllowed(file) || Image.LoadFromFile(file) is not { } img) return null;
        if (img.GetWidth() > maxW) img.Resize(maxW, Math.Max(1, (int)Math.Round(img.GetHeight() * maxW / (double)img.GetWidth())), Image.Interpolation.Lanczos);
        img.Convert(Image.Format.Rgba8);
        return img;
    }
}
