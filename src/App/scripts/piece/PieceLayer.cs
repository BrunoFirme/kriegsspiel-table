using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;

namespace KTable.App;

sealed class PieceLayer
{
    readonly TableContext _c;
    readonly IReadOnlySet<string> _picked;
    readonly Dictionary<(string layer, string id), PieceNode> _pieces = new();
    public Node3D Root = null!;
    public PieceGrid Grid { get; } = new();
    public Lettering Lettering { get; }

    public PieceLayer(TableContext c, IReadOnlySet<string> picked)
    {
        _c = c;
        _picked = picked;
        Lettering = new Lettering(c, Grid);
    }

    public event Action? Resynced;

    public Dictionary<(string layer, string id), PieceNode>.ValueCollection Nodes => _pieces.Values;
    public Dictionary<(string layer, string id), PieceNode>.KeyCollection Keys => _pieces.Keys;
    public int Count => _pieces.Count;

    public PieceNode? NodeOf(string layer, string id) => _pieces.GetValueOrDefault((layer, id));
    public bool TryGet(string layer, string id, out PieceNode node) => _pieces.TryGetValue((layer, id), out node!);

    public void Clear()
    {
        foreach (var n in _pieces.Values) n.QueueFree();
        _pieces.Clear();
        Grid.Clear();
        Lettering.Forget();
    }

    public void SyncLayer(string layer)
    {
        var shown = _c.LayerShown(layer);
        var list = shown && _c.S.View.Layers.TryGetValue(layer, out var l) ? l : new List<PieceInstance>();
        var ids = new HashSet<string>(list.Select(p => p.Id));
        foreach (var key in _pieces.Keys.Where(k => k.layer == layer && !ids.Contains(k.id)).ToList())
        {
            Free(_pieces[key]);
            _pieces.Remove(key);
        }
        foreach (var p in list) SyncPiece(layer, p);
        Resynced?.Invoke();
    }

    public void SyncPieces(string layer, HashSet<string>? ids)
    {
        if (ids == null || !_c.LayerShown(layer)) { SyncLayer(layer); return; }
        if (ids.Count == 1 && _c.S.View.Find(layer, ids.First()) is { } only)
        {
            SyncPiece(layer, only);
            Resynced?.Invoke();
            return;
        }
        var list = _c.S.View.Layers.TryGetValue(layer, out var l) ? l : new List<PieceInstance>();
        var found = new HashSet<string>();
        foreach (var p in list)
            if (ids.Contains(p.Id) && found.Add(p.Id)) SyncPiece(layer, p);
        foreach (var id in ids)
            if (!found.Contains(id) && _pieces.Remove((layer, id), out var gone)) Free(gone);
        Resynced?.Invoke();
    }

    void SyncPiece(string layer, PieceInstance p)
    {
        const bool ghost = false;
        var s = _c.S;
        if (s.Def(p.Def) == null)
        {
            if (_pieces.TryGetValue((layer, p.Id), out var unknown)) { Free(unknown); _pieces.Remove((layer, p.Id)); }
            return;
        }
        float? grownFrom = null;
        if (_pieces.TryGetValue((layer, p.Id), out var n))
        {
            bool stretched = n.Stretch.Built.Wide != p.WideBy || n.Stretch.Built.Deep != p.DeepBy || n.Stretch.Built.Tall != p.TallBy;
            if (n.Ghost != ghost || Math.Abs(n.Stretch.Built.Scale - p.Scale) > 1e-6 || stretched)
            {
                if (n.Ghost == ghost && !stretched && p.Scale > 0) grownFrom = (float)(n.Stretch.Built.Scale / p.Scale);
                Free(n);
                _pieces.Remove((layer, p.Id));
            }
            else
            {
                n.Refresh(p);
                Grid.Index(n);
                if (p.Flies) LandingMark.Under(n);
                return;
            }
        }
        Add(layer, p, ghost, lettered: false);
        if (grownFrom is { } from && NodeOf(layer, p.Id) is { } made) Grow(made, from);
    }

    const double GrowSeconds = 0.6;

    static void Grow(PieceNode n, float from)
    {
        n.Scale = Vector3.One * from;
        n.Growing = true;
        var grow = n.CreateTween();
        grow.TweenProperty(n, Node3D.PropertyName.Scale.ToString(), Vector3.One, GrowSeconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (n.Mark.Drawn) grow.Parallel().TweenMethod(Callable.From<float>(_ => n.Mark.Follows()), 0f, 1f, GrowSeconds);
        grow.Chain().TweenCallback(Callable.From(() => n.Growing = false));
    }

    void Free(PieceNode n)
    {
        Grid.Forget(n);
        n.QueueFree();
    }

    void Add(string layer, PieceInstance p, bool ghost, bool lettered)
    {
        var node = PieceNode.Create(_c.S, layer, p, ghost, Colors.White, lettered);
        node.Seating = Seat;
        node.Sounds = _c.Sound;
        if (_c.S.Ground.Any || node.FollowsGround) node.Resettle();
        Root.AddChild(node);
        if (p.Flies && !ghost) LandingMark.Under(node);
        _pieces[(layer, p.Id)] = node;
        Grid.Index(node);
        if (_picked.Contains(p.Id) && _c.LayerInteractive(layer)) node.SetSelected(true);
    }

    public void SyncAllLayers()
    {
        foreach (var layer in _c.S.View.Layers.Keys.ToList()) SyncLayer(layer);
        foreach (var key in _pieces.Keys.Where(k => !_c.S.View.Layers.ContainsKey(k.layer)).ToList()) { Free(_pieces[key]); _pieces.Remove(key); }
    }

    public void RebuildPiecesOf(string defId) => Rebuild(n => n.Piece.Def == defId || n.Def is { } d && PartRules.Holds(d, defId, _c.S.Def));

    public void RebuildAll() => Rebuild(_ => true);

    void Rebuild(Func<PieceNode, bool> which)
    {
        foreach (var key in _pieces.Keys.Where(k => which(_pieces[k])).ToList())
        {
            var old = _pieces[key];
            var p = _c.S.View.Find(key.layer, key.id);
            Free(old);
            _pieces.Remove(key);
            if (p != null) Add(key.layer, p, old.Ghost, old.Lettered);
        }
        Resynced?.Invoke();
    }

    public void Resettle(Rect2? where)
    {
        foreach (var n in _pieces.Values.OrderBy(n => n.Piece.Y).ThenBy(n => n.Piece.Stack).ToList())
            if (where == null || where.Value.Grow(n.Footprint.Length()).HasPoint(new Vector2(n.Position.X, n.Position.Z))) n.Resettle();
    }

    const float Gap = 0.03f, SupportAbove = 0.12f, SupportBelowPerSize = 0.35f;

    KTable.Client.Hand.Footing<PieceNode>? _footing;

    KTable.Client.Hand.Footing<PieceNode> Footing => _footing ??= new(Grid.Around, n => n.Placed, () => _c.S.Ground);

    Resting? Seat(PieceNode n, Vec2 pos, double rotDeg, double y, int stack)
    {
        if (n.Leans(rotDeg) is { Stands: true }) return null;
        var ground = _c.S.Ground;
        bool lies = n.LiesDown && stack == 0;
        if ((!ground.Any && !lies && y <= 0) || n.IsDie || n.IsEffect || n.Ghost) return null;
        float gap = n.LifeSize ? Gap * (float)n.Piece.Scale : Gap;
        if (y > 0)
        {
            if (n.Piece.Locked) return null;
            var middle = new[] { Coords.ToWorld(pos) };
            if (HeldUp(n, pos, middle, y, out var rest)) return rest;
            var footing = KTable.Client.Hand.Footing<PieceNode>.Middle(n, pos, rotDeg).Select(q => Coords.ToWorld(q)).ToList();
            if (HeldUp(n, pos, footing, y, out rest)) return rest;
            if (Footing.OnPieces(n, pos, rotDeg, y)) return null;
            if (OverOneInMotion(n, pos, middle) || OverOneInMotion(n, pos, footing)) return null;
            if ((Beneath(n, pos, middle, y, stack) ?? Beneath(n, pos, footing, y, stack)) is { } below)
                return below.HasFloors ? null : new Resting(below.TopAt(Coords.ToWorld(pos)) + gap, below.Up);
        }
        if (lies) return new Resting((float)ground.DrawnAt(n.MiddleAt(pos, rotDeg)) + GroundFit.Clearance, Vector3.Up, OnGround: true);
        if (stack == 0 && n.Def is { Below: > 0 }) return new Resting(Highest(ground, n.MiddleAt(pos, rotDeg), rotDeg, n.Footprint * (n.HasFloors ? 1 : BuildingCore)), Vector3.Up);
        var seat = ground.SeatOn(n.MiddleAt(pos, rotDeg), rotDeg, n.Footprint.X, n.Footprint.Y);
        var up = new Vector3((float)seat.UpX, (float)seat.UpY, (float)-seat.UpZ);
        return new Resting((float)seat.Y + gap + n.StackRise(stack), up);
    }

    bool HeldUp(PieceNode n, Vec2 pos, IReadOnlyList<Vector3> at, double y, out Resting? rest)
    {
        var (under, top) = Under(n, pos, at, y);
        rest = under is { Tilted: true } ? new Resting(top, under.Up) : null;
        return under != null;
    }

    bool OverOneInMotion(PieceNode n, Vec2 pos, IReadOnlyList<Vector3> at)
    {
        foreach (var o in Grid.Near(pos))
            if (o != n && o.Placed && o.Layer == n.Layer && !o.IsDie && !o.IsEffect && !o.Piece.PassesThrough && Highest(o, at) != null) return true;
        return false;
    }

    static float? Highest(PieceNode o, IReadOnlyList<Vector3> at)
    {
        float? top = null;
        foreach (var p in at)
            if (o.SurfaceAt(p) is { } t && (top == null || t > top)) top = t;
        return top;
    }

    PieceNode? Beneath(PieceNode n, Vec2 pos, IReadOnlyList<Vector3> at, double y, int stack)
    {
        PieceNode? best = null;
        float top = float.MinValue;
        foreach (var o in Grid.Near(pos))
        {
            if (o == n || o.Layer != n.Layer || o.IsDie || o.IsEffect || o.Piece.PassesThrough) continue;
            bool lower = o.Piece.Y < y || o.Piece.Y == y && o.Piece.Stack < stack;
            if (!lower || Highest(o, at) is not { } t || t <= top) continue;
            top = t;
            best = o;
        }
        return best;
    }

    const int LevelSamples = 9;
    const float BuildingCore = 0.5f;

    static float Highest(KTable.Core.Model.Ground ground, Vec2 middle, double rotDeg, Vector2 footprint)
    {
        double c = Math.Cos(Mathf.DegToRad((float)rotDeg)), s = Math.Sin(Mathf.DegToRad((float)rotDeg));
        double top = double.MinValue;
        for (int i = 0; i < LevelSamples; i++)
            for (int j = 0; j < LevelSamples; j++)
            {
                double dx = (i / (LevelSamples - 1.0) - 0.5) * footprint.X, dz = (j / (LevelSamples - 1.0) - 0.5) * footprint.Y;
                top = Math.Max(top, ground.DrawnAt(new Vec2(middle.X + dx * c - dz * s, middle.Z + dx * s + dz * c)));
            }
        return (float)top;
    }

    (PieceNode? Piece, float Top) Under(PieceNode n, Vec2 pos, IReadOnlyList<Vector3> at, double y)
    {
        float want = (float)y + Gap, reach = Mathf.Max(n.Footprint.X, n.Footprint.Y) * SupportBelowPerSize + SupportAbove;
        PieceNode? under = null;
        float top = float.MinValue;
        foreach (var o in Grid.Near(pos))
        {
            if (o == n || o.Layer != n.Layer || o.IsDie || o.IsEffect || o.Piece.PassesThrough || o.Placed || (n.FollowsGround && o.FollowsGround)) continue;
            if (Highest(o, at) is not { } t || t > want + SupportAbove || t < want - reach || t <= top) continue;
            top = t;
            under = o;
        }
        return (under, top);
    }

    public void RefreshFaceText() { foreach (var n in _pieces.Values) { n.Refresh(n.Piece); n.SyncWidgets(force: true); } }

    public void ShadeEffects() { foreach (var n in _pieces.Values) if (n.CarriesEffect) n.ShadeEffect(); }

    public void SteerEffects() { foreach (var n in _pieces.Values) if (n.CarriesEffect) n.SteerEffect(); }

    public PieceNode? Pick(Vec2 p, bool interactiveOnly = true, Vector2? screen = null)
    {
        if (screen is { } sc) return PickAlong(_c.Rig.Cam.ProjectRayOrigin(sc), _c.Rig.Cam.ProjectRayNormal(sc), p, interactiveOnly);
        PieceNode? best = null;
        foreach (var n in Grid.Near(p))
        {
            if (interactiveOnly && !_c.LayerInteractive(n.Layer)) continue;
            if (!n.Contains(p)) continue;
            if (interactiveOnly && n.Piece.NotInteractable && n.WidgetAt(p) == null) continue;
            if (best != null && n.IsEffect && !best.IsEffect) continue;
            if (best == null || (best.IsEffect && !n.IsEffect) || n.Position.Y > best.Position.Y || (Mathf.IsEqualApprox(n.Position.Y, best.Position.Y) && n.GetIndex() > best.GetIndex())) best = n;
        }
        return best;
    }

    public Vec2? Pointed(Vector2 screen)
    {
        if (_c.Ground(screen) is { } ground) return ground;
        Vector3 ro = _c.Rig.Cam.ProjectRayOrigin(screen), rd = _c.Rig.Cam.ProjectRayNormal(screen);
        return PickAlong(ro, rd, Coords.FromWorld(ro + rd * _c.Rig.Cam.Far), false)?.Piece.Pos;
    }

    PieceNode? PickAlong(Vector3 ro, Vector3 rd, Vec2 ground, bool interactiveOnly)
    {
        PieceNode? best = null;
        float bestT = float.MaxValue;
        foreach (var n in Grid.Along(Coords.FromWorld(ro), ground))
        {
            if (interactiveOnly && !_c.LayerInteractive(n.Layer)) continue;
            float? widget = n.WidgetAlong(ro, rd)?.t;
            if (interactiveOnly && n.Piece.NotInteractable && widget == null) continue;
            float t;
            if (n.IsDie)
            {
                var c = n.ModelWorldCenter;
                t = (c - ro).Dot(rd);
                if (t < 0 || (c - (ro + rd * t)).Length() > n.Footprint.Length() * 0.55f) continue;
            }
            else if (RayMeets(n, ro, rd) is { } box && MeshOrBox(n, ro, rd, box) is { } hit) t = widget is { } w ? Mathf.Min(hit, w) : hit;
            else if (widget is { } w) t = w;
            else continue;
            if (best == null || (n.IsEffect == best.IsEffect ? t < bestT : !n.IsEffect)) { best = n; bestT = t; }
        }
        return best;
    }

    static float? MeshOrBox(PieceNode n, Vector3 ro, Vector3 rd, float box) => n.ModelAlong(ro, rd) switch
    {
        { Known: false } => box,
        { At: { } at } => at,
        _ => null,
    };

    internal static float? RayMeets(PieceNode n, Vector3 ro, Vector3 rd)
    {
        var inv = n.GlobalTransform.AffineInverse();
        Vector3 o = inv * ro, d = inv.Basis * rd;
        var mid = new Vector3(n.FootprintCentre.X, 0, n.FootprintCentre.Y);
        var lo = mid + new Vector3(-n.Footprint.X / 2, n.Fit.Low, -n.Footprint.Y / 2);
        var hi = mid + new Vector3(n.Footprint.X / 2, Mathf.Max(0.02f, n.Thickness) + n.Fit.High, n.Footprint.Y / 2);
        float near = float.MinValue, far = float.MaxValue;
        for (int a = 0; a < 3; a++)
        {
            if (Mathf.Abs(d[a]) < 1e-9f) { if (o[a] < lo[a] || o[a] > hi[a]) return null; continue; }
            float t1 = (lo[a] - o[a]) / d[a], t2 = (hi[a] - o[a]) / d[a];
            near = Mathf.Max(near, Mathf.Min(t1, t2));
            far = Mathf.Min(far, Mathf.Max(t1, t2));
        }
        if (near > far || far < 0) return null;
        float at = Mathf.Max(near, 0);
        var local = o + d * at;
        if (n.ShowsModel)
        {
            if (Mathf.Abs(local.Y - hi.Y) < 1e-3f || Mathf.Abs(local.Y - lo.Y) < 1e-3f)
                if (!n.Contains(Coords.FromWorld(n.TableTransform() * local))) return null;
            return at;
        }
        return IntoShape(n, o, d, at, far);
    }

    const int ShapeSteps = 192, ShapeHalvings = 8;

    static float? IntoShape(PieceNode n, Vector3 o, Vector3 d, float from, float to)
    {
        var table = n.TableTransform();
        bool Inside(float t) => n.Contains(Coords.FromWorld(table * (o + d * t)));
        if (Inside(from)) return from;
        float across = new Vector2(d.X, d.Z).Length() * (to - from), finest = Mathf.Min(n.Footprint.X, n.Footprint.Y) / ShapeSteps;
        int steps = Math.Clamp((int)Mathf.Ceil(across / Mathf.Max(finest, 1e-6f)), 1, ShapeSteps);
        float outside = from;
        for (int i = 1; i <= steps; i++)
        {
            float t = from + (to - from) * i / steps;
            if (!Inside(t))
            {
                outside = t;
                continue;
            }
            for (int k = 0; k < ShapeHalvings; k++)
            {
                float mid = (outside + t) / 2;
                if (Inside(mid)) t = mid;
                else outside = mid;
            }
            return t;
        }
        return null;
    }

    public void ShowRings()
    {
        foreach (var n in _pieces.Values) n.SetSelected(_picked.Contains(n.Piece.Id) && _c.LayerInteractive(n.Layer));
    }

    public int RingedCount() => _pieces.Values.Count(n => n.Ringed);
}
