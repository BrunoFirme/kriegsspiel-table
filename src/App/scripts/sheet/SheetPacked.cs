using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Godot;
using KTable.Client;
using KTable.Core;
using KTable.Core.Model;
using Json = KTable.Core.Json;

namespace KTable.App;

static class SheetPacked
{
    const uint Mark = 0x4B505453;
    const int Version = 1, HeadBytes = 12 * sizeof(int), NameChars = 40, WriteBuffer = 1 << 16;
    const string Folder = "sheets", Ext = ".packed";
    static readonly ConcurrentDictionary<(int W, int H, Image.Format Format), long> Sizes = new();

    public static string Dir => Path.Combine(Caches.Display, Folder);

    public static string? NameOf(string picture, string indexFile)
    {
        var index = new FileInfo(indexFile);
        if (!index.Exists) return null;
        var stamp = $"{picture}|{index.Length}|{index.LastWriteTimeUtc.Ticks}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)))[..NameChars].ToLowerInvariant();
    }

    public static string FileOf(string name, int level) => Path.Combine(Dir, $"{name}-{level}{Ext}");

    static long SizeOf(int w, int h, Image.Format format) => Sizes.GetOrAdd((w, h, format), key =>
    {
        using var shaped = Image.CreateEmpty(key.W, key.H, true, key.Format);
        return shaped == null || shaped.IsEmpty() ? -1 : shaped.GetDataSize();
    });

    public static SheetPicture.Stitched? Read(string file, TileLevel lv)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var stream = new FileStream(file, FileMode.Open, System.IO.FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
            using var from = new BinaryReader(stream);
            var parts = SheetPicture.PartsOf(lv);
            if (stream.Length < HeadBytes || from.ReadUInt32() != Mark || from.ReadInt32() != Version) return null;
            foreach (int shape in Shape(lv, parts))
                if (from.ReadInt32() != shape) return null;
            var format = (Image.Format)from.ReadInt32();
            bool alpha = from.ReadInt32() != 0;
            long each = from.ReadInt32();
            if (format != Format(alpha) || each <= 0 || each != SizeOf(parts.TextureW, parts.TextureH, format)) return null;
            if (stream.Length != HeadBytes + each * parts.Count) return null;
            var imgs = new Image[parts.Count];
            for (int i = 0; i < imgs.Length; i++)
            {
                var data = new byte[each];
                stream.ReadExactly(data);
                var img = Image.CreateFromData(parts.TextureW, parts.TextureH, true, format, data);
                if (img != null && !img.IsEmpty())
                {
                    imgs[i] = img;
                    continue;
                }
                img?.Dispose();
                foreach (var made in imgs.AsSpan(0, i)) made.Dispose();
                return null;
            }
            Caches.Seen(file);
            return new SheetPicture.Stitched(imgs, parts, alpha, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static Image.Format Format(bool alpha) => alpha ? Image.Format.Dxt5 : Image.Format.Dxt1;

    static int[] Shape(TileLevel lv, SheetPicture.Parts parts) => [lv.W, lv.H, parts.Across, parts.Down, parts.W, parts.H, parts.Gutter];

    public static bool Write(string file, SheetPicture.Stitched made, TileLevel lv)
    {
        if (!made.Packed || made.Imgs.Length != made.Parts.Count || made.Imgs.Length == 0) return false;
        var format = Format(made.Alpha);
        long each = SizeOf(made.Parts.TextureW, made.Parts.TextureH, format);
        if (each <= 0 || each > int.MaxValue || Array.Exists(made.Imgs, img => img.GetFormat() != format || img.GetDataSize() != each)) return false;
        string tmp = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Dir);
            ContentLimits.CheckFreeSpace(Dir, HeadBytes + each * made.Imgs.Length);
            using (var stream = new FileStream(tmp, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None, WriteBuffer))
            {
                using var to = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
                to.Write(Mark);
                to.Write(Version);
                foreach (int shape in Shape(lv, made.Parts)) to.Write(shape);
                to.Write((int)format);
                to.Write(made.Alpha ? 1 : 0);
                to.Write((int)each);
                foreach (var part in made.Imgs) to.Write(part.GetData());
                to.Flush();
                stream.Flush(flushToDisk: true);
            }
            Json.Land(tmp, file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Json.Discard(tmp);
            return false;
        }
    }
}
