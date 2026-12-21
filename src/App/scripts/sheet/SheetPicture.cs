using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.App;

sealed class SheetPicture
{
    internal const int MostLightTiles = 16;
    const int LeastAssemblers = 2, MostAssemblers = 4, CoresPerAssembler = 3, BuildsBegunAhead = 2;
    const double MipmapsShare = 4.0 / 3;
    const int LeastReaders = 2, MostReaders = 8;
    const long MostWaitingToBeKept = 512L << 20;
    const sbyte Unasked = 0, Yes = 1, No = -1;
    static readonly int Assemblers = Math.Clamp(System.Environment.ProcessorCount / CoresPerAssembler, LeastAssemblers, MostAssemblers);
    static readonly SemaphoreSlim Slots = new(Assemblers);
    internal static int MostBuilding => Assemblers + BuildsBegunAhead;
    internal static int Asked { get; private set; }
    static readonly SemaphoreSlim Readers = new(Math.Clamp(System.Environment.ProcessorCount / 2, LeastReaders, MostReaders)), Writer = new(1);
    static readonly ConcurrentQueue<Action> Arriving = new();
    static long _waitingToBeKept;
    public static double ComposeMs, ReuseMs;
    public static int Composed, Reused;
    public static bool Packs { get; private set; } = true;
    const double PackedBytesPerPixel = 0.5, PackedAlphaBytesPerPixel = 1, LooseBytesPerPixel = 4;
    public const int MostPartSide = 8192, PartAlign = 64, PartGutter = PartAlign / 2;
    double _bytesPerPixel;

    static void Hand(Action arrival) => Arriving.Enqueue(arrival);

    public static void Land(double millis)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (Arriving.TryDequeue(out var arrival))
        {
            arrival();
            if (clock.Elapsed.TotalMilliseconds >= millis) return;
        }
    }

    readonly Assets _assets;
    readonly string _package, _tilesRel;
    readonly string? _kept;
    public TileIndex Index { get; }
    public int Level { get; private set; } = -1;
    public int Target { get; private set; }
    public Texture2DArray? Texture { get; private set; }
    public Parts Shape { get; private set; }
    public bool HasAlpha { get; private set; }
    public event Action? Changed, Refused;
    internal static Predicate<Texture2DArray> OnCard = Held;
    const ulong RetryAfterMsec = 10000;
    int _building = -1, _finest, _failed = -1;
    ulong _failedAt;
    int? _sought;
    bool _light, _built, _direct;
    readonly sbyte[] _keptAt;
    readonly int _finestLight;
    volatile bool _dropped;

    public readonly record struct Parts(int Across, int Down, int W, int H, int Gutter)
    {
        public int Count => Across * Down;
        public int TextureW => W + 2 * Gutter;
        public int TextureH => H + 2 * Gutter;
        public Vector2 Span(TileLevel lv) => new((float)lv.W / W, (float)lv.H / H);
        public Vector2 Share => new((float)W / TextureW, (float)H / TextureH);
        public Vector2 Inset => new((float)Gutter / TextureW, (float)Gutter / TextureH);
    }

    public SheetPicture(Assets assets, string package, string tilesRel, TileIndex index, string? kept = null)
    {
        _assets = assets;
        _package = package;
        _tilesRel = tilesRel;
        _kept = kept;
        Index = index;
        Target = Coarsest;
        _keptAt = new sbyte[index.Levels.Count];
        while (_finestLight < Coarsest && Tiles(_finestLight) > MostLightTiles) _finestLight++;
    }

    public int Coarsest => Index.Levels.Count - 1;
    public TileLevel Shown => Index.Levels[Math.Max(0, Level)];

    public static Parts PartsOf(TileLevel lv)
    {
        int across = (lv.W + MostPartSide - 1) / MostPartSide, down = (lv.H + MostPartSide - 1) / MostPartSide;
        return new Parts(across, down, Side(lv.W, across), Side(lv.H, down), across * down > 1 ? PartGutter : 0);
        static int Side(int whole, int count) => count == 1 ? whole : PartAlign * ((whole + count * PartAlign - 1) / (count * PartAlign));
    }

    public bool Unshown => _finest > Coarsest;
    public bool Done => Level == Target || Unshown;
    public long Bytes => Level < 0 ? 0 : Size(Index.Levels[Level], _bytesPerPixel);

    public static long BytesAt(TileIndex index, int level, bool alpha) =>
        Size(index.Levels[Math.Clamp(level, 0, index.Levels.Count - 1)], !Packs ? LooseBytesPerPixel : alpha ? PackedAlphaBytesPerPixel : PackedBytesPerPixel);

    static long Size(TileLevel lv, double bytesPerPixel)
    {
        var parts = PartsOf(lv);
        return (long)((double)parts.TextureW * parts.TextureH * parts.Count * bytesPerPixel * MipmapsShare);
    }

    public bool Busy => _building >= 0;
    internal bool Light => _building >= 0 && _light;
    internal bool Building => _building >= 0 && _built && !_light;
    internal bool Awaited { get; private set; }
    internal bool Shrinks => Level >= 0 && Target > Level;
    internal long Holds => Math.Max(Bytes, _building >= 0 ? BytesAt(Index, _building, HasAlpha) : 0);
    internal long Growth => Level < 0 ? 0 : Math.Max(0, BytesAt(Index, Target, HasAlpha) - Bytes);
    public bool Stuck => _failed >= 0 && Time.GetTicksMsec() - _failedAt < RetryAfterMsec;
    public bool Behind => !_dropped && !Unshown && Level != Target && !(Stuck && Target <= _failed);

    public void Want(int level, int? sought = null)
    {
        level = Math.Clamp(level, Math.Min(_finest, Coarsest), Coarsest);
        if (!Stuck || level > _failed) Target = level;
        _sought = sought;
    }

    public void Begin() => Next();

    void Failed(int level)
    {
        _building = -1;
        bool onTheWay = Level >= 0 && level != Target && !_direct;
        _direct = true;
        if (onTheWay) return;
        _failed = level;
        _failedAt = Time.GetTicksMsec();
        Target = Math.Min(Level >= 0 ? Level : Coarsest, Math.Min(Coarsest, level + 1));
    }

    public void Drop()
    {
        _dropped = true;
        Texture?.Dispose();
        Texture = null;
    }

    bool Kept(int level)
    {
        if (_kept == null) return false;
        if (_keptAt[level] == Unasked)
        {
            Asked++;
            _keptAt[level] = File.Exists(SheetPacked.FileOf(_kept, level)) ? Yes : No;
        }
        return _keptAt[level] == Yes;
    }

    int Tiles(int level) => Index.Levels[level].Cols * Index.Levels[level].Rows;

    internal int Upcoming
    {
        get
        {
            if (_direct) return Level >= 0 || Kept(Target) ? Target : Coarsest;
            int goal = _sought is { } sought ? Math.Max(sought, Target) : Target;
            if (Level < 0) return _sought != null && Kept(goal) ? goal : Coarsest;
            if (_sought == null || Level <= goal) return Target;
            if (Kept(goal)) return goal;
            if (Kept(Target)) return Target;
            int interim = Math.Max(goal + 1, _finestLight);
            return Level > interim ? interim : goal;
        }
    }

    internal bool NextLight => Tiles(Upcoming) <= MostLightTiles;
    internal bool NextBuilt => !Kept(Upcoming);

    void Next()
    {
        if (_building >= 0 || _dropped || Unshown || Level == Target) return;
        Fetch(Upcoming);
    }

    string TileRel(int level, int x, int y) => Path.Combine(_tilesRel, level.ToString(), $"{x}_{y}.{Index.Ext}");

    void Fetch(int level)
    {
        _building = level;
        var lv = Index.Levels[level];
        string? kept = _kept == null ? null : SheetPacked.FileOf(_kept, level);
        _light = Tiles(level) <= MostLightTiles;
        _built = !_light && !Kept(level);
        Assets.Worker(async () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (kept != null && await Reuse(kept, lv) is { } reused)
            {
                Deliver(level, reused, clock.Elapsed.TotalMilliseconds, false);
                return;
            }
            _keptAt[level] = No;
            if (Index.FromWhole(level))
            {
                await FromWhole(level);
                return;
            }
            var rels = new string[lv.Cols * lv.Rows];
            for (int y = 0; y < lv.Rows; y++)
                for (int x = 0; x < lv.Cols; x++)
                    rels[y * lv.Cols + x] = TileRel(level, x, y);
            var absent = Absent(rels);
            if (Assets.Quitting) return;
            if (absent.Count > 0)
            {
                Hand(() => Found(level, rels, absent));
                return;
            }
            await Compose(level, rels);
        });
    }

    async Task<Stitched?> Reuse(string file, TileLevel lv)
    {
        await Readers.WaitAsync();
        try { return Assets.Quitting || _dropped ? null : SheetPacked.Read(file, lv); }
        finally { Readers.Release(); }
    }

    List<int> Absent(string[] rels)
    {
        string root = _assets.Store.Root;
        bool under = PackagePaths.Under(root, _package, _tilesRel);
        var absent = new List<int>();
        for (int i = 0; i < rels.Length; i++)
            if (!under || !Here(Path.Combine(root, _package, rels[i]))) absent.Add(i);
        return absent;
    }

    static bool Here(string file)
    {
        if (!File.Exists(file)) return false;
        Caches.Seen(file);
        return true;
    }

    void Found(int level, string[] rels, List<int> absent)
    {
        if (_dropped)
        {
            _building = -1;
            return;
        }
        int waiting = absent.Count, missing = 0;
        Awaited = true;
        void One(bool there)
        {
            if (!there) missing++;
            if (--waiting > 0) return;
            Awaited = false;
            if (missing > 0) Failed(level);
            else Assets.Worker(() => Compose(level, rels));
        }
        foreach (int i in absent) _assets.EnsureFile(_package, rels[i], () => One(true), () => One(false));
    }

    async Task FromWhole(int level)
    {
        string rel = Path.Combine(_tilesRel, Index.Whole!);
        bool here = PackagePaths.Under(_assets.Store.Root, _package, _tilesRel) && Here(_assets.Abs(_package, rel));
        if (Assets.Quitting) return;
        if (here) await Shrink(level, rel);
        else Hand(() => Sent(level, rel));
    }

    void Sent(int level, string rel)
    {
        if (_dropped)
        {
            _building = -1;
            return;
        }
        Awaited = true;
        _assets.EnsureFile(_package, rel, () => Came(level, rel), () => Came(level, null));
    }

    void Came(int level, string? rel)
    {
        Awaited = false;
        if (rel == null) Failed(level);
        else Assets.Worker(() => Shrink(level, rel));
    }

    async Task Shrink(int level, string rel)
    {
        string path = _assets.Abs(_package, rel);
        await Slots.WaitAsync();
        Stitched? made;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try { made = Halved(level, path); }
        finally { Slots.Release(); }
        Deliver(level, made, clock.Elapsed.TotalMilliseconds, true);
    }

    Stitched? Halved(int level, string path)
    {
        try { return Shrunk(Index.Levels[level], path, level, () => Assets.Quitting || _dropped); }
        catch (Exception e) when (Unreadable(e)) { return null; }
    }

    internal static Image? Opened(string path, int level)
    {
        if (!ContentLimits.PictureAllowed(path) || Image.LoadFromFile(path) is not { } img) return null;
        if (img.IsEmpty())
        {
            img.Dispose();
            return null;
        }
        if (img.IsCompressed()) img.Decompress();
        for (int i = 0; i < level; i++) Halve(img);
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
        return img;
    }

    internal static void Halve(Image img)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        if (w >= 2 && h >= 2) img.ShrinkX2();
        else img.Resize(Math.Max(1, w / 2), Math.Max(1, h / 2), Image.Interpolation.Bilinear);
    }

    internal static Stitched? Shrunk(TileLevel lv, string path, int level, Func<bool> stopped)
    {
        if (stopped() || Opened(path, level) is not { } img) return null;
        if (stopped() || img.GetWidth() != lv.W || img.GetHeight() != lv.H)
        {
            img.Dispose();
            return null;
        }
        img.GenerateMipmaps();
        bool alpha = img.DetectAlpha() != Image.AlphaMode.None;
        if (BlockCompress.Compress(img, alpha) is not { } packed) return new Stitched([img], PartsOf(lv), alpha, false);
        img.Dispose();
        return new Stitched([packed], PartsOf(lv), alpha, true);
    }

    async Task Compose(int level, string[] rels)
    {
        var lv = Index.Levels[level];
        int ts = Index.TileSize;
        var paths = Array.ConvertAll(rels, rel => _assets.Abs(_package, rel));
        bool light = rels.Length <= MostLightTiles;
        if (!light) await Slots.WaitAsync();
        Stitched? made;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try { made = Built(lv, ts, paths); }
        finally { if (!light) Slots.Release(); }
        Deliver(level, made, clock.Elapsed.TotalMilliseconds, true);
    }

    void Deliver(int level, Stitched? made, double ms, bool built)
    {
        if (Assets.Quitting) made?.Dispose();
        else Hand(() => Arrived(level, made, ms, built));
    }

    bool Keeps(int level, Stitched made)
    {
        if (_kept == null || !made.Packed) return false;
        long bytes = made.Imgs.Sum(img => img.GetDataSize());
        long waiting = Interlocked.Add(ref _waitingToBeKept, bytes);
        if (waiting > bytes && waiting > MostWaitingToBeKept)
        {
            Interlocked.Add(ref _waitingToBeKept, -bytes);
            return false;
        }
        string file = SheetPacked.FileOf(_kept, level);
        var lv = Index.Levels[level];
        _keptAt[level] = Yes;
        Assets.Worker(async () =>
        {
            await Writer.WaitAsync();
            try
            {
                if (!Assets.Quitting) SheetPacked.Write(file, made, lv);
            }
            finally
            {
                Writer.Release();
                Interlocked.Add(ref _waitingToBeKept, -bytes);
                made.Dispose();
            }
        });
        return true;
    }

    Stitched? Built(TileLevel lv, int ts, string[] paths)
    {
        try { return Stitch(lv, ts, paths, () => Assets.Quitting || _dropped); }
        catch (Exception e) when (Unreadable(e)) { return null; }
    }

    static bool Unreadable(Exception e) =>
        e is IOException or InvalidOperationException or UnauthorizedAccessException || e is AggregateException all && all.InnerExceptions.All(Unreadable);

    internal sealed record Stitched(Image[] Imgs, Parts Parts, bool Alpha, bool Packed)
    {
        public void Dispose() { foreach (var img in Imgs) img.Dispose(); }
    }

    internal readonly record struct Made(Image Img, bool Alpha, bool Packed);

    internal static Stitched? Stitch(TileLevel lv, int ts, string[] paths, Func<bool> stopped)
    {
        var parts = PartsOf(lv);
        var imgs = new Image[parts.Count];
        bool alpha = false, loose = false;
        for (int i = 0; i < imgs.Length; i++)
        {
            if (stopped() || Part(lv, ts, paths, parts, i, alpha, loose, stopped) is not { } got)
            {
                foreach (var img in imgs.AsSpan(0, i)) img.Dispose();
                return null;
            }
            if (got.Alpha == alpha && got.Packed != loose)
            {
                imgs[i] = got.Img;
                continue;
            }
            got.Img.Dispose();
            foreach (var img in imgs.AsSpan(0, i)) img.Dispose();
            alpha |= got.Alpha;
            loose |= !got.Packed;
            i = -1;
        }
        return new Stitched(imgs, parts, alpha, !loose);
    }

    internal static Made? Part(TileLevel lv, int ts, string[] paths, Parts parts, int index, bool alpha, bool loose, Func<bool> stopped)
    {
        int originX = index % parts.Across * parts.W - parts.Gutter, originY = index / parts.Across * parts.H - parts.Gutter;
        int x0 = Math.Max(0, originX), y0 = Math.Max(0, originY);
        int x1 = Math.Min(lv.W, originX + parts.TextureW), y1 = Math.Min(lv.H, originY + parts.TextureH);
        var img = Image.CreateEmpty(parts.TextureW, parts.TextureH, false, Image.Format.Rgba8);
        int firstX = x0 / ts, lastX = (x1 - 1) / ts;
        var row = new Image?[lastX - firstX + 1];
        for (int ty = y0 / ts; ty <= (y1 - 1) / ts; ty++)
        {
            if (stopped()) { img.Dispose(); return null; }
            int rowAt = ty;
            Parallel.For(0, row.Length, i => row[i] = Tile(paths[rowAt * lv.Cols + firstX + i]));
            bool whole = Array.TrueForAll(row, t => t != null);
            for (int i = 0; i < row.Length; i++)
            {
                using var tile = row[i];
                row[i] = null;
                if (!whole || tile == null) continue;
                int tx = firstX + i;
                int left = Math.Max(x0, tx * ts), top = Math.Max(y0, ty * ts);
                int right = Math.Min(x1, tx * ts + tile.GetWidth()), bottom = Math.Min(y1, ty * ts + tile.GetHeight());
                if (right > left && bottom > top)
                    img.BlitRect(tile, new Rect2I(left - tx * ts, top - ty * ts, right - left, bottom - top), new Vector2I(left - originX, top - originY));
            }
            if (!whole) { img.Dispose(); return null; }
        }
        StretchEdges(img, new Rect2I(x0 - originX, y0 - originY, x1 - x0, y1 - y0));
        img.GenerateMipmaps();
        if (stopped()) { img.Dispose(); return null; }
        bool hasAlpha = alpha || img.DetectAlpha() != Image.AlphaMode.None;
        if (loose) return new Made(img, hasAlpha, false);
        if (BlockCompress.Compress(img, hasAlpha) is not { } packed) return new Made(img, hasAlpha, false);
        img.Dispose();
        return new Made(packed, hasAlpha, true);
    }

    internal static Image? Tile(string path)
    {
        var tile = Image.LoadFromFile(path);
        if (tile == null || tile.IsEmpty()) { tile?.Dispose(); return null; }
        if (tile.IsCompressed()) tile.Decompress();
        if (tile.GetFormat() != Image.Format.Rgba8) tile.Convert(Image.Format.Rgba8);
        return tile;
    }

    static void StretchEdges(Image img, Rect2I filled)
    {
        int fullW = img.GetWidth(), fullH = img.GetHeight();
        Repeat(img, new Rect2I(filled.Position.X, filled.Position.Y, 1, filled.Size.Y), 0, filled.Position.X, true);
        Repeat(img, new Rect2I(filled.End.X - 1, filled.Position.Y, 1, filled.Size.Y), filled.End.X, fullW, true);
        Repeat(img, new Rect2I(0, filled.Position.Y, fullW, 1), 0, filled.Position.Y, false);
        Repeat(img, new Rect2I(0, filled.End.Y - 1, fullW, 1), filled.End.Y, fullH, false);
    }

    static void Repeat(Image img, Rect2I line, int from, int to, bool across)
    {
        if (from >= to) return;
        using var copy = img.GetRegion(line);
        var whole = new Rect2I(Vector2I.Zero, line.Size);
        for (int at = from; at < to; at++) img.BlitRect(copy, whole, across ? new Vector2I(at, line.Position.Y) : new Vector2I(line.Position.X, at));
    }

    internal static bool Held(Texture2DArray texture) =>
        RenderingServer.GetRenderingDevice() == null || RenderingServer.TextureGetRdTexture(texture.GetRid()).IsValid;

    void Arrived(int level, Stitched? made, double ms, bool built)
    {
        _building = -1;
        if (_dropped || made == null)
        {
            made?.Dispose();
            if (!_dropped) Failed(level);
            return;
        }
        var texture = new Texture2DArray();
        var error = texture.CreateFromImages(new Godot.Collections.Array<Image>(made.Imgs));
        bool held = error == Error.Ok && OnCard(texture);
        if (!held || !built || !Keeps(level, made)) made.Dispose();
        if (!held)
        {
            var lv = Index.Levels[level];
            GD.PrintErr($"[sheet] the card refused a {made.Parts.Count}-part map picture of {lv.W} × {lv.H} at level {level}: {error}");
            texture.Dispose();
            _finest = level + 1;
            Target = Math.Min(_finest, Coarsest);
            Refused?.Invoke();
            return;
        }
        if (built) (ComposeMs, Composed) = (ComposeMs + ms, Composed + 1);
        else (ReuseMs, Reused) = (ReuseMs + ms, Reused + 1);
        if (!made.Packed) Packs = false;
        HasAlpha = made.Alpha;
        _bytesPerPixel = !made.Packed ? LooseBytesPerPixel : made.Alpha ? PackedAlphaBytesPerPixel : PackedBytesPerPixel;
        var shown = Texture;
        Texture = texture;
        Shape = made.Parts;
        Level = level;
        if (level <= _failed) _failed = -1;
        Changed?.Invoke();
        shown?.Dispose();
    }
}
