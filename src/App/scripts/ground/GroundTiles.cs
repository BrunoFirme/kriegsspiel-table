using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Prefs;

namespace KTable.App;

public partial class GroundTiles : Node
{
    public const int TilePx = 256, GutterPx = 2;
    const int BakesPerFrame = 8, UrgentBakesPerFrame = 24, UsualMostLevel = 14, MostLevel = 16, RetireFrames = 180;
    const string SlotsParameter = "atlas_slots";

    public static int Slots { get; private set; } = Settings.GroundSlotsUsual;

    static int AtlasPx => TilePx * Slots;

    static int Budget => Slots * Slots - UrgentBakesPerFrame - BakesPerFrame;
    const float RoomToSharpen = 0.85f, StepGrowth = 1.4f, RelaxedAFrame = 0.05f;
    const string RelaxedParameter = "ground_relaxed";
    const int CardQuietFrames = 120, CoveredWaitFrames = 12, BlendedLevels = 2, OutOfSight = int.MaxValue, FadeFrames = 10, MostKeptCards = 4;
    const double QuickFrame = 0.018, FairFrame = 0.035;
    const int QuickBakes = 24, FairBakes = 12, MostPointsLaidAFrame = 400000;
    public const int FullLevels = 9, DeepReach = 64;
    const int RiseSamples = 4;
    const float RisePad = 0.5f;
    const int WholeSide = 1 << FullLevels, WindowsARow = WholeSide / DeepReach;
    static readonly int MostMaking = Math.Max(1, System.Environment.ProcessorCount / 2);
    const float FinestTexelWorld = 0.0003f, FinestTexelM = 0.5f, Sharpness = 0.9f, MostStretch = 4f;
    static GroundTiles? _shared;
    static Shader? _viewShader, _bakeShader, _clearShader;
    static readonly CanvasItemMaterial LaidOver = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };

    readonly SubViewport _atlas = new()
    {
        Size = new Vector2I(AtlasPx, AtlasPx), TransparentBg = true, Disable3D = true,
        RenderTargetClearMode = SubViewport.ClearMode.Never, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
    };
    readonly List<Sheet> _sheets = new();
    readonly Dictionary<string, (Sheet Sheet, long Frame)> _retired = new();
    (Sheet? Owner, Tile Tile, long Used)[] _slots = new (Sheet?, Tile, long)[Slots * Slots];
    readonly List<(ColorRect Quad, Sprite2D? Over, Sheet Sheet, Tile Tile, int Slot, bool Urgent)> _baking = new();
    readonly List<(ColorRect Quad, Sprite2D? Over, Sheet Sheet, Tile Tile, int Slot)> _drawn = new();
    readonly Node2D _grounds = new(), _builts = new();
    BuiltPicture?[] _pictures = new BuiltPicture?[Slots * Slots];
    readonly List<(Node Drawing, BuiltPicture Of, bool Last)> _picturing = new();
    readonly List<Node> _pictured = new();
    readonly List<BuiltPicture> _dropped = new();
    SubViewport? _built;
    long _frame;
    int _pointsLeft, _bakes = BakesPerFrame;
    readonly List<(Sheet Sheet, Tile Tile)> _leaves = new(), _ahead = new();
    bool _carding, _settled;
    float _relaxed, _relaxedShown;
    int _sought, _refused;
    List<(Sheet Sheet, Tile Tile, float Size, bool Shown)>? _kept;
    TileSight _keptFor;
    readonly List<(Sheet Sheet, int Changes)> _keptOf = new();
    Camera3D? _lent;

    public static float Relaxed => _shared is { } tiles && IsInstanceValid(tiles) ? tiles._relaxed : 0;

    public static IEnumerable<Sheet> Showing => _shared is { } tiles && IsInstanceValid(tiles) ? tiles._sheets.Where(Shows) : [];

    public static ShaderMaterial? BakeOf(string key) => _shared is { } tiles && IsInstanceValid(tiles) ? tiles._sheets.FirstOrDefault(s => s.Key == key)?.Bake : null;

    const int QuietFrames = 6;
    const double SettleSecondsMost = 8, PictureSecondsMost = 20;

    public static Func<bool>? PicturesSettled { get; set; }

    public static bool Settled => _shared is not { } tiles || !IsInstanceValid(tiles) || tiles._settled;

    public static void Lend(Camera3D? camera)
    {
        if (_shared is not { } tiles || !IsInstanceValid(tiles)) return;
        tiles._lent = camera;
        tiles._settled = false;
    }

    public static async System.Threading.Tasks.Task WhenSettled(Node host, Func<bool>? hurried = null)
    {
        var since = Time.GetTicksMsec();
        for (int quiet = 0; quiet < QuietFrames && hurried?.Invoke() != true;)
        {
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            double waited = (Time.GetTicksMsec() - since) / 1000.0;
            bool ground = Settled || waited >= SettleSecondsMost, pictures = PicturesSettled?.Invoke() != false || waited >= PictureSecondsMost;
            if (waited >= SettleSecondsMost && pictures) return;
            quiet = ground && pictures ? quiet + 1 : 0;
        }
    }

    static bool Fresh((Sheet Sheet, Tile Tile, float Size, bool Shown) w) =>
        w.Sheet.Baked.ContainsKey(w.Tile) && !w.Sheet.Stale.Contains(w.Tile) && !w.Sheet.Underway.Contains(w.Tile);

    sealed class BuiltPicture
    {
        public required Sheet Owner { get; set; }
        public required Tile Tile { get; init; }
        public required int Slot { get; init; }
        public required long Of { get; init; }
        public required int Style { get; init; }
        public required BuiltLayer.Raising Raised { get; init; }
        public required BuiltLayer Layer { get; init; }
        public required Task Made { get; init; }
        public int Next;
        public bool Laid, Ready;
    }

    public static bool Enabled => DisplayServer.GetName() != "headless";

    public static int Style { get; set; }

    internal static BuiltLayer.Raising Raised { get; private set; } = BuiltLayer.Raising.None;

    static BuiltLayer.Raising _laid = BuiltLayer.Raising.None;
    static bool _footed, _sunlit, _world;
    const string SunlitParameter = "ground_eye", BareParameter = "ground_bare_m", WorldParameter = "ground_world";

    internal static void Raise(BuiltLayer.Raising raised)
    {
        _laid = raised;
        Restate();
    }

    internal static void Foot(bool footed)
    {
        _footed = footed;
        Restate();
    }

    internal static void World(bool world)
    {
        if (world == _world) return;
        _world = world;
        RenderingServer.GlobalShaderParameterSet(WorldParameter, world ? 1f : 0f);
        Restate();
    }

    static void Restate()
    {
        var now = _laid with { Footed = _footed && _laid.Photo, Worldly = _world };
        if (now == Raised) return;
        Raised = now;
        RenderingServer.GlobalShaderParameterSet(BareParameter, now.Photo && now.BarePx > 0 ? 1 / now.BarePx : 0f);
        StaleEverything();
    }

    public static bool Sunlit
    {
        get => _sunlit;
        set
        {
            if (value == _sunlit) return;
            _sunlit = value;
            RenderingServer.GlobalShaderParameterSet(SunlitParameter, value ? 1f : 0f);
            StaleEverything();
        }
    }

    public static int BuiltLayersDrawn { get; private set; }

    public static int CardsDrawn { get; private set; }

    public static int DeepestBaked => _shared is { } shared && IsInstanceValid(shared) ? shared._sheets.SelectMany(s => s.Baked.Keys).Select(t => t.Level).DefaultIfEmpty(-1).Max() : -1;

    static Shader ClearShader => _clearShader ??= new Shader { Code = FileAccess.GetFileAsString("res://shaders/ground_clear.gdshader") };

    public static Shader ViewShader => _viewShader ??= new Shader { Code = FileAccess.GetFileAsString("res://shaders/ground_view.gdshader") };

    public static Shader BakeShader => _bakeShader ??= new Shader { Code = FileAccess.GetFileAsString("res://shaders/ground_bake.gdshader") };

    public readonly record struct Tile(int Level, int X, int Y)
    {
        public Rect2 Uv => new(X / (float)(1 << Level), Y / (float)(1 << Level), 1f / (1 << Level), 1f / (1 << Level));
    }

    public sealed class Sheet
    {
        public required string Key { get; init; }
        public required Node3D Owner { get; init; }
        public required ShaderMaterial Bake { get; init; }
        public required ShaderMaterial View { get; init; }
        public required int Levels { get; init; }
        public required Image Pages { get; init; }
        public required ImageTexture PagesTex { get; init; }
        public required Texture2D Atlas { get; init; }
        public required Func<Vector2, float, Vector3> World { get; init; }
        public required Func<Vector2, float> Rise { get; init; }
        public required float Low { get; init; }
        public required float High { get; init; }
        public Vector3 Origin { get; init; }
        public Vector3 AlongU { get; init; }
        public Vector3 AlongV { get; init; }
        public Vector3 Rising { get; init; }
        public Vector2 SizeUv => new(new Vector2(AlongU.X, AlongU.Z).Length(), new Vector2(AlongV.X, AlongV.Z).Length());

        public (Vector2 Across, Vector2 Down)? UvRows
        {
            get
            {
                float det = AlongU.X * AlongV.Z - AlongU.Z * AlongV.X;
                if (Mathf.Abs(det) < 1e-12f) return null;
                return (new Vector2(AlongV.Z, -AlongV.X) / det, new Vector2(-AlongU.Z, AlongU.X) / det);
            }
        }

        public Vector2? UvOf(Vector3 table)
        {
            if (UvRows is not { } rows) return null;
            var d = new Vector2(table.X - Origin.X, table.Z - Origin.Z);
            return new Vector2(rows.Across.Dot(d), rows.Down.Dot(d));
        }
        public GroundCard.Spec? Card { get; init; }
        public BuiltPainter? Built { get; init; }
        public readonly Dictionary<Tile, int> Baked = new();
        internal readonly Dictionary<Tile, int> Held = new();
        internal readonly Dictionary<Tile, long> Born = new();
        public readonly HashSet<Tile> Stale = new();
        public readonly HashSet<Tile> Urgent = new();
        internal readonly HashSet<Tile> Underway = new();
        public bool PagesDirty;
        internal readonly Vector2I[] DeepOrigins = new Vector2I[MostLevel - FullLevels];
        internal int Changes = 1, ChangesSeen, ChangesNoted, CardOf;
        internal long QuietSince, StaledAt, CardAt;
        internal ImageTexture? CardBuilt;
        internal long CardBuiltOf;
        internal int CardBuiltStyle;

        static readonly string[] Shared = ["kinds", "edges", "cells", "cell_world", "palette", "detail"];

        public void Lay(ShaderMaterial onto)
        {
            onto.SetShaderParameter("atlas", Atlas);
            onto.SetShaderParameter("pages", PagesTex);
            onto.SetShaderParameter("tile_levels", (float)Levels);
            onto.SetShaderParameter("tile_px", (float)TilePx);
            onto.SetShaderParameter("gutter_px", (float)GutterPx);
            onto.SetShaderParameter("full_levels", (float)FullLevels);
            onto.SetShaderParameter("deep_reach", (float)DeepReach);
            onto.SetShaderParameter("sheet_size", SizeUv);
            foreach (var name in Shared) onto.SetShaderParameter(name, Bake.GetShaderParameter(name));
        }

        public bool Reaches(Tile t)
        {
            if (t.Level <= FullLevels) return true;
            var o = DeepOrigins[t.Level - FullLevels - 1];
            return t.X >= o.X && t.Y >= o.Y && t.X < o.X + DeepReach && t.Y < o.Y + DeepReach;
        }

        public void StaleAll()
        {
            foreach (var t in Baked.Keys) Stale.Add(t);
            foreach (var t in Underway) Stale.Add(t);
            Changes++;
        }

        public void StaleUv(Rect2 uv, bool urgent = false)
        {
            foreach (var t in Baked.Keys.Concat(Underway))
            {
                if (!t.Uv.Intersects(uv, true)) continue;
                Stale.Add(t);
                if (urgent) Urgent.Add(t);
            }
            Changes++;
        }
    }

    public bool Steady { get; set; }

    public static GroundTiles For(Node inTree)
    {
        if (_shared != null && IsInstanceValid(_shared)) return _shared;
        _shared = new GroundTiles { Name = "GroundTiles" };
        inTree.GetTree().Root.CallDeferred(Node.MethodName.AddChild, _shared);
        return _shared;
    }

    public static void Resize(int slots)
    {
        slots = Settings.GroundSlotsOf(slots);
        if (slots == Slots) return;
        Slots = slots;
        RenderingServer.GlobalShaderParameterSet(SlotsParameter, (float)slots);
        if (_shared != null && IsInstanceValid(_shared)) _shared.Regrow();
    }

    void Regrow()
    {
        foreach (var (sheet, _) in _retired.Values) Untrack(sheet);
        _retired.Clear();
        for (int i = 0; i < _pictures.Length; i++) Unpicture(i);
        foreach (var (quad, over, _, _, _, _) in _baking) Free(quad, over);
        foreach (var (quad, over, _, _, _) in _drawn) Free(quad, over);
        foreach (var (drawing, _, _) in _picturing) drawing.QueueFree();
        foreach (var drawing in _pictured) drawing.QueueFree();
        _baking.Clear();
        _drawn.Clear();
        _picturing.Clear();
        _pictured.Clear();
        _slots = new (Sheet?, Tile, long)[Slots * Slots];
        _pictures = new BuiltPicture?[Slots * Slots];
        _atlas.Size = new Vector2I(AtlasPx, AtlasPx);
        if (_built != null) _built.Size = new Vector2I(AtlasPx, AtlasPx);
        foreach (var s in _sheets)
        {
            s.Baked.Clear();
            s.Held.Clear();
            s.Stale.Clear();
            s.Urgent.Clear();
            s.Underway.Clear();
            s.Born.Clear();
            s.Changes++;
            Repage(s, _frame);
        }
        _kept = null;
        _sought = _refused = 0;
    }

    static void Free(ColorRect quad, Sprite2D? over)
    {
        quad.QueueFree();
        over?.QueueFree();
    }

    public static void StaleEverything()
    {
        if (_shared == null || !IsInstanceValid(_shared)) return;
        foreach (var s in _shared._sheets) s.StaleAll();
    }

    public static void Release(Sheet sheet)
    {
        if (_shared == null || !IsInstanceValid(_shared)) return;
        _shared._sheets.Remove(sheet);
        _shared._retired[sheet.Key] = (sheet, _shared._frame);
    }

    public override void _Ready()
    {
        AddChild(_atlas);
        _atlas.AddChild(_grounds);
        _atlas.AddChild(_builts);
        var warm = new Node2D { Material = new ShaderMaterial { Shader = SurfaceBook.Shader } };
        _builts.AddChild(warm);
        RenderingServer.CanvasItemAddTriangleArray(warm.GetCanvasItem(), [0, 1, 2], [Vector2.Zero, Vector2.Right, Vector2.Down], [Colors.Transparent, Colors.Transparent, Colors.Transparent],
            [Vector2.Zero, Vector2.Zero, Vector2.Zero]);
        _atlas.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        RenderingServer.FramePostDraw += Drawn;
    }

    public override void _ExitTree() => RenderingServer.FramePostDraw -= Drawn;

    void Drawn()
    {
        foreach (var (quad, over, sheet, tile, slot, _) in _baking) _drawn.Add((quad, over, sheet, tile, slot));
        _baking.Clear();
        foreach (var (drawing, picture, last) in _picturing)
        {
            _pictured.Add(drawing);
            picture.Ready |= last;
        }
        _picturing.Clear();
    }

    static int Levels(float sheetWidth, float texel, int most) => Math.Clamp((int)Math.Ceiling(Math.Log2(Math.Max(1, sheetWidth / texel / (TilePx - 2 * GutterPx)))), 0, most);

    internal static int LevelsFor(float sheetWidth, double perMetre) =>
        Math.Max(Levels(sheetWidth, FinestTexelWorld, UsualMostLevel), perMetre > 0 ? Levels(sheetWidth, FinestTexelM * (float)perMetre, MostLevel) : 0);

    public Sheet Track(string key, Node3D owner, ShaderMaterial bake, Func<Vector2, float, Vector3> world, Func<Vector2, float> rise, float sheetWidth, double perMetre,
        float low, float high, bool cut, bool redrawn, BuiltPainter? built = null, GroundCard.Spec? card = null)
    {
        int levels = LevelsFor(sheetWidth, perMetre);
        int side = 1 << Math.Min(levels, FullLevels);
        var pages = Image.CreateEmpty(side * 2, side, false, Image.Format.Rgba8);
        var view = new ShaderMaterial { Shader = ViewShader, RenderPriority = cut ? 1 : 0 };
        view.SetShaderParameter("cut", cut);
        var origin = world(Vector2.Zero, 0);
        var sheet = new Sheet
        {
            Key = key, Owner = owner, Bake = bake, View = view, Levels = levels, Pages = pages, PagesTex = ImageTexture.CreateFromImage(pages), Atlas = _atlas.GetTexture(),
            World = world, Rise = rise, Low = low, High = high, Card = card, Built = built,
            Origin = origin, AlongU = world(Vector2.Right, 0) - origin, AlongV = world(Vector2.Down, 0) - origin, Rising = world(Vector2.Zero, 1) - origin,
        };
        sheet.Lay(view);
        if (_retired.Remove(key, out var old) && old.Sheet.Levels == levels)
        {
            foreach (var (t, slot) in old.Sheet.Baked) sheet.Baked[t] = slot;
            foreach (var (t, slot) in old.Sheet.Held) sheet.Held[t] = slot;
            foreach (var t in old.Sheet.Stale.Where(sheet.Baked.ContainsKey)) sheet.Stale.Add(t);
            foreach (var t in old.Sheet.Urgent.Where(sheet.Baked.ContainsKey)) sheet.Urgent.Add(t);
            foreach (int slot in sheet.Baked.Values.Concat(sheet.Held.Values))
            {
                _slots[slot].Owner = sheet;
                if (_pictures[slot] is { } picture && picture.Owner == old.Sheet) picture.Owner = sheet;
            }
            (sheet.CardBuilt, sheet.CardBuiltOf, sheet.CardBuiltStyle, sheet.CardAt) = (old.Sheet.CardBuilt, old.Sheet.CardBuiltOf, old.Sheet.CardBuiltStyle, old.Sheet.CardAt);
            old.Sheet.DeepOrigins.CopyTo(sheet.DeepOrigins, 0);
            if (redrawn) sheet.StaleAll();
            Repage(sheet, _frame);
        }
        else if (old.Sheet != null) Untrack(old.Sheet);
        _sheets.Add(sheet);
        return sheet;
    }

    public void Untrack(Sheet sheet)
    {
        _sheets.Remove(sheet);
        for (int i = 0; i < _slots.Length; i++)
            if (_slots[i].Owner == sheet)
            {
                _slots[i] = (null, default, 0);
                Unpicture(i);
            }
        for (int i = _baking.Count - 1; i >= 0; i--)
            if (_baking[i].Sheet == sheet)
            {
                _baking[i].Quad.QueueFree();
                _baking[i].Over?.QueueFree();
                _baking.RemoveAt(i);
            }
        for (int i = _drawn.Count - 1; i >= 0; i--)
            if (_drawn[i].Sheet == sheet)
            {
                _drawn[i].Quad.QueueFree();
                _drawn[i].Over?.QueueFree();
                _drawn.RemoveAt(i);
            }
        sheet.Underway.Clear();
        sheet.Held.Clear();
    }

    SubViewport BuiltPictures()
    {
        if (_built != null) return _built;
        _built = new SubViewport
        {
            Size = new Vector2I(AtlasPx, AtlasPx), TransparentBg = true, Disable3D = true,
            RenderTargetClearMode = SubViewport.ClearMode.Never, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_built);
        return _built;
    }

    BuiltPicture? Pictured(int slot, Sheet s, Tile t, BuiltPainter painter) =>
        _pictures[slot] is { } picture && picture.Owner == s && picture.Tile == t && picture.Of == painter.Key && picture.Style == Style && picture.Raised == Raised ? picture : null;

    int Making => _pictures.Count(p => p is { Made.IsCompleted: false }) + _dropped.Count;

    void Unpicture(int slot)
    {
        if (_pictures[slot] is { Laid: false } unlaid) _dropped.Add(unlaid);
        _pictures[slot] = null;
    }

    BuiltPicture Begun(BuiltPainter painter, Sheet s, Tile t, int slot, Rect2 drawn)
    {
        Unpicture(slot);
        var layer = painter.Layer(drawn, TilePx, Style, Raised)!;
        BuiltLayersDrawn++;
        return _pictures[slot] = new BuiltPicture { Owner = s, Tile = t, Slot = slot, Of = painter.Key, Style = Style, Raised = Raised, Layer = layer, Made = Task.Run(layer.Make) };
    }

    void Lay(BuiltPicture picture)
    {
        bool whole = picture.Made.IsFaulted;
        if (whole) GD.PushWarning("a tile's built things are drawn again on the main thread: " + picture.Made.Exception?.GetBaseException().Message);
        int from = picture.Next, count = whole ? 0 : picture.Layer.Batches, to = from;
        while (to < count && (to == from || _pointsLeft > 0)) _pointsLeft -= picture.Layer.PointsIn(to++);
        var at = new Vector2(picture.Slot % Slots * TilePx, picture.Slot / Slots * TilePx);
        var drawing = new Control { Position = at, Size = new Vector2(TilePx, TilePx), ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (from == 0) drawing.AddChild(new ColorRect { Size = new Vector2(TilePx, TilePx), Material = new ShaderMaterial { Shader = ClearShader }, MouseFilter = Control.MouseFilterEnum.Ignore });
        if (whole) drawing.AddChild(picture.Layer);
        else if (to > from) drawing.AddChild(picture.Layer.Slice(from, to));
        var pictures = BuiltPictures();
        pictures.AddChild(drawing);
        pictures.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        picture.Next = to;
        picture.Laid = to >= count;
        _picturing.Add((drawing, picture, picture.Laid));
        if (picture.Laid && !whole) picture.Layer.QueueFree();
    }

    Sprite2D Over(int slot) => new()
    {
        Texture = _built!.GetTexture(), Centered = false, RegionEnabled = true, RegionRect = new Rect2(slot % Slots * TilePx, slot / Slots * TilePx, TilePx, TilePx),
        Position = new Vector2(slot % Slots * TilePx, slot / Slots * TilePx), TextureFilter = CanvasItem.TextureFilterEnum.Nearest, Material = LaidOver,
    };

    public override void _Process(double delta)
    {
        _frame++;
        _bakes = delta <= QuickFrame ? QuickBakes : delta <= FairFrame ? FairBakes : BakesPerFrame;
        foreach (var key in _retired.Where(r => r.Value.Frame < _frame - RetireFrames).Select(r => r.Key).ToList())
        {
            Untrack(_retired[key].Sheet);
            _retired.Remove(key);
        }
        _pointsLeft = MostPointsLaidAFrame;
        foreach (var dropped in _dropped.Where(d => d.Made.IsCompleted).ToList())
        {
            dropped.Layer.QueueFree();
            _dropped.Remove(dropped);
        }
        foreach (var drawing in _pictured) drawing.QueueFree();
        _pictured.Clear();
        foreach (var (quad, over, sheet, tile, slot) in _drawn)
        {
            quad.QueueFree();
            over?.QueueFree();
            sheet.Underway.Remove(tile);
            if (_slots[slot].Owner != sheet) continue;
            if (!sheet.Baked.ContainsKey(tile)) sheet.Born[tile] = _frame;
            sheet.Baked[tile] = slot;
            sheet.PagesDirty = true;
        }
        _drawn.Clear();
        foreach (var s in _sheets)
        {
            if (s.Changes == s.ChangesNoted) continue;
            s.ChangesNoted = s.Changes;
            s.StaledAt = _frame;
        }
        var wanted = Wanted();
        if (wanted != null) Bake(wanted, urgentOnly: false);
        float shown = Mathf.MoveToward(_relaxedShown, _relaxed, RelaxedAFrame);
        if (shown != _relaxedShown) RenderingServer.GlobalShaderParameterSet(RelaxedParameter, _relaxedShown = shown);
        _settled = wanted == null || _baking.Count == 0 && wanted.All(Fresh);
        foreach (var s in _sheets)
        {
            if (s.PagesDirty || s.Born.Count > 0) Repage(s, _frame);
            CardWhenQuiet(s);
        }
    }

    List<(Sheet Sheet, Tile Tile, float Size, bool Shown)>? Wanted()
    {
        if (GetViewport()?.GetCamera3D() is not { } cam) return null;
        var (sight, frustum) = Steady ? TileSight.Steady(cam) : (new TileSight(cam), WorldShift.ToTable(cam.GetFrustum()));
        bool lends = _lent is { } lent && IsInstanceValid(lent) && lent.IsInsideTree();
        if (!lends && _kept != null && sight == _keptFor && SameGround()) return _kept;
        var wanted = new List<(Sheet Sheet, Tile Tile, float Size, bool Shown)>();
        var look = new Look(frustum, sight);
        float before = _relaxed;
        bool roomy = _relaxed > 0 && _sought != _refused && _sought * StepGrowth <= Budget * RoomToSharpen;
        if (roomy && Sought(look, _relaxed - TileSight.RelaxStep, wanted) <= Budget * RoomToSharpen) _relaxed -= TileSight.RelaxStep;
        else
        {
            if (roomy) _refused = _sought;
            for (Sought(look, _relaxed, wanted); wanted.Count > Budget && _relaxed < TileSight.MostRelaxed;) Sought(look, _relaxed += TileSight.RelaxStep, wanted);
        }
        _sought = wanted.Count;
        Aim(wanted);
        _ahead.Clear();
        foreach (var (s, t) in _leaves)
        {
            if (t.Level >= s.Levels || wanted.Count + _ahead.Count + 4 > Budget) continue;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                    if (new Tile(t.Level + 1, t.X * 2 + i, t.Y * 2 + j) is var child && s.Reaches(child)) _ahead.Add((s, child));
        }
        if (lends) AlsoFor(_lent!, wanted);
        _kept = lends || _relaxed != before ? null : wanted;
        _keptFor = sight;
        _keptOf.Clear();
        foreach (var s in _sheets)
            if (Shows(s)) _keptOf.Add((s, s.Changes));
        return wanted;
    }

    static bool Shows(Sheet s) => IsInstanceValid(s.Owner) && s.Owner.IsVisibleInTree();

    bool SameGround()
    {
        int at = 0;
        foreach (var s in _sheets)
            if (Shows(s) && (at >= _keptOf.Count || _keptOf[at++] != (s, s.Changes))) return false;
        return at == _keptOf.Count;
    }

    readonly record struct Look(Godot.Collections.Array<Plane> Frustum, TileSight Sight);

    int Sought(Look look, float relaxed, List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> wanted)
    {
        wanted.Clear();
        _leaves.Clear();
        foreach (var s in _sheets)
            if (Shows(s)) Need(s, look, look.Sight.Of(s.World), new Tile(0, 0, 0), relaxed, wanted);
        return wanted.Count;
    }

    void AlsoFor(Camera3D lent, List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> wanted)
    {
        var seen = wanted.Select(w => (w.Sheet, w.Tile)).ToHashSet();
        var more = new List<(Sheet Sheet, Tile Tile, float Size, bool Shown)>();
        Sought(new Look(WorldShift.ToTable(lent.GetFrustum()), new TileSight(lent)), _relaxed, more);
        wanted.AddRange(more.Where(w => w.Sheet.Reaches(w.Tile) && seen.Add((w.Sheet, w.Tile))).OrderBy(w => w.Tile.Level).Take(Math.Max(0, Budget - wanted.Count)));
    }

    void Aim(List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> wanted)
    {
        foreach (var s in _sheets.Where(s => s.Levels > FullLevels))
            for (int level = FullLevels + 1; level <= s.Levels; level++)
            {
                var at = wanted.Where(w => w.Sheet == s && w.Tile.Level == level).OrderByDescending(w => w.Size).Select(w => w.Tile).ToList();
                if (at.Count == 0 && wanted.Where(w => w.Sheet == s && w.Tile.Level == level - 1).OrderByDescending(w => w.Size).Select(w => (Tile?)w.Tile).FirstOrDefault() is { } nearest)
                    at.Add(new Tile(level, nearest.X * 2, nearest.Y * 2));
                if (at.Count == 0 || at.All(s.Reaches)) continue;
                int left = at.Min(t => t.X), right = at.Max(t => t.X), top = at.Min(t => t.Y), bottom = at.Max(t => t.Y);
                bool fits = right - left < DeepReach && bottom - top < DeepReach;
                var middle = fits ? new Vector2I((left + right + 1) / 2, (top + bottom + 1) / 2) : new Vector2I(at[0].X, at[0].Y);
                int most = (1 << level) - DeepReach;
                var origin = new Vector2I(Math.Clamp(middle.X - DeepReach / 2, 0, most), Math.Clamp(middle.Y - DeepReach / 2, 0, most));
                if (origin == s.DeepOrigins[level - FullLevels - 1]) continue;
                s.DeepOrigins[level - FullLevels - 1] = origin;
                s.PagesDirty = true;
            }
        wanted.RemoveAll(w => !w.Sheet.Reaches(w.Tile));
    }

    public void Hurry()
    {
        if (IsInsideTree() && _sheets.Any(s => s.Urgent.Count > 0) && Wanted() is { } wanted) Bake(wanted, urgentOnly: true);
    }

    void CardWhenQuiet(Sheet s)
    {
        if (s.Card is not { } card || _carding || !IsInstanceValid(s.Owner) || !s.Owner.IsVisibleInTree()) return;
        if (s.Changes != s.ChangesSeen)
        {
            s.ChangesSeen = s.Changes;
            s.QuietSince = _frame;
            return;
        }
        if (s.CardOf == s.Changes || _frame - s.QuietSince < CardQuietFrames) return;
        s.CardOf = s.Changes;
        DrawCard(s, card);
    }

    async void DrawCard(Sheet s, GroundCard.Spec card)
    {
        _carding = true;
        try
        {
            if (s.Built is not { } built || !built.Touches(card.Uv, card.Size.X)) s.CardBuilt = null;
            else if (s.CardBuilt == null || s.CardBuiltOf != built.Key || s.CardBuiltStyle != Style || s.CardBuilt.GetSize() != card.Size)
            {
                (s.CardBuiltOf, s.CardBuiltStyle) = (built.Key, Style);
                s.CardBuilt = await GroundCard.Built(this, card, built);
            }
            s.CardAt = _frame;
            await GroundCard.Draw(this, s.Bake, card, s.CardBuilt);
            CardsDrawn++;
        }
        catch (Exception e) { GD.PushWarning("the ground's card picture could not be drawn: " + e.Message); }
        finally { _carding = false; }
        foreach (var old in _sheets.Concat(_retired.Values.Select(r => r.Sheet)).Where(c => c.CardBuilt != null).OrderByDescending(c => c.CardAt).Skip(MostKeptCards).ToList()) old.CardBuilt = null;
    }

    int Need(Sheet s, Look look, TileSight.Ground seen, Tile t, float relaxed, List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> wanted)
    {
        var uv = t.Uv;
        Span<Vector3> pts = stackalloc Vector3[8];
        int k = 0;
        foreach (var c in new[] { uv.Position, new Vector2(uv.End.X, uv.Position.Y), uv.End, new Vector2(uv.Position.X, uv.End.Y) })
        {
            pts[k++] = s.World(c, s.Low);
            pts[k++] = s.World(c, s.High);
        }
        foreach (var plane in look.Frustum)
        {
            bool allOut = true;
            foreach (var pt in pts)
                if (!plane.IsPointOver(pt)) { allOut = false; break; }
            if (allOut) return OutOfSight;
        }
        if (t.Level > 0 && OutOfView(s, seen, uv)) return OutOfSight;
        float size = 0;
        bool behind = false;
        Span<Vector2> screen = stackalloc Vector2[4];
        for (int i = 0; i < 4 && !behind; i++)
        {
            var corner = new Vector2(i is 0 or 3 ? uv.Position.X : uv.End.X, i < 2 ? uv.Position.Y : uv.End.Y);
            behind = !seen.At(corner.X, corner.Y, s.Rise(corner), out screen[i]);
        }
        if (!behind) size = ShownSize(screen);
        int mine = wanted.Count;
        wanted.Add((s, t, size, true));
        var call = behind || t.Level >= s.Levels ? TileSight.Call.Unseen : seen.Calls(uv, s.Rise, relaxed, t.Level);
        if (t.Level >= s.Levels || (!behind && (call == TileSight.Call.Met || call == TileSight.Call.Unseen && size <= (TilePx - 2 * GutterPx) * Sharpness * MathF.Pow(2, relaxed))))
        {
            _leaves.Add((s, t));
            return 0;
        }
        int finest = OutOfSight;
        for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++) finest = Math.Min(finest, Need(s, look, seen, new Tile(t.Level + 1, t.X * 2 + i, t.Y * 2 + j), relaxed, wanted));
        if (finest == OutOfSight) return 0;
        wanted[mine] = (s, t, size, finest < BlendedLevels);
        return finest + 1;
    }

    static bool OutOfView(Sheet s, TileSight.Ground seen, Rect2 uv)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int j = 0; j <= RiseSamples; j++)
            for (int i = 0; i <= RiseSamples; i++)
            {
                float rise = s.Rise(uv.Position + uv.Size * new Vector2(i, j) / RiseSamples);
                (low, high) = (Math.Min(low, rise), Math.Max(high, rise));
            }
        float pad = (high - low) * RisePad;
        return seen.Outside(uv, low - pad, high + pad);
    }

    static float ShownSize(Span<Vector2> corners)
    {
        float along = ((corners[1] - corners[0]).Length() + (corners[2] - corners[3]).Length()) / 2;
        float across = ((corners[3] - corners[0]).Length() + (corners[2] - corners[1]).Length()) / 2;
        return Math.Min(Math.Max(along, across), Math.Min(along, across) * MostStretch);
    }

    void Bake(List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> wanted, bool urgentOnly)
    {
        foreach (var (s, t, _, _) in wanted)
            if (s.Baked.TryGetValue(t, out int slot)) _slots[slot].Used = _frame;
        foreach (var (s, t) in _ahead)
            if (s.Baked.TryGetValue(t, out int slot)) _slots[slot].Used = _frame;
        bool Underway((Sheet Sheet, Tile Tile, float Size, bool Shown) w) => w.Sheet.Underway.Contains(w.Tile);
        bool Hurried((Sheet Sheet, Tile Tile, float Size, bool Shown) w) => w.Shown && w.Sheet.Urgent.Contains(w.Tile);
        bool Due((Sheet Sheet, Tile Tile, float Size, bool Shown) w) =>
            !w.Sheet.Baked.ContainsKey(w.Tile) || (w.Sheet.Stale.Contains(w.Tile) && (w.Shown || _frame - w.Sheet.StaledAt >= CoveredWaitFrames));
        int urgentLeft = UrgentBakesPerFrame - _baking.Count(b => b.Urgent);
        int room = _slots.Count(x => x.Owner == null || x.Used < _frame - 1);
        var todo = Fitting(wanted.Where(w => Hurried(w) && !Underway(w)).OrderByDescending(w => w.Tile.Level), Math.Max(0, urgentLeft), ref room);
        if (!urgentOnly)
            todo.AddRange(Fitting(wanted.Where(w => !Hurried(w) && !Underway(w) && Due(w))
                .OrderBy(w => w.Sheet.Baked.ContainsKey(w.Tile) ? 1 : 0).ThenBy(w => w.Tile.Level).ThenByDescending(w => w.Size), _bakes, ref room));
        if (!urgentOnly && todo.Count < _bakes)
            todo.AddRange(Fitting(_ahead.Select(a => (a.Sheet, a.Tile, Size: 0f, Shown: false)).Where(w => !Underway(w) && Due(w)), _bakes - todo.Count, ref room));
        if (!urgentOnly && todo.Count < _bakes) todo.AddRange(Leftover(todo).Take(_bakes - todo.Count));
        int making = Making;
        foreach (var w in todo)
        {
            var (s, t, _, _) = w;
            var uv = t.Uv;
            float g = uv.Size.X * GutterPx / (TilePx - 2 * GutterPx);
            var drawn = new Rect2(uv.Position.X - g, uv.Position.Y - g, uv.Size.X + 2 * g, uv.Size.Y + 2 * g);
            var painter = s.Built is { } built && built.Touches(drawn, TilePx) ? built : null;
            bool placed = s.Baked.TryGetValue(t, out int slot) || s.Held.TryGetValue(t, out slot);
            var picture = painter != null && placed ? Pictured(slot, s, t, painter) : null;
            bool pictured = painter == null || picture is { Ready: true };
            if (!pictured && picture == null && making >= MostMaking) continue;
            if (!placed) slot = Allocate();
            if (slot < 0) continue;
            _slots[slot] = (s, t, _frame);
            if (!pictured)
            {
                if (picture == null) making++;
                picture ??= Begun(painter!, s, t, slot, drawn);
                if (picture.Made.IsCompleted && !picture.Laid && _pointsLeft > 0) Lay(picture);
                if (!s.Baked.ContainsKey(t)) s.Held[t] = slot;
                continue;
            }
            s.Held.Remove(t);
            var mat = (ShaderMaterial)s.Bake.Duplicate();
            mat.SetShaderParameter("uv_rect", new Vector4(drawn.Position.X, drawn.Position.Y, drawn.Size.X, drawn.Size.Y));
            var quad = new ColorRect { Position = new Vector2(slot % Slots * TilePx, slot / Slots * TilePx), Size = new Vector2(TilePx, TilePx), Material = mat };
            _grounds.AddChild(quad);
            var over = painter == null ? null : Over(slot);
            if (over != null) _builts.AddChild(over);
            s.Underway.Add(t);
            s.Stale.Remove(t);
            _baking.Add((quad, over, s, t, slot, s.Urgent.Remove(t)));
        }
        if (_baking.Count > 0) _atlas.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    IEnumerable<(Sheet Sheet, Tile Tile, float Size, bool Shown)> Leftover(List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> todo)
    {
        var taken = todo.Select(w => (w.Sheet, w.Tile)).ToHashSet();
        return _sheets.Where(s => _frame - s.StaledAt >= CoveredWaitFrames)
            .SelectMany(s => s.Stale.Where(t => s.Baked.ContainsKey(t) && !s.Underway.Contains(t) && !taken.Contains((s, t))).Select(t => (Sheet: s, Tile: t, Size: 0f, Shown: false)))
            .OrderBy(w => w.Tile.Level);
    }

    internal static List<(Sheet Sheet, Tile Tile, float Size, bool Shown)> Fitting(IEnumerable<(Sheet Sheet, Tile Tile, float Size, bool Shown)> due, int most, ref int room)
    {
        var fit = new List<(Sheet Sheet, Tile Tile, float Size, bool Shown)>();
        foreach (var w in due)
        {
            if (fit.Count >= most) break;
            bool placed = w.Sheet.Baked.ContainsKey(w.Tile) || w.Sheet.Held.ContainsKey(w.Tile);
            if (!placed && room == 0) continue;
            if (!placed) room--;
            fit.Add(w);
        }
        return fit;
    }

    int Allocate()
    {
        int best = -1;
        long oldest = long.MaxValue;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i].Owner == null) return i;
            if (_slots[i].Used < _frame - 1 && _slots[i].Used < oldest) { oldest = _slots[i].Used; best = i; }
        }
        if (best < 0) return -1;
        var (owner, tile, _) = _slots[best];
        Unpicture(best);
        owner?.Held.Remove(tile);
        if (owner != null && owner.Baked.Remove(tile))
        {
            owner.Born.Remove(tile);
            owner.Stale.Remove(tile);
            owner.Urgent.Remove(tile);
            owner.PagesDirty = true;
        }
        _slots[best] = (null, default, 0);
        return best;
    }

    static void Repage(Sheet s, long frame)
    {
        s.Pages.Fill(new Color(0, 0, 0, 0));
        foreach (var t in s.Born.Where(b => frame - b.Value >= FadeFrames).Select(b => b.Key).ToList()) s.Born.Remove(t);
        foreach (var (t, slot) in s.Baked.OrderBy(b => b.Key.Level))
        {
            byte shown = s.Born.TryGetValue(t, out long born) ? (byte)Math.Clamp((frame - born + 1) * 255 / FadeFrames, 1, 254) : (byte)255;
            var entry = Color.Color8((byte)(slot % Slots), (byte)(slot / Slots), (byte)t.Level, shown);
            for (int level = t.Level; level <= Math.Min(s.Levels, FullLevels); level++)
            {
                int span = 1 << (level - t.Level);
                s.Pages.FillRect(new Rect2I((1 << level) + t.X * span, t.Y * span, span, span), entry);
            }
            for (int level = Math.Max(t.Level, FullLevels + 1); level <= s.Levels; level++)
            {
                int k = level - FullLevels - 1, span = 1 << (level - t.Level);
                var o = s.DeepOrigins[k];
                var cells = new Rect2I(t.X * span - o.X, t.Y * span - o.Y, span, span).Intersection(new Rect2I(0, 0, DeepReach, DeepReach));
                if (cells.HasArea()) s.Pages.FillRect(new Rect2I(cells.Position + new Vector2I(k % WindowsARow * DeepReach, WholeSide / 2 + k / WindowsARow * DeepReach), cells.Size), entry);
            }
        }
        for (int k = 0; k < s.Levels - FullLevels; k++)
        {
            var o = s.DeepOrigins[k];
            s.Pages.SetPixel(WholeSide - 1, WholeSide - 1 - k, Color.Color8((byte)(o.X & 255), (byte)(o.X >> 8), (byte)(o.Y & 255), (byte)(o.Y >> 8)));
        }
        s.PagesTex.Update(s.Pages);
        s.PagesDirty = false;
    }
}
