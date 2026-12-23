using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;
using Json = KTable.Core.Json;

namespace KTable.App;

sealed class ReliefTool
{
    const ulong SculptEveryMs = 16, PaintEveryMs = 12, ReadEveryMs = 100;
    const double LongestTick = 0.1, ShortestHold = 1.0 / 60, LineSeconds = 0.35;
    const int RingSteps = 48;
    const float HalfStrengthAt = 0.5f, ContourPx = 2f, ShapeLinePx = 2f;
    internal static readonly Color LineInk = new(1, 0.85f, 0.4f);
    const float SmallestBrush = 0.2f, LargestBrush = 400f;
    const float CloseSnapPx = 10f, ShapeLeastPx = 4f;
    const string NotYours = "Only umpires shape the ground, and not while a past turn is shown.";
    public const string GroundMoved = "The ground changed meanwhile: the stroke was not kept.";

    readonly TableContext _c;
    readonly ToolOverlay _overlay;
    readonly SheetLayer _sheets;
    SheetDef? _sheet;
    ReliefGrid? _draft, _from;
    Vec2? _last;
    Rect2? _dirty;
    CellBox _cells = CellBox.None;
    double _run;
    ulong _pushed;
    double? _level;
    Vec2? _held;
    bool _raised;
    ulong _readAt;
    string _read = "";
    (string Sheet, Vec2 At)? _end;
    List<Vec2>? _corners;
    Vec2? _cursor;
    Vec2 _across = new(1, 0);
    string? _shapeSheet;
    byte _salt;

    public ReliefTool(TableContext c, ToolOverlay overlay, SheetLayer sheets)
    {
        _c = c;
        _overlay = overlay;
        _sheets = sheets;
    }

    public event Action<string, Command>? Shaped;
    public event Action? Picked;

    public void Share(string sha, Command c) => Shaped?.Invoke(sha, c);

    Settings Cfg => _c.Settings;

    public const string LevelMode = "level";

    public static Brush BrushOf(string mode, double strength, double density = 1, byte salt = 0, byte detail = 0) => mode switch
    {
        "lower" => new Brush(BrushMode.Lower, 0, strength),
        "smooth" => new Brush(BrushMode.Smooth, 0, strength),
        "flatten" or LevelMode => new Brush(BrushMode.Flatten, 0, strength),
        _ when mode.StartsWith("paint:", StringComparison.Ordinal) => new Brush(BrushMode.Paint, 0, strength, GroundKinds.Of(mode[6..]) ?? GroundKinds.None, Density: density, Salt: salt, Detail: detail),
        _ => new Brush(BrushMode.Raise, 0, strength),
    };

    public static byte RollSalt() => (byte)Random.Shared.Next(1, byte.MaxValue + 1);

    string Laying => Cfg.ReliefMode[(Cfg.ReliefMode.IndexOf(':') + 1)..];

    Brush Current =>
        BrushOf(Cfg.ReliefMode, Cfg.ReliefStrength, Cfg.ReliefDensity, _salt, GroundKinds.DetailFor(Laying, Cfg.ReliefLevels(GroundKinds.Of(Laying) ?? GroundKinds.None))) with { Tip = Tip };

    BrushTip Tip => ReliefBrush.TipOf(Cfg.ReliefTip);

    public static bool Scaled(Session s) => s.View.Calibration.UnitsPerMeter is > 0;

    public static SheetDef? Target(Session s, SheetLayer sheets, Vec2 p) => s.Ground.ReliefAt(p) ?? sheets.TopAt(p)?.Def;

    bool Painting => Cfg.ReliefMode.StartsWith("paint:", StringComparison.Ordinal);
    public const string HillMode = "hill", RidgeMode = "ridge", ValleyMode = "valley", SlopeMode = "slope";

    public static bool Forms(string mode) => mode is HillMode or RidgeMode or ValleyMode or SlopeMode;

    public const string ContoursMode = "contours", RoughenMode = "roughen", ErodeMode = "erode", LiftMode = "lift";

    public static bool Finishes(string mode) => mode is RoughenMode or ErodeMode or LiftMode;

    Func<ReliefGrid, CellBox> Pass(SheetDef sheet)
    {
        double metre = _c.S.View.Calibration.UnitsPerMeter ?? 0, perMetre = PerMetreOf(sheet), width = Ground.FullWidth(sheet);
        double lift = Cfg.ReliefLift, depth = Cfg.ReliefErode, rough = Cfg.ReliefRough, grain = Cfg.ReliefGrain;
        string mode = Cfg.ReliefMode;
        int salt = _passSalt;
        return draft =>
        {
            double cell = width / Math.Max(1, draft.Cols - 1);
            return mode switch
            {
                LiftMode => ReliefFinish.Lift(draft, lift * perMetre),
                ErodeMode => ReliefFinish.Erode(draft, depth * perMetre, cell / metre, 1 / perMetre),
                _ => ReliefFinish.Roughen(draft, rough * perMetre, grain * metre / cell, salt),
            };
        };
    }

    PreviewKey PassKey(SheetDef sheet) => new((sheet.Id, Cfg.ReliefMode, Cfg.ReliefLift, Cfg.ReliefErode, Cfg.ReliefRough, Cfg.ReliefGrain, _passSalt, PerMetreOf(sheet)), []);

    void LayPass(SheetDef target)
    {
        if (!Hand(target, PassKey(target)))
        {
            if (!Open(target)) return;
            Lay(Pass(_sheet!)(_draft!));
        }
        _passSalt = RollSalt();
        _resting = target.Id;
        _restKey = PassKey(target);
    }

    const string Contour = "contour";

    string Paint => Painting ? Cfg.ReliefPaint : Cfg.ReliefMode is RidgeMode or ValleyMode ? "route" : Cfg.ReliefMode == ContoursMode ? Contour : Forms(Cfg.ReliefMode) ? Span : "brush";
    bool Filling => Paint == "fill";
    const string Span = "span";

    bool Shaping => Paint is "rect" or "ellipse" or "polygon" or "route" or Span or Contour or Line or Curve;
    bool Routing => Paint == "route";
    public const string Line = "line", Curve = "curve";
    bool Banding => Paint is Line or Curve;
    bool Strung => Routing || Paint == Curve;

    public static double HeightUnit(SheetDef s) => s.Relief is { Length: > 0 } ? s.Height : 1;

    public void Press(Vec2 g, bool line, bool pick, bool twice = false)
    {
        var s = _c.S;
        if (pick) { Pick(g); return; }
        if (!Shaping) DropShape();
        else if (_corners != null) { Corner(g, twice); return; }
        if (!s.CanEdit(Layers.Umpire)) { _c.Say(NotYours); return; }
        if (!Scaled(s)) { _c.Say(GroundKinds.NeedsScale + "."); return; }
        if (Painting && s.Relief.PaintBlocked) { _c.Say(s.Relief.Locked ? LockedWords : HiddenWords); return; }
        if (Target(s, _sheets, g) is not { } target) { _c.Say("Brush over a map sheet."); return; }
        if (Shaping)
        {
            _shapeSheet = target.Id;
            _corners = new() { g };
            _cursor = g;
            _across = PenTool.ScreenAcross(_c.Rig.Cam);
            _salt = RollSalt();
            return;
        }
        if (Finishes(Cfg.ReliefMode)) { LayPass(target); return; }
        if (!Open(target)) return;
        _salt = RollSalt();
        if (Filling) { Fill(g); return; }
        if (Painting) Refine([]);
        _last = line && _end is { } e && e.Sheet == target.Id ? e.At : null;
        if (!Timed) { Dab(g); return; }
        if (_last is { } from) Spread(from, g, LineSeconds * ReliefBrush.Dabs(_draft!, Uv(from), Uv(g), Radius));
        _held = g;
        _raised = _last != null;
        _last = g;
    }

    bool Timed => Cfg.ReliefMode is "raise" or "lower";

    double Radius => Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) / (Ground.FullWidth(_sheet!) / Math.Max(1, _draft!.Cols - 1));

    (double, double) Uv(Vec2 g) => Ground.Uv(_sheet!, g) ?? (0, 0);

    public void Tick(double delta, bool overUi)
    {
        _overUi = overUi;
        if (_held is { } at && _sheet != null && _draft != null)
        {
            Spread(_last ?? at, at, Math.Min(delta, LongestTick));
            _raised = true;
        }
        Preview();
    }

    ReliefPreview? _preview;
    ulong _previewedAt;
    bool _overUi;
    int _linesChanged;
    string? _passSheet, _resting;
    PreviewKey? _restKey;
    byte _passSalt = RollSalt();

    sealed record Previewed(SheetDef Sheet, PreviewKey Key, Func<Func<ReliefGrid, CellBox>> Make, bool Background);

    public bool Previewing => _preview is { Box.Empty: false };

    void Preview()
    {
        if (Wanted() is not { } want) { DropPreview(); return; }
        if (_preview is { } had && (had.Sheet.Id != want.Sheet.Id || !had.Holds(_c.S))) DropPreview();
        if ((_preview ??= ReliefPreview.Of(_c.S, want.Sheet, Painting)) is not { } p) return;
        p.Tick();
        if (want.Background) p.Work(want.Key, want.Make);
        else if (!Equals(want.Key, p.Shown) && Time.GetTicksMsec() - _previewedAt >= (Painting ? PaintEveryMs : SculptEveryMs))
        {
            _previewedAt = Time.GetTicksMsec();
            p.Lay(want.Key, want.Make());
        }
    }

    Previewed? Wanted()
    {
        if (_c.Tool != Tool.Relief || !_c.S.CanEdit(Layers.Umpire) || !Scaled(_c.S)) return null;
        if (Cfg.ReliefMode == ContoursMode) return ContoursWanted();
        if (Finishes(Cfg.ReliefMode)) return PassWanted();
        return _corners != null && Shaping ? ShapeWanted() : null;
    }

    Previewed? ShapeWanted()
    {
        if (SheetOf(_shapeSheet) is not { } sheet) return null;
        List<Vec2> outline = Pending() ?? [];
        return new Previewed(sheet, ShapeKey(sheet, outline), () => g => outline.Count == 0 ? CellBox.None : Laid(g, sheet, outline), false);
    }

    List<Vec2>? Pending()
    {
        if (_corners == null) return null;
        if (!Strung && Paint != "polygon") return _cursor is { } at && (at - _corners[0]).Length >= _overlay.Px(ShapeLeastPx) ? Outline(at) : null;
        if (!_overUi && _cursor is { } to) return Outline(to);
        if (Strung) return new List<Vec2>(_corners);
        return _corners.Count >= 3 ? new List<Vec2>(_corners) { _corners[0] } : null;
    }

    PreviewKey ShapeKey(SheetDef sheet, List<Vec2> outline) =>
        new((sheet.Id, Cfg.ReliefMode, Paint, Current, Cfg.ReliefBrush, Cfg.ReliefFormHeight, Cfg.ReliefProfile, Cfg.ReliefSlopeRise, PerMetreOf(sheet), Cfg.ReliefBand), outline.ToArray());

    Previewed? ContoursWanted()
    {
        var drawing = Drawing();
        if (drawing != null && _contourSheet != null && _shapeSheet != _contourSheet) drawing = null;
        if ((_contours.Count == 0 && drawing == null) || SheetOf(_contourSheet ?? _shapeSheet) is not { } sheet) return null;
        float height = Cfg.ReliefContourHeight;
        return new Previewed(sheet, ContourKey(sheet, drawing, height), () => Raising(sheet, drawing, height), true);
    }

    List<Vec2>? Drawing()
    {
        return _corners is { Count: >= 2 } && Paint == Contour ? new List<Vec2>(_corners) : null;
    }

    PreviewKey ContourKey(SheetDef sheet, List<Vec2>? drawing, float height) => new((sheet.Id, _linesChanged, drawing == null ? 0f : height, PerMetreOf(sheet)), drawing?.ToArray() ?? []);

    Func<ReliefGrid, CellBox> Raising(SheetDef sheet, List<Vec2>? drawing, float height)
    {
        double perMetre = PerMetreOf(sheet);
        var lines = _contours.ToList();
        if (drawing != null) lines.Add((drawing, height));
        var uv = lines.Select(c => new ContourLine(c.Points.Select(p => Ground.UvOf(sheet, p)).ToList(), c.Metres * perMetre)).ToList();
        return draft => ReliefContours.Raise(draft, uv);
    }

    Previewed? PassWanted()
    {
        if (!_overUi) _passSheet = Hovered()?.Id;
        if (SheetOf(_passSheet) is not { } sheet) { _resting = null; return null; }
        var key = PassKey(sheet);
        if (_resting != null && (_resting != sheet.Id || !Equals(key, _restKey))) _resting = null;
        return _resting != null ? null : new Previewed(sheet, key, () => Pass(sheet), true);
    }

    SheetDef? Hovered() => _c.Rig != null && _c.Ground(Pointer.In(_c.Scene.GetViewport())) is { } g ? Target(_c.S, _sheets, g) : null;

    SheetDef? SheetOf(string? id) => id == null ? null : _c.S.View.Sheets.FirstOrDefault(x => x.Id == id);

    bool Hand(SheetDef target, PreviewKey key)
    {
        _preview?.Tick();
        if (_preview is not { } p || p.Sheet.Id != target.Id || p.Box.Empty || !Equals(p.Shown, key) || !p.Holds(_c.S)) return false;
        _preview = null;
        _sheet = Json.Clone(target);
        _draft = p.Grid;
        _from = p.Under;
        _level = null;
        _run = 0;
        _dirty = WorldBox(_sheet, _draft, p.Box);
        _cells = p.Box;
        Push();
        p.Drop();
        return true;
    }

    void DropPreview()
    {
        _preview?.Drop();
        _preview = null;
    }

    double PerMetreOf(SheetDef s) => (_c.S.View.Calibration.UnitsPerMeter ?? 0) / (Ground.FullWidth(s) * Math.Max(HeightUnit(s), 1e-6));

    double PerMetre => PerMetreOf(_sheet!);

    public static ReliefGrid Blank(SheetDef s)
    {
        var c = s.Crop ?? SheetGeometry.Whole;
        return ReliefGrid.Flat(Ground.FullWidth(s), s.Size.H / Math.Max(1e-6, c.H));
    }

    void Spread(Vec2 from, Vec2 to, double seconds)
    {
        if (_sheet == null || _draft == null || Ground.Uv(_sheet, to) is not var (u1, v1) || Ground.Uv(_sheet, from) is not var (u0, v0)) return;
        double perMetre = PerMetre;
        bool lowers = Cfg.ReliefMode == "lower" != Input.IsKeyPressed(Key.Ctrl);
        float stop = lowers ? Cfg.ReliefDownTo : Cfg.ReliefUpTo;
        var brush = new Brush(lowers ? BrushMode.Lower : BrushMode.Raise, 0, 1, Rise: Cfg.ReliefRate * seconds * perMetre / ReliefBrush.Dabs(_draft, (u0, v0), (u1, v1), Radius),
            Limit: stop > 0 ? stop * perMetre : null, Hardness: Cfg.ReliefHardness, Tip: Tip);
        _last = to;
        Shown(ReliefBrush.Stroke(_draft, new List<(double, double)> { (u0, v0), (u1, v1) }, Radius, brush));
    }

    void Shown(CellBox box)
    {
        if (box.Empty || _sheet == null || _draft == null) return;
        var area = WorldBox(_sheet, _draft, box);
        _dirty = _dirty is { } d ? d.Merge(area) : area;
        _cells = _cells.Union(box);
        if (Time.GetTicksMsec() - _pushed >= (Painting ? PaintEveryMs : SculptEveryMs)) Push();
    }

    public string? Readout()
    {
        if (_c.Tool != Tool.Relief || Painting || _c.Rig == null || Time.GetTicksMsec() - _readAt < ReadEveryMs) return null;
        _readAt = Time.GetTicksMsec();
        if (_c.Ground(_c.Scene.GetViewport().GetMousePosition()) is not { } g || _c.S.View.Calibration.UnitsPerMeter is not > 0 and var _) return null;
        var under = _c.S.Ground.DrawnUnder(g);
        double metres = under.Height / _c.S.View.Calibration.UnitsPerMeter!.Value, slope = Math.Atan(Math.Sqrt(under.SlopeX * under.SlopeX + under.SlopeZ * under.SlopeZ)) * 180 / Math.PI;
        string read = $"{metres:0.#} m · {slope:0}°";
        if (read == _read) return null;
        return _read = read;
    }

    bool Open(SheetDef target)
    {
        ReliefGrid? existing = null;
        if (target.Relief is { Length: > 0 } && (existing = _c.S.Relief.Under(target)) == null) { _c.Say("The relief is still loading."); return false; }
        _sheet = Json.Clone(target);
        _draft = existing?.Copy() ?? Blank(target);
        if (Painting) _c.S.Relief.Aim(_draft);
        _from = existing;
        _level = null;
        _run = 0;
        return true;
    }

    void Pick(Vec2 g)
    {
        if (!Painting)
        {
            if (_c.S.View.Calibration.UnitsPerMeter is not > 0 and var _) return;
            Cfg.ReliefLevel = (float)Math.Round(_c.S.Ground.At(g) / _c.S.View.Calibration.UnitsPerMeter!.Value, 1);
            Cfg.ReliefMode = LevelMode;
            Cfg.Save();
            Picked?.Invoke();
            return;
        }
        byte kind = _c.S.Ground.KindAt(g);
        if (kind != GroundKinds.None && !GroundKinds.Brushes.Contains(kind)) return;
        Cfg.ReliefMode = "paint:" + GroundKinds.Painted(kind, _c.S.Ground.DetailAt(g));
        if (kind == GroundKinds.Wood) Cfg.ReliefForest = GroundKinds.ForestOf(_c.S.Ground.DetailAt(g));
        Cfg.Save();
        Picked?.Invoke();
    }

    void Fill(Vec2 g)
    {
        if (_sheet == null || _draft == null || Ground.Uv(_sheet, g) is not var (u, v)) return;
        var box = ReliefBrush.Fill(_draft, u, v, Current, Cfg.FillStopsAtGrid ? GridCells.OnSheetIn(_c.S.View.Grid, _sheet, g) : null);
        _end = (_sheet.Id, g);
        Lay(box);
    }

    void Corner(Vec2 g, bool twice)
    {
        var corners = _corners!;
        if (Paint == Contour)
        {
            bool closes = corners.Count >= 3 && (g - corners[0]).Length <= _overlay.Px(CloseSnapPx);
            if (closes || twice || (g - corners[^1]).Length <= _overlay.Px(CloseSnapPx)) Keep(closes ? new List<Vec2>(corners) { corners[0] } : corners);
            else corners.Add(g);
            return;
        }
        var back = Strung ? corners[^1] : corners[0];
        bool enough = Routing || corners.Count >= (Paint == Curve ? 2 : 3);
        if (enough && (twice || (g - back).Length <= _overlay.Px(CloseSnapPx))) Close(corners);
        else if (!twice) corners.Add(g);
    }

    List<Vec2>? Outline(Vec2 at)
    {
        if (_corners == null) return null;
        if (Strung || Paint == Contour) return new List<Vec2>(_corners) { at };
        if (Paint is Span or Line) return new List<Vec2> { _corners[0], at };
        if (Paint == "polygon") return new List<Vec2>(_corners) { at, _corners[0] };
        var a = _corners[0];
        var b = Input.IsKeyPressed(Key.Shift) ? Polyline.Squared(a, at, _across) : at;
        return Polyline.ShapePoints(Paint, Input.IsKeyPressed(Key.Alt) ? a - (b - a) : a, b, _across);
    }

    List<Vec2>? Clicked()
    {
        if (_corners is not [var at]) return null;
        double r = Math.Clamp(Cfg.ReliefCircle, SmallestBrush, LargestBrush);
        if (Cfg.ReliefMode == HillMode) return new List<Vec2> { at, new(at.X + r, at.Z) };
        return Painting && Paint == "ellipse" ? Polyline.ShapePoints(Paint, at - new Vec2(r, r), at + new Vec2(r, r), _across) : null;
    }

    void Close(List<Vec2> outline)
    {
        var id = _shapeSheet;
        ForgetCorners();
        if (!_c.S.CanEdit(Layers.Umpire))
        {
            _c.Say(NotYours);
            DropPreview();
            return;
        }
        if (SheetOf(id) is not { } target) { DropPreview(); return; }
        if (!Refines(target, outline) && Hand(target, ShapeKey(target, outline))) return;
        if (!Open(target)) { DropPreview(); return; }
        if (Painting) Refine(outline);
        if (Routing && !Forms(Cfg.ReliefMode) && _c.S.View.Calibration.UnitsPerMeter is not > 0) _c.Say(GroundKinds.NeedsScale + ".");
        Lay(Laid(_draft!, _sheet!, outline));
    }

    CellBox Laid(ReliefGrid draft, SheetDef sheet, List<Vec2> outline)
    {
        var uv = outline.Select(p => Ground.UvOf(sheet, p)).ToList();
        if (Forms(Cfg.ReliefMode)) return Formed(draft, sheet, uv);
        if (Banding) return ReliefBrush.Band(draft, Course(sheet, outline), BandCells(sheet, draft), Current);
        if (!Routing) return ReliefBrush.Shape(draft, uv, Current);
        double metre = _c.S.View.Calibration.UnitsPerMeter ?? 0;
        if (metre <= 0) return CellBox.None;
        double cell = Ground.FullWidth(sheet) / Math.Max(1, draft.Cols - 1);
        return GroundRoute.Lay(draft, Current, uv, Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) / cell, cell / metre, HeightUnit(sheet) / metre);
    }

    List<(double u, double v)> Course(SheetDef sheet, List<Vec2> outline) =>
        (Paint == Curve && outline.Count > 2 ? Polyline.Smooth(outline, false) : outline).Select(p => Ground.UvOf(sheet, p)).ToList();

    double BandCells(SheetDef sheet, ReliefGrid draft) =>
        Cfg.ReliefBand / 2 * (_c.S.View.Calibration.UnitsPerMeter ?? 0) / (Ground.FullWidth(sheet) / Math.Max(1, draft.Cols - 1));

    double HalfCells(SheetDef sheet, ReliefGrid g, List<Vec2> outline)
    {
        double cell = Ground.FullWidth(sheet) / Math.Max(1, g.Cols - 1);
        if (Banding) return BandCells(sheet, g);
        if (outline.Count < 2 || Routing) return ReliefBrush.HalfPainted(Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) / cell);
        double area = 0, round = 0;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            area += outline[j].X * outline[i].Z - outline[i].X * outline[j].Z;
            round += (outline[i] - outline[j]).Length;
        }
        return round <= 0 ? 0 : Math.Abs(area) / 2 / round / cell;
    }

    bool Refines(SheetDef sheet, List<Vec2> outline) =>
        Painting && (_c.S.Relief.Under(sheet) ?? Blank(sheet)) is var g && ReliefBrush.TimesFiner(g, HalfCells(sheet, g, outline)) > 1;

    public static ReliefGrid FineFor(SheetDef sheet, ReliefGrid grid, double radius)
    {
        double cell = Ground.FullWidth(sheet) / Math.Max(1, grid.Cols - 1);
        int times = ReliefBrush.TimesFiner(grid, ReliefBrush.HalfPainted(radius) / cell);
        return times == 1 ? grid : grid.Finer(times);
    }

    void Refine(List<Vec2> outline)
    {
        int times = ReliefBrush.TimesFiner(_draft!, HalfCells(_sheet!, _draft!, outline));
        if (times == 1) return;
        _draft = _draft!.Finer(times);
        _c.S.Relief.Aim(_draft);
    }

    CellBox Formed(ReliefGrid draft, SheetDef sheet, List<(double u, double v)> uv)
    {
        double perMetre = PerMetreOf(sheet), height = Cfg.ReliefFormHeight * perMetre;
        double across = Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) / (Ground.FullWidth(sheet) / Math.Max(1, draft.Cols - 1));
        return Cfg.ReliefMode switch
        {
            HillMode => ReliefForms.Hill(draft, uv[0], uv[^1], height, Cfg.ReliefProfile),
            SlopeMode => ReliefForms.Slope(draft, uv[0], uv[^1], across, Cfg.ReliefSlopeRise * perMetre),
            ValleyMode => ReliefForms.Ridge(draft, uv, across, -height, Cfg.ReliefProfile),
            _ => ReliefForms.Ridge(draft, uv, across, height, Cfg.ReliefProfile),
        };
    }

    void Lay(CellBox box)
    {
        if (_sheet == null || _draft == null) return;
        if (box.Empty)
        {
            _sheet = null;
            _draft = null;
            DropPreview();
            return;
        }
        _dirty = WorldBox(_sheet, _draft, box);
        _cells = box;
        Push();
        DropPreview();
    }

    readonly List<(List<Vec2> Points, float Metres)> _contours = new();
    string? _contourSheet;

    public int Contours => _contours.Count;

    void Keep(List<Vec2> points)
    {
        var id = _shapeSheet;
        ForgetCorners();
        if (points.Count < 2 || id == null) return;
        if (_contours.Count > 0 && _contourSheet != id) { _c.Say("Contours stay on one sheet: raise or clear these first."); return; }
        _contourSheet = id;
        _contours.Add((new List<Vec2>(points), Cfg.ReliefContourHeight));
        _linesChanged++;
        Cfg.ReliefContourHeight = Math.Clamp(Cfg.ReliefContourHeight + Cfg.ReliefContourStep, 0, Settings.HighestReliefLimit);
        Cfg.Save();
        Picked?.Invoke();
    }

    public void DropContour()
    {
        if (_contours.Count == 0) return;
        _contours.RemoveAt(_contours.Count - 1);
        _linesChanged++;
        Picked?.Invoke();
    }

    public void ClearContours()
    {
        if (Paint == Contour) ForgetCorners();
        _contours.Clear();
        _contourSheet = null;
        _linesChanged++;
        Picked?.Invoke();
    }

    public bool ContoursPending => Cfg.ReliefMode == ContoursMode && (_contours.Count > 0 || _corners is { Count: >= 2 });

    public bool RaisePending()
    {
        if (_c.Tool != Tool.Relief || !ContoursPending) return false;
        RaiseContours();
        return true;
    }

    public void RaiseContours()
    {
        if (_corners is { Count: >= 2 } open && Paint == Contour) Keep(open);
        if (_contours.Count == 0) return;
        if (!_c.S.CanEdit(Layers.Umpire)) { _c.Say(NotYours); return; }
        if (SheetOf(_contourSheet) is not { } target) return;
        if (!Hand(target, ContourKey(target, null, 0)))
        {
            if (!Open(target)) return;
            Lay(Raising(_sheet!, null, 0)(_draft!));
        }
        _contours.Clear();
        _contourSheet = null;
        _linesChanged++;
        Finish();
        Picked?.Invoke();
    }

    public bool DropShape()
    {
        bool open = ForgetCorners();
        if (Cfg.ReliefMode != ContoursMode && !Finishes(Cfg.ReliefMode)) DropPreview();
        return open;
    }

    public bool Unpoint()
    {
        if (_corners == null) return false;
        if (_corners.Count > 1) _corners.RemoveAt(_corners.Count - 1);
        else DropShape();
        return true;
    }

    bool ForgetCorners()
    {
        bool open = _corners != null;
        _corners = null;
        _cursor = null;
        _shapeSheet = null;
        return open;
    }

    public void Motion(Vec2 g)
    {
        if (_held is { } held) { _held = Polyline.Lazy(held, g, Reach); return; }
        if (_corners != null) _cursor = g;
        else if (_draft != null && !Filling && !Finishes(Cfg.ReliefMode)) Dab(_last is { } centre ? Polyline.Lazy(centre, g, Reach) : g);
    }

    internal double Reach => _overlay.Px(Cfg.ReliefSmoothing);

    Vec2 Trailing(Vec2 at) => Cfg.ReliefSmoothing <= 0 ? at : _held ?? (_draft != null && !Filling ? _last : null) ?? at;

    void Dab(Vec2 g)
    {
        if (_sheet == null || _draft == null) return;
        var from = _last ?? g;
        _last = g;
        if (Ground.Uv(_sheet, g) is not var (u1, v1) || Ground.Uv(_sheet, from) is not var (u0, v0)) return;
        double cell = Ground.FullWidth(_sheet) / Math.Max(1, _draft.Cols - 1);
        double radius = Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) / cell;
        var brush = Current;
        if (!Painting) brush = brush with { Hardness = Cfg.ReliefHardness };
        if (Cfg.ReliefMode == LevelMode) brush = brush with { Level = Cfg.ReliefLevel * PerMetre, Strength = 1 };
        else if (brush.Mode == BrushMode.Flatten) { _level ??= _draft.HeightAt(u0, v0); brush = brush with { Level = _level }; }
        Shown(ReliefBrush.Stroke(_draft, new List<(double, double)> { (u0, v0), (u1, v1) }, radius, brush with { Run = _run }));
        _run += ReliefBrush.Run(_draft, (u0, v0), (u1, v1));
    }

    void Push()
    {
        if (_sheet == null || _draft == null) return;
        _pushed = Time.GetTicksMsec();
        _c.S.Relief.Draft(_sheet.Id, _draft, _dirty, _dirty == null || _cells.Empty ? null : _cells, !Painting);
        _dirty = null;
        _cells = CellBox.None;
    }

    public static Rect2 WorldBox(SheetDef s, ReliefGrid g, CellBox box)
    {
        double u0 = box.X0 / (double)(g.Cols - 1), u1 = box.X1 / (double)(g.Cols - 1), v0 = box.Y0 / (double)(g.Rows - 1), v1 = box.Y1 / (double)(g.Rows - 1);
        var first = Coords.ToWorld(Ground.FromUv(s, u0, v0));
        var r = new Rect2(new Vector2(first.X, first.Z), Vector2.Zero);
        foreach (var (u, v) in new[] { (u1, v0), (u1, v1), (u0, v1) })
        {
            var w = Coords.ToWorld(Ground.FromUv(s, u, v));
            r = r.Expand(new Vector2(w.X, w.Z));
        }
        return r.Grow((float)(Ground.FullWidth(s) / Math.Max(1, g.Cols - 1)));
    }

    public void Release()
    {
        if (_corners != null && !Strung && Paint != "polygon" && Paint != Contour)
        {
            var at = _cursor ?? _corners[0];
            if ((at - _corners[0]).Length >= _overlay.Px(ShapeLeastPx) && Outline(at) is { } outline) Close(outline);
            else if (Clicked() is { } circle) Close(circle);
            else DropShape();
        }
        if (_sheet == null || _draft == null) return;
        if (_held is { } held && !_raised) Spread(held, held, ShortestHold);
        _held = null;
        Finish();
    }

    void Finish()
    {
        if (_sheet == null || _draft == null) return;
        if (_dirty != null) Push();
        var sheet = _sheet;
        var grid = _draft;
        if (_last is { } end) _end = (sheet.Id, end);
        _sheet = null;
        _draft = null;
        _last = null;
        Commit(_c.S, sheet, grid, _from, (sha, c) => Shaped?.Invoke(sha, c), _c.Say);
    }

    public const string LockedWords = "This ground layer is locked.", HiddenWords = "This ground layer is hidden.";

    public static void Commit(Session s, SheetDef sheet, ReliefGrid grid, ReliefGrid? from, Action<string, Command> share, Action<string> say)
    {
        s.Relief.Settle(grid);
        var root = s.Store.Root;
        lock (SavingInOrder) _saving = _saving.ContinueWith(_ =>
        {
            try
            {
                var (sha, _) = ReliefImport.Save(grid, root);
                Callable.From(() =>
                {
                    s.Relief.Remember(sha, grid);
                    if (sha == sheet.Relief) { s.Relief.Settle(sheet.Id, grid); return; }
                    if (!s.Relief.Stands(sheet.Id, from))
                    {
                        s.Relief.Draft(sheet.Id, null);
                        say(GroundMoved);
                        return;
                    }
                    share(sha, new SetSheetRelief { Id = sheet.Id, Relief = sha, Height = HeightUnit(sheet), Base = s.Relief.Ask(sheet.Id, sha) });
                }).CallDeferred();
            }
            catch (Exception e)
            {
                var why = e.Message;
                Callable.From(() =>
                {
                    s.Relief.Settle(sheet.Id, grid);
                    say("The relief could not be saved: " + why);
                    GD.PrintErr("[relief] saving a shaped relief: " + why);
                }).CallDeferred();
            }
        }, TaskScheduler.Default);
    }

    static readonly object SavingInOrder = new();
    static Task _saving = Task.CompletedTask;

    public void Refused(string why)
    {
        if (why != SetSheetRelief.GroundChanged || !_c.S.Relief.Refused()) return;
        Cancel();
        _c.Say(GroundMoved);
    }

    public void Cancel()
    {
        if (_sheet != null) _c.S.Relief.Draft(_sheet.Id, null);
        _sheet = null;
        _draft = null;
        _last = null;
        ForgetCorners();
        DropPreview();
        _resting = null;
    }

    public bool Heights { get; set; }

    public bool HeightsShown { get; private set; }

    void ShowHeights(bool on)
    {
        if (on == HeightsShown) return;
        HeightsShown = on;
        RenderingServer.GlobalShaderParameterSet(ReliefSurface.HeightsParameter, on ? 1f : 0f);
    }

    public void Draw()
    {
        ShowHeights(Heights && _c.Tool == Tool.Relief && !Painting);
        if (_c.Tool != Tool.Relief || _c.Rig == null) return;
        var mouse = _c.Scene.GetViewport().GetMousePosition();
        var g = _c.Ground(mouse);
        var mat = new StandardMaterial3D { AlbedoColor = LineInk, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };
        if (Cfg.ReliefMode == ContoursMode) _overlay.CasedPx(_contours.Select(c => c.Points), LineInk, ContourPx);
        if (Shaping)
        {
            if (_corners == null || Outline(g ?? _cursor ?? _corners[^1]) is not { } outline) return;
            _overlay.CasedPx([outline], LineInk, ShapeLinePx);
            if (Cfg.ReliefMode == HillMode && !Painting) _overlay.RibbonPx(_overlay.Mesh, mat, Ring(_corners[0], (outline[^1] - _corners[0]).Length), _overlay.Lift, 2f);
            if (Paint == "polygon" || Paint == Contour || Strung) _overlay.RibbonPx(_overlay.Mesh, mat, Ring(Strung ? _corners[^1] : _corners[0], _overlay.Px(CloseSnapPx)), _overlay.Lift, 2f);
            return;
        }
        if (g is not { } at || Filling) return;
        if (_draft == null && _end is { } e && Input.IsKeyPressed(Key.Shift) && ReliefAt(at)?.Id == e.Sheet)
            _overlay.SegPx(_overlay.Mesh, mat, e.At, at, _overlay.Lift, 2f);
        var centre = Trailing(at);
        if ((centre - at).Length > 0) _overlay.SegPx(_overlay.Mesh, mat, centre, at, _overlay.Lift, 1f);
        _overlay.RibbonPx(_overlay.Mesh, mat, Tipped(centre, Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush)), _overlay.Lift, 2f);
        float half = Cfg.ReliefHardness + (1 - Cfg.ReliefHardness) * HalfStrengthAt;
        if (!Painting) _overlay.RibbonPx(_overlay.Mesh, mat, Tipped(centre, Math.Clamp(Cfg.ReliefBrush, SmallestBrush, LargestBrush) * half), _overlay.Lift, 1f);
    }

    List<Vec2> Tipped(Vec2 c, double r) => TipOutline(c, r, Tip, (_sheet ?? ReliefAt(c))?.RotDeg ?? 0);

    internal static List<Vec2> TipOutline(Vec2 c, double r, BrushTip tip, double turnDeg)
    {
        if (tip == BrushTip.Round) return Ring(c, r);
        (double Right, double Down)[] corners = tip == BrushTip.Square ? [(-r, -r), (r, -r), (r, r), (-r, r)] : [(-r, 0), (0, -r), (r, 0), (0, r)];
        var outline = corners.Select(k => c + SheetGeometry.Offset(k.Right, k.Down, turnDeg)).ToList();
        outline.Add(outline[0]);
        return outline;
    }

    static List<Vec2> Ring(Vec2 c, double r)
    {
        var ring = new List<Vec2>();
        for (int i = 0; i <= RingSteps; i++)
        {
            double a = i * Math.Tau / RingSteps;
            ring.Add(new Vec2(c.X + Math.Cos(a) * r, c.Z + Math.Sin(a) * r));
        }
        return ring;
    }

    SheetDef? ReliefAt(Vec2 g) => Target(_c.S, _sheets, g);

    public void Resize(bool up)
    {
        Cfg.ReliefBrush = Math.Clamp(Cfg.ReliefBrush * (up ? 1.15f : 1 / 1.15f), SmallestBrush, LargestBrush);
        Cfg.Save();
    }
}
