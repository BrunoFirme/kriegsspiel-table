using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class SheetLayer
{
    readonly TableContext _c;
    readonly CameraControl _cam;
    readonly Dictionary<string, SheetNode> _sheets = new();
    public Node3D Root = null!;
    public string? SelectedId;
    readonly Queue<string> _toBuild = new();
    readonly Dictionary<string, Rect2?> _queued = new();
    bool _planDue;

    public SheetLayer(TableContext c, CameraControl cam) { _c = c; _cam = cam; }

    public Dictionary<string, SheetNode>.ValueCollection Nodes => _sheets.Values;
    public int Count => _sheets.Count;
    public bool TryGet(string id, out SheetNode node) => _sheets.TryGetValue(id, out node!);

    public SheetNode? Selected => SelectedId != null && _sheets.TryGetValue(SelectedId, out var s) ? s : null;

    public event Action<Rect2?>? GroundChanged;
    ReliefCache? _watched;

    void Watch()
    {
        var relief = _c.S.Relief;
        if (_watched == relief) return;
        if (_watched != null)
        {
            _watched.Changed -= Reground;
            _watched.Reshaped -= Reshaped;
        }
        _watched = relief;
        relief.Changed += Reground;
        relief.Reshaped += Reshaped;
    }

    void Reshaped(string sheetId)
    {
        if (!GodotObject.IsInstanceValid(Root) || !Root.IsInsideTree()) return;
        if (_sheets.TryGetValue(sheetId, out var n) && GodotObject.IsInstanceValid(n)) n.Reworked();
        else _watched?.Invalidate();
    }

    void Reground(Rect2? where)
    {
        Stack();
        foreach (var (id, n) in _sheets)
        {
            n.Covered = Covered;
            if (n.Touches(where)) Queue(id, where);
        }
        GroundChanged?.Invoke(where);
    }

    void Queue(string id, Rect2? where)
    {
        if (_queued.TryGetValue(id, out var had)) { _queued[id] = had is { } a && where is { } b ? a.Merge(b) : null; return; }
        _queued[id] = where;
        _toBuild.Enqueue(id);
    }

    public void RegroundAll() => Reground(null);

    bool Covered(SheetNode under, Vector3[] corners) => _sheets.Values.Any(o => o != under && o.Hides && o.Place > under.Place && corners.All(o.ContainsWorld));

    void Stack()
    {
        var levels = SheetStack.Levels(_c.S.View.Sheets);
        int place = 0, top = 0;
        foreach (var sh in SheetStack.TopDown(_c.S.View.Sheets).AsEnumerable().Reverse())
        {
            top = Math.Max(top, levels[sh.Id]);
            if (_sheets.TryGetValue(sh.Id, out var n)) n.Stacked(place, levels[sh.Id]);
            place++;
        }
        _c.SheetsTop = top * SheetNode.ZStep;
        foreach (var (id, over) in SheetStack.Slivers(_c.S.View.Sheets))
            if (_sheets.TryGetValue(id, out var n)) n.CoveredBy(over.Where(o => _sheets.TryGetValue(o.Id, out var on) && (on.Hides || on.Drawn && !o.HasPicture)).ToList());
    }

    void Uncovered(SheetNode over)
    {
        var box = over.WorldBox();
        foreach (var (id, n) in _sheets) if (n != over && n.Place < over.Place && n.Touches(box)) Queue(id, null);
    }

    public void Restack(string id, int place)
    {
        var moves = SheetStack.Placed(_c.S.View.Sheets, id, place).Select(m => (Command)new MoveSheet { Id = m.Sheet.Id, Pos = m.Sheet.Pos, RotDeg = m.Sheet.RotDeg, Z = m.Z }).ToList();
        if (moves.Count > 0) _c.S.Do(moves.Count == 1 ? moves[0] : new Batch { Items = moves });
    }

    static readonly HashSet<string> NoneHidden = new();

    string Scenario => _c.S.View.ScenarioId;

    public IReadOnlySet<string> Hidden => _c.Settings.HiddenSheets.GetValueOrDefault(Scenario) ?? NoneHidden;

    public void Show(string id, bool shown)
    {
        var hidden = _c.Settings.HiddenSheets;
        if (!hidden.TryGetValue(Scenario, out var set)) hidden[Scenario] = set = new();
        if (!(shown ? set.Remove(id) : set.Add(id))) return;
        if (set.Count == 0) hidden.Remove(Scenario);
        _c.Settings.Save();
        if (_sheets.TryGetValue(id, out var n)) n.Visible = shown;
        if (!shown && SelectedId == id) Select(null);
        _planDue = true;
        RegroundAll();
    }

    void GroundMoved()
    {
        Watch();
        Stack();
        _planDue = true;
        _c.S.Relief.Invalidate();
    }

    public void Clear()
    {
        foreach (var n in _sheets.Values) n.QueueFree();
        _sheets.Clear();
        _toBuild.Clear();
        _queued.Clear();
        _loadingSince.Clear();
        _c.Labels.RemoveWhere(k => k.StartsWith("sheet:"));
        GroundMoved();
    }

    public void Add(SheetDef sh)
    {
        Lay(sh);
        GroundMoved();
    }

    public void AddAll(IEnumerable<SheetDef> sheets)
    {
        foreach (var sh in sheets) Lay(sh);
        GroundMoved();
    }

    void Lay(SheetDef sh)
    {
        var n = SheetNode.Create(sh, _c.S.Assets, _c.S.Relief);
        string id = sh.Id;
        n.BuiltHere = () => _c.S.View.Built.Where(b => b.Sheet == id).ToList();
        n.IndexKnown += () => _planDue = true;
        n.PictureRefused += () => _c.Say(RefusedLine(n));
        n.HidingChanged += () => { Stack(); Uncovered(n); };
        _planDue = true;
        n.Visible = !Hidden.Contains(sh.Id);
        Root.AddChild(n);
        _sheets[sh.Id] = n;
        n.SetSelected(sh.Id == SelectedId);
    }

    static string RefusedLine(SheetNode n)
    {
        string now = Graphics.RendererName(Graphics.RendererNow), name = n.Def.Name.Length > 0 ? n.Def.Name : "sheet";
        if (n.Picture?.Unshown != true) return $"{now} holds map {name} only at lower detail";
        return Graphics.CanChooseRenderer ? $"{now} refused map {name}: try {Graphics.RendererName(Graphics.OtherRenderer(Graphics.RendererNow))} in Settings" : $"{now} refused map {name}";
    }

    public event Action? Built;

    public void BuiltChanged()
    {
        Rescaled();
        Built?.Invoke();
    }

    public void Rescaled()
    {
        foreach (var n in _sheets.Values) n.Rebuilt();
    }

    public void Arrived(string id)
    {
        if (_sheets.ContainsKey(id) || _c.S.View.Sheets.FirstOrDefault(s => s.Id == id) is not { } added) return;
        Add(added);
        _cam.FitRange();
        if (!_pickNext) return;
        _pickNext = false;
        Select(id);
    }

    public void Refresh()
    {
        foreach (var sh in _c.S.View.Sheets) if (_sheets.TryGetValue(sh.Id, out var n)) { n.UpdateDef(sh); n.RefreshOutline(); }
        _cam.FitRange();
        GroundMoved();
    }

    public void Recut(string id)
    {
        if (_sheets.Remove(id, out var oldSheet)) oldSheet.QueueFree();
        Unlabel(id);
        if (_c.S.View.Sheets.FirstOrDefault(s => s.Id == id) is { } ns) Add(ns);
        else GroundMoved();
    }

    public void Reliefed(string id, bool asShown = false)
    {
        if (!_sheets.TryGetValue(id, out var n) || _c.S.View.Sheets.FirstOrDefault(s => s.Id == id) is not { } sh) { Recut(id); return; }
        bool same = asShown && n.Def.Height == sh.Height && n.Def.Relief is { Length: > 0 } == sh.Relief is { Length: > 0 };
        n.UpdateDef(sh);
        if (same) Watch();
        else GroundMoved();
    }

    public void Fade(string id, double opacity)
    {
        if (!_sheets.TryGetValue(id, out var n)) return;
        n.Fade(opacity);
        _planDue = true;
    }

    public void Faded(string id)
    {
        if (_c.S.View.Sheets.FirstOrDefault(s => s.Id == id) is not { } sh || !_sheets.TryGetValue(id, out var n)) return;
        n.UpdateDef(sh);
        n.Fade(sh.Seen);
        _planDue = true;
    }

    public void Remove(string id)
    {
        if (_sheets.Remove(id, out var rn)) rn.QueueFree();
        Unlabel(id);
        if (SelectedId == id) SelectedId = null;
        GroundMoved();
    }

    public void Select(string? id)
    {
        if (SelectedId != null && _sheets.TryGetValue(SelectedId, out var o)) o.SetSelected(false);
        bool fresh = id != null && id != SelectedId;
        SelectedId = id;
        if (id != null && _sheets.TryGetValue(id, out var n)) n.SetSelected(true);
        Dragged = false;
        ShowSnap(null, null);
        if (fresh && _c.S.View.Sheets.FirstOrDefault(s => s.Id == id) is { } sh) TellHandling(sh);
        _c.NotifySelectionChanged();
    }

    static string Named(SheetDef sh) => sh.Name.Length > 0 ? sh.Name : "The sheet";

    void TellHandling(SheetDef sh) =>
        _c.Say(sh.Locked ? $"{Named(sh)} is locked · the Turn / resize tool ({_c.Settings.Keys.Label("gizmo")}) still moves it · its padlock in the Map page frees it"
            : $"Drag {Named(sh)} to move it (Alt: no snapping) · arrows nudge it (Ctrl: 0.01, Shift: 1 u) · {_c.Settings.Keys.Label("gizmo")}: its numbers · right-click it to lock it");

    bool _pickNext;

    public void PickTheNextToArrive() => _pickNext = true;

    SheetDef? PickedFree()
    {
        var sh = _c.S.View.Sheets.FirstOrDefault(s => s.Id == SelectedId);
        if (sh is { Locked: true }) _c.Say($"{Named(sh)} is locked · its padlock in the Map page frees it");
        return sh is { Locked: false } ? sh : null;
    }

    public const double LeastSide = 0.5;

    public void Turn(double deg) { if (PickedFree() is { } sh) Move(sh, sh.Pos, sh.RotDeg + deg); }

    public void Resize(double by)
    {
        if (PickedFree() is not { } sh) return;
        by = Math.Max(by, LeastSide / Math.Min(sh.Size.W, sh.Size.H));
        Move(sh, sh.Pos, sh.RotDeg, new Size2(sh.Size.W * by, sh.Size.H * by));
    }

    public bool Dragged { get; set; }
    ulong _cornersUntil;
    static float OutlinePixels => 2 * Ui.Scale;
    static float SnapPixels => 8 * Ui.Scale;
    const ulong CornersLinger = 900;
    const string LockedKey = "sheet-locked";
    const int LockedSize = 12;

    public float TablePerPixel()
    {
        var cam = _c.Rig.Cam;
        float high = Math.Max(1, cam.GetViewport().GetVisibleRect().Size.Y);
        if (cam.Projection == Camera3D.ProjectionType.Orthogonal) return cam.Size / high;
        float depth = Math.Max(cam.Near, (_c.Rig.Target - WorldShift.ToTable(cam.GlobalPosition)).Dot(-cam.GlobalBasis.Z));
        return 2 * depth * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) / high;
    }

    void DrawPicked()
    {
        if (Selected is not { } picked) { _c.Labels.Remove(LockedKey); return; }
        picked.DrawOutline(OutlinePixels * TablePerPixel(), Dragged || Time.GetTicksMsec() < _cornersUntil);
        if (!picked.Def.Locked) { _c.Labels.Remove(LockedKey); return; }
        var corner = picked.ToGlobal(new Vector3(-(float)picked.Def.Size.W / 2, 0, -(float)picked.Def.Size.H / 2));
        _c.Labels.Set(LockedKey, corner, "Locked", SelectionAura.Picked, LockedSize, plate: true);
    }

    public void Move(SheetDef sh, Vec2 pos, double rotDeg, Size2? size = null)
    {
        _cornersUntil = Time.GetTicksMsec() + CornersLinger;
        var to = new MoveSheet { Id = sh.Id, Pos = pos, RotDeg = rotDeg, Z = sh.Z, Size = size };
        _c.S.Do(MapTurn.Moved(sh, to, _c.S.View.Layer(Layers.Umpire), Layers.Umpire, _c.Settings.SheetCarries));
    }

    public List<SheetNode> AllAt(Vec2 g) => _sheets.Values.Where(s => s.Drawn && s.ContainsWorld(Coords.ToWorld(g))).OrderByDescending(s => s.Place).ToList();

    public SheetNode? TopAt(Vec2 g) => AllAt(g).FirstOrDefault();

    public string Stats()
    {
        var pics = _sheets.Values.Select(s => s.Picture).Where(p => p != null).Select(p => p!).ToList();
        var levels = string.Join(" ", pics.GroupBy(p => p.Level).OrderBy(g => g.Key).Select(g => $"L{g.Key}:{g.Count()}"));
        return $"sheets={_sheets.Count} {levels} seen={_sheets.Values.Count(s => s.Sought != null)} mb={pics.Sum(p => p.Bytes) >> 20} compose={SheetPicture.ComposeMs / Math.Max(1, SheetPicture.Composed):0}ms×{SheetPicture.Composed} reuse={SheetPicture.ReuseMs / Math.Max(1, SheetPicture.Reused):0}ms×{SheetPicture.Reused} queued={_toBuild.Count}";
    }

    internal const int MostLight = 64;
    const int MostFetching = 16, MostAsked = 64, Blank = 0, SeenSoft = 1, GivesUp = 2, SeenSharp = 3, Unseen = 4;
    const ulong PlanEveryMsec = 100;
    readonly List<Camera3D> _lent = new();
    readonly List<SheetSight> _sights = new();
    readonly List<SheetSight.Stamp> _plannedFor = new(), _seenNow = new();
    readonly List<SheetNode> _behind = new();
    ulong _plannedAt;
    long _budget = long.MaxValue;
    bool _viewMoved;

    public void Lend(Camera3D camera)
    {
        if (!_lent.Contains(camera)) _lent.Add(camera);
        _planDue = true;
    }

    public void Unlend(Camera3D camera)
    {
        if (_lent.Remove(camera)) _planDue = true;
    }

    public bool Settled => !_planDue && !_viewMoved && _sheets.Values.All(n => n.Sharp);

    IEnumerable<Camera3D> Cameras()
    {
        _lent.RemoveAll(camera => !GodotObject.IsInstanceValid(camera));
        if (_c.Rig?.Cam is { } live && GodotObject.IsInstanceValid(live) && live.IsInsideTree()) yield return live;
        foreach (var camera in _lent)
            if (camera.IsInsideTree()) yield return camera;
    }

    bool Moved()
    {
        _seenNow.Clear();
        foreach (var camera in Cameras()) _seenNow.Add(SheetSight.StampOf(camera));
        return !_seenNow.SequenceEqual(_plannedFor);
    }

    public void PlanLevels()
    {
        _planDue = _viewMoved = false;
        _plannedAt = Time.GetTicksMsec();
        _sights.Clear();
        _plannedFor.Clear();
        foreach (var camera in Cameras())
        {
            _sights.Add(new SheetSight(camera));
            _plannedFor.Add(SheetSight.StampOf(camera));
        }
        _budget = (long)(_c.Settings is { MapPictureMemory: > 0 } cfg ? cfg.MapPictureMemory : VideoMemory.SuggestedPictureMegabytes()) << 20;
        var nodes = _sheets.Values.Where(n => n.Picture != null).ToList();
        if (nodes.Count == 0) return;
        var centre = _c.Rig?.Target ?? Vector3.Zero;
        var levels = SheetPlan.Levels(nodes.ConvertAll(n => n.Asks(_sights, centre)), _budget);
        for (int i = 0; i < levels.Length; i++) nodes[i].Picture!.Want(levels[i], nodes[i].Sought);
    }

    static int Turn(SheetNode n) => n.Picture!.Level < 0 ? Blank : n.Picture.Shrinks ? GivesUp : n.Sought == null ? Unseen : n.Sharp ? SeenSharp : SeenSoft;

    static int ByTurn(SheetNode a, SheetNode b)
    {
        int first = Turn(a).CompareTo(Turn(b));
        if (first != 0) return first;
        int seen = (a.Sought == null).CompareTo(b.Sought == null);
        return seen != 0 ? seen : a.Far.CompareTo(b.Far);
    }

    void Begin()
    {
        int light = 0, big = 0, building = 0;
        long held = 0;
        bool lacking = false;
        _behind.Clear();
        foreach (var n in _sheets.Values)
        {
            if (n.Picture is not { } picture) continue;
            held += picture.Holds;
            lacking |= n.Sought != null && !n.Sharp;
            if (picture.Building) building++;
            if (picture.Light) light++;
            else if (picture.Busy) big++;
            else if (picture.Behind) _behind.Add(n);
        }
        if (_behind.Count == 0 || light >= MostLight && big >= MostFetching) return;
        _behind.Sort(ByTurn);
        int asked = SheetPicture.Asked;
        foreach (var n in _behind)
        {
            if (light >= MostLight && big >= MostFetching || SheetPicture.Asked - asked > MostAsked) break;
            var picture = n.Picture!;
            bool small = picture.NextLight, built = !small && picture.NextBuilt;
            if (lacking && built && Turn(n) > SeenSoft) continue;
            if (small ? light >= MostLight : big >= MostFetching || built && building >= SheetPicture.MostBuilding) continue;
            long more = picture.Growth;
            if (more > 0 && held + more > _budget && Turn(n) != SeenSoft) break;
            held += more;
            if (small) light++;
            else big++;
            if (built) building++;
            picture.Begin();
        }
    }

    const double BuildMillisPerFrame = 6, LandMillisPerFrame = 4;

    bool _packed = true;

    public void Tick()
    {
        DrawPicked();
        SheetPicture.Land(LandMillisPerFrame);
        if (_packed != SheetPicture.Packs) { _packed = SheetPicture.Packs; _planDue = true; }
        _viewMoved = Moved();
        if (_planDue || _viewMoved && Time.GetTicksMsec() - _plannedAt >= PlanEveryMsec) PlanLevels();
        Begin();
        if (_toBuild.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            var id = _toBuild.Dequeue();
            var where = _queued.GetValueOrDefault(id);
            _queued.Remove(id);
            if (_sheets.TryGetValue(id, out var n)) n.Reground(where);
        } while (_toBuild.Count > 0 && clock.Elapsed.TotalMilliseconds < BuildMillisPerFrame);
    }

    const ulong LabelAfterMsec = 1500;
    readonly Dictionary<string, ulong> _loadingSince = new();

    void Unlabel(string id)
    {
        if (_loadingSince.Remove(id)) _c.Labels.Remove("sheet:" + id);
    }

    public void TickLoadingLabels()
    {
        ulong now = Time.GetTicksMsec();
        foreach (var (id, sn) in _sheets)
        {
            if (!sn.AwaitsFiles)
            {
                Unlabel(id);
                continue;
            }
            if (!_loadingSince.TryGetValue(id, out ulong since)) _loadingSince[id] = since = now;
            if (now - since < LabelAfterMsec) continue;
            var txt = _c.S.Assets.PendingFiles > 0 ? "Loading map… fetching from the host" : "Loading map…";
            _c.Labels.Set("sheet:" + id, sn.Position + Vector3.Up * 0.2f, txt, new Color(0.25f, 0.2f, 0.12f), 15);
        }
    }

    public Vec2 SnapTo(SheetNode moving, Vec2 p, bool free = false)
    {
        ShowSnap(null, null);
        if (free) return p;
        double reach = SnapPixels * TablePerPixel();
        double w = moving.Def.Size.W / 2, h = moving.Def.Size.H / 2;
        if (Math.Abs(Math.Round(moving.Def.RotDeg / 90) * 90 - moving.Def.RotDeg) > 0.5) return p;
        if (((int)Math.Round(moving.Def.RotDeg / 90)) % 2 != 0) (w, h) = (h, w);
        double bestX = reach, bestZ = reach;
        double sx = 0, sz = 0;
        double? seamX = null, seamZ = null;
        foreach (var o in _sheets.Values)
        {
            if (o == moving || !o.Visible) continue;
            double ow = o.Def.Size.W / 2, oh = o.Def.Size.H / 2;
            if (((int)Math.Round(o.Def.RotDeg / 90)) % 2 != 0) (ow, oh) = (oh, ow);
            foreach (var (mine, theirs) in new[] { (p.X - w, o.Def.Pos.X + ow), (p.X + w, o.Def.Pos.X - ow), (p.X - w, o.Def.Pos.X - ow), (p.X + w, o.Def.Pos.X + ow) })
                if (Math.Abs(mine - theirs) < bestX) (bestX, sx, seamX) = (Math.Abs(mine - theirs), theirs - mine, theirs);
            foreach (var (mine, theirs) in new[] { (p.Z - h, o.Def.Pos.Z + oh), (p.Z + h, o.Def.Pos.Z - oh), (p.Z - h, o.Def.Pos.Z - oh), (p.Z + h, o.Def.Pos.Z + oh) })
                if (Math.Abs(mine - theirs) < bestZ) (bestZ, sz, seamZ) = (Math.Abs(mine - theirs), theirs - mine, theirs);
        }
        var to = new Vec2(p.X + sx, p.Z + sz);
        ShowSnap(seamX is { } x ? (new Vec2(x, to.Z - h), new Vec2(x, to.Z + h)) : null, seamZ is { } z ? (new Vec2(to.X - w, z), new Vec2(to.X + w, z)) : null);
        return to;
    }

    public (Vec2 A, Vec2 B)? SnappedAcross { get; private set; }
    public (Vec2 A, Vec2 B)? SnappedUp { get; private set; }
    MeshInstance3D? _seams;
    const float SeamAbove = 0.06f;
    const int SeamPriority = 11;

    void ShowSnap((Vec2 A, Vec2 B)? across, (Vec2 A, Vec2 B)? up)
    {
        SnappedAcross = across;
        SnappedUp = up;
        if (across == null && up == null)
        {
            if (_seams != null) _seams.Visible = false;
            return;
        }
        if (_seams == null)
        {
            _seams = new MeshInstance3D { Layers = Table.LiveOnlyLayer };
            Root.AddChild(_seams);
        }
        var mat = new StandardMaterial3D
        {
            AlbedoColor = Colors.White, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, RenderPriority = SeamPriority,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var im = new ImmediateMesh();
        float half = OutlinePixels * TablePerPixel() / 2;
        im.SurfaceBegin(Mesh.PrimitiveType.Triangles, mat);
        foreach (var seam in new[] { across, up })
        {
            if (seam is not { } s) continue;
            Vector3 a = Coords.ToWorld(s.A, _c.SheetsTop + SeamAbove), b = Coords.ToWorld(s.B, _c.SheetsTop + SeamAbove);
            var side = (b - a).Normalized().Cross(Vector3.Up) * half;
            foreach (var v in new[] { a - side, a + side, b + side, a - side, b + side, b - side }) im.SurfaceAddVertex(v);
        }
        im.SurfaceEnd();
        _seams.Mesh = im;
        _seams.Visible = true;
    }

    const double FinestStep = 0.01, NudgeStep = 0.05, LongStep = 1;

    public Vec2 ScreenStep(Key arrow, double step)
    {
        var cam = _c.Rig.Cam.GlobalBasis;
        var way = arrow switch { Key.Left => -cam.X, Key.Right => cam.X, Key.Up => -cam.Z, _ => cam.Z };
        if (arrow is Key.Up or Key.Down && Mathf.Abs(way.Y) > 0.99f) way = arrow == Key.Up ? cam.Y : -cam.Y;
        var flat = Coords.FromWorld(way with { Y = 0 });
        return Math.Abs(flat.X) >= Math.Abs(flat.Z) ? new Vec2(Math.Sign(flat.X) * step, 0) : new Vec2(0, Math.Sign(flat.Z) * step);
    }

    public static double StepOf(InputEventKey k) => k.ShiftPressed ? LongStep : k.CtrlPressed ? FinestStep : NudgeStep;

    public void Nudge(InputEventKey k)
    {
        if (PickedFree() is { } sh) Move(sh, sh.Pos + ScreenStep(k.Keycode, StepOf(k)), sh.RotDeg);
    }

    public void SendDragged(SheetNode sn)
    {
        Dragged = false;
        ShowSnap(null, null);
        Move(sn.Def, Coords.FromWorld(sn.Position), sn.Def.RotDeg);
    }
}
