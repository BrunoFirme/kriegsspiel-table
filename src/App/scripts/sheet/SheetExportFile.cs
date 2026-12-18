using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BitMiracle.LibTiff.Classic;
using Image = Godot.Image;
using Rect2I = Godot.Rect2I;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.App;

static class SheetExportFile
{
    public const string Png = ".png", Tiff = ".tif", Unfinished = ".part";

    public static string Named(string path) => TiffImages.IsTiff(path) || Path.GetExtension(path).Equals(Png, StringComparison.OrdinalIgnoreCase) ? path : path + Png;

    public static string TileRel(SheetExport.Source s, int x, int y) => Path.Combine("tiles", s.Sheet.Image, "0", $"{x}_{y}.{s.Index.Ext}");

    public static string WholeRel(SheetExport.Source s) => Path.Combine("tiles", s.Sheet.Image, s.Index.Whole!);

    public static IEnumerable<string> Needed(SheetExport.Source s)
    {
        if (s.Index.FromWhole(0))
        {
            yield return WholeRel(s);
            yield break;
        }
        for (int y = 0; y < s.Full.Rows; y++)
            for (int x = 0; x < s.Full.Cols; x++)
                yield return TileRel(s, x, y);
    }

    public static long Write(IReadOnlyList<SheetExport.Source> sources, SheetExport.Frame frame, Func<string, string, string> abs, string path, Func<bool> stopped, Action<double>? progress = null,
        string? built = null)
    {
        var part = path + Unfinished;
        using var wholes = new WholePictures();
        byte[] Tile(SheetExport.Source s, int tx, int ty)
        {
            var (rgba, w, h) = s.Sheet.HasPicture ? Pictured(s, tx, ty, abs, wholes) : Blank(s, tx, ty);
            var over = built == null ? null : SheetOverlay.TilePath(built, IndexOf(sources, s), tx, ty);
            if (over != null && File.Exists(over)) SheetExport.Over(rgba, w, h, File.ReadAllBytes(over), s.Index.TileSize);
            return rgba;
        }
        try
        {
            if (TiffImages.IsTiff(path))
            {
                using var tiff = new TiffRows(part, frame.W, frame.H);
                SheetExport.Render(sources, frame, Tile, tiff.Rows, stopped, progress);
            }
            else
            {
                using var file = File.Create(part);
                using var png = new PngWriter(file, frame.W, frame.H);
                SheetExport.Render(sources, frame, Tile, png.Rows, stopped, progress);
                png.Finish();
            }
            File.Move(part, path, true);
        }
        catch
        {
            BestEffort.Try(() => File.Delete(part));
            throw;
        }
        return new FileInfo(path).Length;
    }

    static (byte[] Rgba, int W, int H) Pictured(SheetExport.Source s, int tx, int ty, Func<string, string, string> abs, WholePictures wholes)
    {
        if (s.Index.FromWhole(0))
        {
            int size = s.Index.TileSize, w = Math.Min(size, s.Full.W - tx * size), h = Math.Min(size, s.Full.H - ty * size);
            return (wholes.Region(abs(s.Sheet.Package, WholeRel(s)), s.Sheet.Name, new Rect2I(tx * size, ty * size, w, h)), w, h);
        }
        using var tile = SheetPicture.Tile(abs(s.Sheet.Package, TileRel(s, tx, ty))) ?? throw new IOException($"a map tile of {s.Sheet.Name} could not be read");
        return (tile.GetData(), tile.GetWidth(), tile.GetHeight());
    }

    static (byte[] Rgba, int W, int H) Blank(SheetExport.Source s, int tx, int ty)
    {
        int size = s.Index.TileSize, w = Math.Min(size, s.Full.W - tx * size), h = Math.Min(size, s.Full.H - ty * size);
        return (new byte[w * h * 4], w, h);
    }

    static int IndexOf(IReadOnlyList<SheetExport.Source> sources, SheetExport.Source s)
    {
        for (int i = 0; i < sources.Count; i++)
            if (ReferenceEquals(sources[i], s)) return i;
        return -1;
    }
}

sealed class WholePictures : IDisposable
{
    const long MostPixels = 1L << 28;
    readonly Dictionary<string, (Image Picture, long Used)> _open = new();
    long _uses, _pixels;

    public byte[] Region(string path, string name, Rect2I region)
    {
        lock (_open)
        {
            using var cut = Opened(path, name).GetRegion(region);
            return cut.GetData();
        }
    }

    Image Opened(string path, string name)
    {
        if (_open.TryGetValue(path, out var had))
        {
            _open[path] = (had.Picture, ++_uses);
            return had.Picture;
        }
        var picture = SheetPicture.Opened(path, 0) ?? throw new IOException($"the picture of {name} could not be read");
        long pixels = (long)picture.GetWidth() * picture.GetHeight();
        while (_open.Count > 0 && _pixels + pixels > MostPixels)
        {
            var (oldest, held) = _open.MinBy(o => o.Value.Used);
            _pixels -= (long)held.Picture.GetWidth() * held.Picture.GetHeight();
            held.Picture.Dispose();
            _open.Remove(oldest);
        }
        _open[path] = (picture, ++_uses);
        _pixels += pixels;
        return picture;
    }

    public void Dispose()
    {
        foreach (var held in _open.Values) held.Picture.Dispose();
        _open.Clear();
    }
}

sealed class TiffRows : IDisposable
{
    const long ClassicMostBytes = 3L << 30;
    const int Channels = 4, StripRows = 64;
    readonly Tiff _tiff;
    readonly int _w;
    int _row;

    public TiffRows(string path, int w, int h)
    {
        _tiff = Tiff.Open(path, (long)w * h * Channels > ClassicMostBytes ? "w8" : "w") ?? throw new IOException("the TIFF could not be opened for writing");
        _w = w;
        _tiff.SetField(TiffTag.IMAGEWIDTH, w);
        _tiff.SetField(TiffTag.IMAGELENGTH, h);
        _tiff.SetField(TiffTag.SAMPLESPERPIXEL, Channels);
        _tiff.SetField(TiffTag.BITSPERSAMPLE, 8);
        _tiff.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
        _tiff.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        _tiff.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
        _tiff.SetField(TiffTag.EXTRASAMPLES, 1, new[] { (short)ExtraSample.UNASSALPHA });
        _tiff.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
        _tiff.SetField(TiffTag.PREDICTOR, Predictor.HORIZONTAL);
        _tiff.SetField(TiffTag.ROWSPERSTRIP, StripRows);
    }

    public void Rows(byte[] rgba, int rows)
    {
        for (int r = 0; r < rows; r++)
            if (!_tiff.WriteScanline(rgba, r * _w * Channels, _row++, 0)) throw new IOException("the TIFF could not be written");
    }

    public void Dispose() => _tiff.Dispose();
}
