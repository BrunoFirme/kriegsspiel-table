using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;

namespace KTable.App;

sealed class BuildHand
{
    const double LiftM = 3, RoadReachM = 14, FrontGapM = 1.5, FollowRate = 26, DropSeconds = 0.12;
    const float LandedSeconds = 3, FlatKeptSeconds = 0.6f, PadM = 5;
    const int LeastPx = 96, MostPx = 1024;

    readonly TableContext _c;
    readonly ToolOverlay _overlay;
    readonly SheetLayer _sheets;
    readonly List<Landed> _landed = new();
    Held? _held;
    string? _fresh;
    int _manner;
    double _freshTurned;
    (string Sheet, BuiltSite Site)? _site;

    sealed class Held
    {
        public required SheetDef Sheet { get; init; }
        public required BuiltThing Made { get; init; }
        public BuiltThing? From { get; init; }
        public IReadOnlyList<int> FromParts { get; init; } = [];
        public Spot Pivot { get; init; }
        public Vec2 Offset { get; init; }
        public (Spot Centre, Spot Front, double Deep)? Lead { get; init; }
        public double Turned { get; set; }
        public Spot At { get; set; }
        public double Turn { get; set; }
        public bool OnRoad { get; set; }
        public Node3D? Shown { get; set; }
        public bool Model { get; set; }
        public List<Vector2> Hidden { get; set; } = [];
        public bool Placed { get; set; }
        public bool InPlace { get; init; }
    }

    sealed class Landed
    {
        public required Node3D Node { get; init; }
        public required List<Vector2> Hidden { get; init; }
        public required double Until { get; init; }
        public int NeedsStart { get; set; } = int.MaxValue;
        public bool Model { get; init; }
    }

    public BuildHand(TableContext c, ToolOverlay overlay, SheetLayer sheets)
    {
        _c = c;
        _overlay = overlay;
        _sheets = sheets;
        sheets.Built += () =>
        {
            _site = null;
            foreach (var landed in _landed.Where(l => l.Model && l.NeedsStart == int.MaxValue)) landed.NeedsStart = (Raised?.Starts ?? 0) + 1;
        };
    }

    public event Action? Changed;

    TableRaised? _raised;

    public TableRaised? Raised
    {
        get => _raised;
        set
        {
            _raised = value;
            if (value != null) value.Relaid += starts => Settle(l => l.NeedsStart <= starts);
        }
    }

    public bool Holding => _held != null || _fresh != null;

    public bool Fresh => _fresh != null;

    public bool Lifted => _held?.From != null;

    public bool InPlace => _held?.InPlace == true;

    public void Unplace()
    {
        if (_held != null) _held.Placed = false;
    }

    public string? FreshId => _fresh;

    public bool OnRoad => _held?.OnRoad == true;

    public SheetDef? Sheet => _held?.Sheet;

    public BuiltThing? Was => _held?.From == null ? null : _held.Made;

    public int Landing => _landed.Count;

    public Node3D? Shown => _held?.Shown;

    public static bool Carries(string id, bool fromCorner) =>
        Catalogue.Find(id) is { } entry && entry.Shape == null && id != BuildTool.BridgeTowerId && !(fromCorner && entry.Block);

    static Spot On(SheetDef sheet, Vec2 world) => Spot.Of(BuiltGeometry.ToSheet(sheet, world));

    static Vec2 Off(SheetDef sheet, Spot p) => BuiltGeometry.ToWorld(sheet, p.Stored);

    BuiltSite SiteOf(SheetDef sheet)
    {
        if (_site is { } kept && kept.Sheet == sheet.Id) return kept.Site;
        var site = BuildTool.Site(_c.S, sheet);
        _site = (sheet.Id, site);
        return site;
    }

    public void Take(string id, int manner)
    {
        Empty();
        (_fresh, _manner, _freshTurned) = (id, manner, 0);
        Changed?.Invoke();
    }

    public void Again(string id, int manner, double turned)
    {
        Empty();
        (_fresh, _manner, _freshTurned) = (id, manner, turned);
        Changed?.Invoke();
    }

    public double Turned => _held?.Turned ?? _freshTurned;

    void Make(SheetDef sheet, Vec2 g)
    {
        var site = BuildTool.Site(_c.S, sheet, null, _manner);
        var parts = Traces.Thing(site, _fresh!, On(sheet, g), new Spot(1, 0), 0);
        var made = BuildTool.Heathen(new BuiltThing { Sheet = sheet.Id, Kind = BuiltKinds.Building, Parts = parts, Settings = { [Manners.Setting] = site.Manner } }, BuildTool.Ancient(_c.S));
        if (made.Parts.Count == 0) return;
        foreach (var part in made.Parts) part.KeepLook();
        var pivot = PivotOf(made.Parts);
        _held = new Held { Sheet = sheet, Made = made, Pivot = pivot, Lead = LeadOf(made.Parts), Turned = _freshTurned, At = pivot };
        Show(_held);
    }

    static Spot PivotOf(IEnumerable<BuiltPart> parts)
    {
        var at = parts.SelectMany(p => p.At).ToList();
        double x = Enumerable.Range(0, at.Count / 2).Average(i => (double)at[2 * i]), y = Enumerable.Range(0, at.Count / 2).Average(i => (double)at[2 * i + 1]);
        return new Spot(x / BuiltGeometry.PerUnit, y / BuiltGeometry.PerUnit);
    }

    static (Spot Centre, Spot Front, double Deep)? LeadOf(IEnumerable<BuiltPart> parts)
    {
        if (parts.FirstOrDefault(BuiltThings.Stretches) is not { } block) return null;
        var p = BuiltGeometry.Points(block.At).Select(Spot.Of).ToList();
        var centre = new Spot(p.Average(q => q.X), p.Average(q => q.Y));
        var front = (p[0] + p[1]) * 0.5 - centre;
        return front.Length < 1e-12 ? null : (centre, front.Unit, (p[2] - p[1]).Length);
    }

    public static bool Liftable(BuiltThing thing, IReadOnlyList<int> parts)
    {
        if (parts.Count == 0) return thing.Kind == BuiltKinds.Building && thing.Outline.Count >= 4 && thing.Parts.Count > 0;
        var held = parts.Where(i => i >= 0 && i < thing.Parts.Count).Select(i => thing.Parts[i]).ToList();
        bool fixedPart = held.Any(p => Traces.IsBlock(p) || p.Class == "gatehouse" || BuiltSite.IsRoad(p) || BuiltSite.IsWater(p));
        return held.Count == parts.Count && held.Any(p => p.Kind is PartKinds.Block or PartKinds.Sign) && !fixedPart;
    }

    public bool Lift(BuiltThing thing, IReadOnlyList<int> parts, SheetDef sheet, Vec2 from, bool inPlace = false)
    {
        if (!Liftable(thing, parts)) return false;
        Empty();
        var made = thing.Clone();
        if (parts.Count > 0) made.Parts = parts.Select(i => thing.Parts[i].Clone()).ToList();
        bool whole = parts.Count == 0;
        var pivot = whole ? Spot.Of(new SheetPoint(thing.Outline[0], thing.Outline[1])) : PivotOf(made.Parts);
        var held = new Held
        {
            Sheet = sheet, Made = made, From = thing, FromParts = parts.ToList(), Pivot = pivot, Offset = Off(sheet, pivot) - from, Lead = LeadOf(made.Parts), At = pivot, InPlace = inPlace,
            Placed = inPlace,
        };
        _held = held;
        Show(held);
        if (!inPlace) _c.Sound.Raise(Coords.ToWorld(Off(sheet, pivot), _c.SheetsTop));
        Changed?.Invoke();
        return true;
    }

    static double Facing(Spot toRoad, Spot front) => Math.Atan2(toRoad.Y, toRoad.X) - Math.Atan2(front.Y, front.X);

    static (Spot At, double Half)? Road(BuiltSite site, Spot centre, double deep)
    {
        (Spot At, double Reach, double Half)? best = null;
        foreach (var (a, b, cls) in site.RoadLegs)
        {
            var ab = b - a;
            var at = a + ab * Math.Clamp((centre - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-18), 0, 1);
            double reach = (at - centre).Length;
            if (best is not { } had || reach < had.Reach) best = (at, reach, site.M(Grades.HalfM(cls)));
        }
        return best is var (on, far, half) && far > 1e-9 && far < half + deep / 2 + site.M(RoadReachM) ? (on, half) : null;
    }

    public void Follow(Vec2 g, bool free)
    {
        if (_fresh != null && ReliefTool.Target(_c.S, _sheets, g) is { } under && BuiltGeometry.Fits(under) && _held?.Sheet.Id != under.Id)
        {
            Unshow();
            _held = null;
            Make(under, g);
        }
        if (_held is not { InPlace: false } h) return;
        var want = On(h.Sheet, g + h.Offset);
        double turn = h.Turned;
        bool onRoad = false;
        if (!free && h.Lead is var (centre0, front0, deep))
        {
            var site = SiteOf(h.Sheet);
            var centre = want + (centre0 - h.Pivot).Turned(h.Turn);
            if (Road(site, centre, deep) is var (at, half))
            {
                var toRoad = (at - centre).Unit;
                turn = Facing(toRoad, front0) + h.Turned;
                want = at - toRoad * (half + site.M(FrontGapM) + deep / 2) - (centre0 - h.Pivot).Turned(turn);
                onRoad = true;
            }
        }
        (h.At, h.Turn, h.OnRoad, h.Placed) = (want, turn, onRoad, true);
    }

    public bool Turn(double degrees)
    {
        if (!Holding) return false;
        if (_held is { } h)
        {
            h.Turned += degrees * Math.PI / 180;
            h.Turn += degrees * Math.PI / 180;
        }
        else _freshTurned += degrees * Math.PI / 180;
        return true;
    }

    public BuiltThing? Posed()
    {
        if (_held is not { } h) return null;
        var by = (h.At - h.Pivot).Stored;
        if (h.From is { } from && h.FromParts.Count == 0) return BuiltGeometry.Moved(BuiltThings.Turned(from, h.Turn), by.X, by.Y);
        var (thing, parts) = h.From is { } lifted ? (lifted, h.FromParts) : (h.Made, Enumerable.Range(0, h.Made.Parts.Count).ToList());
        return BuiltThings.WithPartsMoved(BuiltThings.WithPartsTurned(thing, parts, h.Turn), parts, by.X, by.Y);
    }

    public IEnumerable<BuiltPart> Standing()
    {
        if (_held is not { Placed: true } h) return [];
        var by = (h.At - h.Pivot).Stored;
        if (h.From != null && h.FromParts.Count == 0) return BuiltGeometry.Moved(BuiltThings.Turned(h.Made, h.Turn), by.X, by.Y).Parts;
        var all = Enumerable.Range(0, h.Made.Parts.Count).ToList();
        return BuiltThings.WithPartsMoved(BuiltThings.WithPartsTurned(h.Made, all, h.Turn), all, by.X, by.Y).Parts;
    }

    public bool Moved => _held is { } h && ((h.At - h.Pivot).Length > 1e-9 || Math.Abs(Math.IEEERemainder(h.Turn, Math.Tau)) > 1e-9);

    public IReadOnlyList<int> LiftedParts => _held?.FromParts ?? [];

    public void SetDown()
    {
        if (_held is not { } h) return;
        _held = null;
        _fresh = null;
        if (h.Shown is { } node)
        {
            var (at, yaw) = Rest(h, 0);
            node.Rotation = new Vector3(0, yaw, 0);
            node.Position = node.Position with { X = at.X, Z = at.Z };
            node.CreateTween().TweenProperty(node, "position:y", at.Y, DropSeconds);
            double now = Time.GetTicksMsec() / 1000.0;
            _landed.Add(new Landed { Node = node, Hidden = h.Hidden, Until = now + (h.Model ? LandedSeconds : FlatKeptSeconds), Model = h.Model });
            if (!h.InPlace) _c.Sound.SetDown(at);
        }
        Changed?.Invoke();
    }

    public void Empty()
    {
        bool was = Holding;
        Unshow();
        _held = null;
        _fresh = null;
        Hide();
        if (was) Changed?.Invoke();
    }

    void Unshow()
    {
        if (_held?.Shown is { } node && GodotObject.IsInstanceValid(node)) node.QueueFree();
        if (_held != null) _held.Shown = null;
    }

    void Hide() => Raised?.Hide((_held?.Hidden ?? []).Concat(_landed.SelectMany(l => l.Hidden)).Distinct().ToList());

    void Settle(Func<Landed, bool> done)
    {
        int gone = 0;
        for (int i = _landed.Count - 1; i >= 0; i--)
        {
            if (!done(_landed[i])) continue;
            if (GodotObject.IsInstanceValid(_landed[i].Node)) _landed[i].Node.QueueFree();
            _landed.RemoveAt(i);
            gone++;
        }
        if (gone > 0) Hide();
    }

    void Show(Held h)
    {
        var pivot = Off(h.Sheet, h.Pivot);
        var alone = Raised?.Alone(h.Made, h.Sheet, pivot);
        if (alone is var (model, shifts) && model.GetChildCount() > 0)
        {
            (h.Shown, h.Model) = (model, true);
            if (h.From != null) h.Hidden = shifts;
        }
        else
        {
            alone?.Node.Free();
            h.Shown = Flat(h, pivot);
        }
        if (h.Shown == null) return;
        _c.Scene.AddChild(h.Shown);
        var (at, yaw) = Rest(h, Lifting(h));
        h.Shown.Position = at;
        h.Shown.Rotation = new Vector3(0, yaw, 0);
        Hide();
    }

    float Lifting(Held h) => h.Model && !h.InPlace ? (float)(LiftM * (_c.S.View.BuiltPerMetre ?? 0)) : 0;

    (Vector3 At, float Yaw) Rest(Held h, float lift)
    {
        Vec2 made = Off(h.Sheet, h.Pivot), now = Off(h.Sheet, h.At);
        Vector3 Way(Spot d) => Coords.ToWorld(Off(h.Sheet, h.Pivot + d)) - Coords.ToWorld(made);
        Vector3 from = Way(new Spot(1, 0)), to = Way(Spot.Toward(h.Turn));
        float yaw = Mathf.Atan2(from.Z * to.X - from.X * to.Z, from.X * to.X + from.Z * to.Z);
        float ground = (float)_c.S.Ground.DrawnAt(now), height = h.Model ? ground - (float)_c.S.Ground.DrawnAt(made) + lift : _c.SheetsTop + ground + _overlay.Lift;
        return (Coords.ToWorld(now, height), yaw);
    }

    public void Tick(double delta)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        Settle(l => now >= l.Until);
        if (_held is not { Shown: { } node } h || !GodotObject.IsInstanceValid(node)) return;
        node.Visible = h.Placed;
        var (at, yaw) = Rest(h, Lifting(h));
        float k = 1 - Mathf.Exp(-(float)(FollowRate * delta));
        node.Position = node.Position.Lerp(at, k);
        node.Rotation = new Vector3(0, Mathf.LerpAngle(node.Rotation.Y, yaw, k), 0);
    }

    Node3D? Flat(Held h, Vec2 pivot)
    {
        double wide = Ground.FullWidth(h.Sheet), high = BuiltGeometry.FullHeight(h.Sheet);
        float upm = (float)(_c.S.View.BuiltPerMetre ?? 0);
        var shapes = BuiltPainter.ShapesOf(h.Made, wide, high, upm).OrderBy(s => s.Rank).ToList();
        if (shapes.Count == 0 || upm <= 0) return null;
        var box = shapes[0].Box;
        foreach (var shape in shapes) box = box.Merge(shape.Box);
        float side = Mathf.Max(box.Size.X * (float)wide, box.Size.Y * (float)high) + 2 * PadM * upm;
        var middle = box.GetCenter();
        box = new Rect2(middle.X - side / (float)wide / 2, middle.Y - side / (float)high / 2, side / (float)wide, side / (float)high);
        int px = Mathf.Clamp((int)(side * _c.Rig.PixelsPerUnit()), LeastPx, MostPx);
        var picture = new SubViewport { Size = new Vector2I(px, px), TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        picture.AddChild(new BuiltLayer(shapes, box, px, px / side, 1, MapStyles.Index(_c.S.View.Lighting.MapStyle)));
        var origin = Coords.ToWorld(pivot);
        Vector3 Corner(float u, float v) => Coords.ToWorld(Ground.FromUv(h.Sheet, box.Position.X + box.Size.X * u, box.Position.Y + box.Size.Y * v)) - origin;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 1) };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new ArrayMesh();
        mesh.AddSurface(Mesh.PrimitiveType.Triangles, arrays);
        var material = new StandardMaterial3D
        {
            AlbedoTexture = picture.GetTexture(), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true, RenderPriority = 1,
        };
        var node = new Node3D { Name = "Held" };
        node.AddChild(picture);
        node.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return node;
    }
}
