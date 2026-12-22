using System;
using System.Collections.Generic;
using System.Linq;
using KTable.Client;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

interface IHeldPieces
{
    bool Holding { get; }
    void Rotate(double deg);
    bool AnyRaised(ICollection<PieceNode>? besides = null);
    List<HeldPiece<PieceNode>> Standing(IEnumerable<PieceNode> nodes);
    Landing<PieceNode, ITablePiece> Landing(List<HeldPiece<PieceNode>> standing, Func<PieceNode, ITablePiece> form);
    List<(PieceNode Piece, PieceNode Under)> With(IReadOnlyCollection<PieceNode> nodes, bool stacked);
    double TurnedY(PieceNode n, double rot, HashSet<PieceNode> with);
}

interface IKnobDrag
{
    bool Dragging { get; }
}

sealed class PendingPoses
{
    readonly TableContext _c;
    readonly PieceLayer _pieces;
    readonly Selection _selection;
    public PendingPoses(TableContext c, PieceLayer pieces, Selection selection)
    {
        _c = c;
        _pieces = pieces;
        _selection = selection;
    }

    IHeldPieces _hand = null!;
    IKnobDrag _gizmo = null!;
    public void Connect(IHeldPieces hand, IKnobDrag gizmo) { _hand = hand; _gizmo = gizmo; }

    readonly Dictionary<(string layer, string id), (Vec2 pos, double rot, double scale)> _pending = new();
    readonly Dictionary<(string layer, string id), (SetScale To, Godot.Vector3 Shown)> _stretched = new();
    readonly Dictionary<PieceNode, List<PieceNode>> _loads = new();
    readonly Dictionary<PieceNode, double> _standsOver = new();
    bool? _stacked;
    double _timer = -1;

    public const double MinScale = KTable.Core.Model.PieceInstance.LeastScale, MaxScale = 50;

    public void Tick(double delta)
    {
        if (_timer < 0 || _gizmo.Dragging) return;
        _timer -= delta;
        if (_timer < 0) Flush();
    }

    public (Vec2 pos, double rot, double scale) Current(PieceNode n) =>
        _pending.TryGetValue((n.Layer, n.Piece.Id), out var p) ? p : (n.Piece.Pos, n.Piece.RotDeg, n.Piece.Scale);

    public const string TurnLocked = "Rotation is locked · right-click it, Options, Lock rotation";

    public void Set(PieceNode n, Vec2 pos, double rot, double scale, double delay = 0.35) => Set([(n, pos, rot, scale)], delay);

    void Set(List<(PieceNode Node, Vec2 Pos, double Rot, double Scale)> all, double delay = 0.35)
    {
        foreach (var (n, pos, rot, scale) in all) _pending[(n.Layer, n.Piece.Id)] = (pos, n.Piece.NoTurn ? n.Piece.RotDeg : rot, scale);
        _stacked ??= _hand.AnyRaised(all.Select(x => x.Node).ToHashSet());
        FindLoads(all.Select(x => x.Node));
        foreach (var (n, _, _, _) in all)
        {
            var to = Current(n);
            Show(n, to);
        }
        _timer = delay;
    }

    void Set(IEnumerable<PieceNode> nodes, Func<(Vec2 pos, double rot, double scale), (Vec2 pos, double rot, double scale)> to) =>
        Set(nodes.Select(n => (n, to: to(Current(n)))).Select(x => (x.n, x.to.pos, x.to.rot, x.to.scale)).ToList());

    List<PieceNode> _wholesOf = [];
    List<List<HeldPiece<PieceNode>>> _wholes = [];

    List<List<HeldPiece<PieceNode>>> WholesOf(List<PieceNode> nodes)
    {
        if (_wholes.Count > 0 && _wholesOf.SequenceEqual(nodes)) return _wholes;
        _wholesOf = nodes;
        _wholes = _hand.Standing(nodes).GroupBy(h => h.Whole).Select(g => g.ToList()).ToList();
        foreach (var whole in _wholes.Where(g => g.Count > 1))
        {
            double low = whole.Min(h => h.Node.RestY);
            foreach (var h in whole.Where(h => h.Node.Piece.Y > 0)) _standsOver[h.Node] = h.Node.RestY - low;
        }
        return _wholes;
    }

    void FindLoads(IEnumerable<PieceNode> nodes)
    {
        var more = nodes.Where(n => !_loads.ContainsKey(n)).ToList();
        if (more.Count == 0) return;
        foreach (var n in more) _loads[n] = [];
        if (_stacked != true && !_loads.Keys.Any(n => n.Piece.Attached.Count > 0)) return;
        foreach (var load in _loads.Values) load.Clear();
        var root = _loads.Keys.ToDictionary(n => n);
        foreach (var (n, under) in _hand.With(_loads.Keys, _stacked == true)) _loads[root[n] = root[under]].Add(n);
    }

    void Show(PieceNode n, (Vec2 pos, double rot, double scale) to)
    {
        double by = to.scale / n.Piece.Scale;
        float? raised = Math.Abs(by - 1) > SameGrowth && _standsOver.TryGetValue(n, out double over) ? n.RidingY(to.pos, to.rot, n.Piece.Y + over * (by - 1)) : null;
        n.Preview(to.pos, to.rot, to.scale, raised);
        ShowLoad(n, to.pos, to.rot, n.Thickness * (float)(by - 1));
    }

    void ShowLoad(PieceNode n, Vec2 pos, double rot, float grew)
    {
        var (from, turned) = (n.Piece.Pos, rot - n.Piece.RotDeg);
        foreach (var r in _loads.GetValueOrDefault(n) ?? [])
        {
            if (!Godot.GodotObject.IsInstanceValid(r) || r.Placed || _pending.ContainsKey((r.Layer, r.Piece.Id))) continue;
            r.Preview(Riders.Along(r.Piece.Pos, from, pos, turned), r.Piece.NoTurn ? r.Piece.RotDeg : r.Piece.RotDeg + turned, r.Piece.Scale, r.RestY + grew);
        }
    }

    public void Preview()
    {
        foreach (var ((layer, id), t) in _pending)
            if (_pieces.NodeOf(layer, id) is { } pn && !pn.Placed)
            {
                Show(pn, t);
            }
        foreach (var ((layer, id), t) in _stretched)
            if (_pieces.NodeOf(layer, id) is { } pn && !pn.Placed) pn.Stretch.Preview(pn, t.Shown);
    }

    public void RotateSmooth(double deg)
    {
        if (_hand.Holding) { _hand.Rotate(deg); return; }
        Turn(_selection.Movable.ToList(), deg);
    }

    public void Turn(IReadOnlyCollection<PieceNode> nodes, double deg)
    {
        var free = nodes.Where(n => !n.Piece.NoTurn).ToList();
        if (free.Count == 0)
        {
            if (nodes.Count > 0) _c.Say(TurnLocked);
            return;
        }
        var turned = new List<(PieceNode, Vec2, double, double)>(free.Count);
        foreach (var whole in WholesOf(free))
        {
            var poses = whole.ConvertAll(h => Current(h.Node));
            var roots = whole.Select((h, i) => (h, poses[i].pos)).Where(x => x.h.Parent == null).Select(x => x.pos).ToList();
            var middle = new Vec2(roots.Average(p => p.X), roots.Average(p => p.Z));
            for (int i = 0; i < whole.Count; i++)
                turned.Add((whole[i].Node, whole.Count == 1 ? poses[i].pos : middle + Formation.Turned(poses[i].pos - middle, deg * Math.PI / 180), poses[i].rot + deg, poses[i].scale));
        }
        Set(turned);
        _c.Sound.Turn(free);
        _c.Say("The wheel turns 10° a notch · Ctrl 2° · Shift ½° · Alt+wheel zooms · drag the ring knobs");
    }

    public void Nudge(Vec2 by)
    {
        if (_hand.Holding) return;
        Set(_selection.Movable, c => (c.pos + by, c.rot, c.scale));
    }

    public void LiftSelectionTo(double high)
    {
        Flush();
        if (PieceLift.To(_selection.Handled.Where(PieceLift.Can).Select(n => (n, PieceLift.Settled(high, false)))) is { } lifted) _c.S.Do(lifted);
    }

    public PieceNode? FirstTiltable => _selection.Handled.FirstOrDefault(Tiltable);

    static bool Tiltable(PieceNode n) => !n.IsDie && !n.IsEffect;

    public void TiltSelectionTo(double? across, double? along)
    {
        Flush();
        var cmds = new List<Command>();
        foreach (var n in _selection.Handled.Where(Tiltable))
        {
            double x = across ?? n.Piece.TiltX, z = along ?? n.Piece.TiltZ;
            if (Tilt.Signed(x) != n.Piece.TiltX || Tilt.Signed(z) != n.Piece.TiltZ) cmds.Add(new TiltPiece { Layer = n.Layer, Id = n.Piece.Id, X = x, Z = z });
        }
        if (cmds.Count > 0) _c.DoAll(cmds);
    }

    public void ScaleSmooth(double factor)
    {
        if (_hand.Holding) { _c.Say("Put the pieces down to resize them"); return; }
        Resize(_selection.Movable, was => was * factor);
    }

    void Resize(IEnumerable<PieceNode> nodes, Func<double, double> to, double? rot = null)
    {
        var sized = new List<(PieceNode, Vec2, double, double)>();
        foreach (var whole in WholesOf(nodes.ToList()))
        {
            var poses = whole.ConvertAll(h => Current(h.Node));
            var scales = poses.ConvertAll(p => Math.Clamp(to(p.scale), MinScale, MaxScale));
            double by = scales[0] / poses[0].scale;
            bool asOne = whole.Count > 1 && poses.Select((p, i) => scales[i] / p.scale).All(f => Math.Abs(f - by) < SameGrowth);
            var middle = new Vec2(poses.Average(p => p.pos.X), poses.Average(p => p.pos.Z));
            for (int i = 0; i < whole.Count; i++)
            {
                var off = poses[i].pos - middle;
                sized.Add((whole[i].Node, asOne ? middle + new Vec2(off.X * by, off.Z * by) : poses[i].pos, rot ?? poses[i].rot, scales[i]));
            }
        }
        Set(sized);
    }

    const double SameGrowth = 1e-6;

    public (Vec2 Centre, double Rot, double Scale)? SelectionPose()
    {
        var poses = _selection.Handled.Select(Current).ToList();
        if (poses.Count == 0) return null;
        return (new Vec2(poses.Average(p => p.pos.X), poses.Average(p => p.pos.Z)), poses[0].rot, poses[0].scale);
    }

    public void MoveSelectionTo(Vec2 centre)
    {
        if (SelectionPose() is not { } now) return;
        var by = centre - now.Centre;
        Set(_selection.Handled, c => (c.pos + by, c.rot, c.scale));
    }

    public PieceNode? FirstMovable => _selection.Handled.FirstOrDefault();

    public static (double Least, double Most) StretchReach(double now, double by) => (now / by * PieceInstance.LeastStretch, now / by * PieceInstance.MostStretch);

    static double? By(double? wanted, double now, double by) =>
        wanted is { } w && now > 0 && by > 0 ? Math.Clamp(w / (now / by), PieceInstance.LeastStretch, PieceInstance.MostStretch) : null;

    static SetScale Stretched(PieceNode n, double scale, double? across, double? deep, double? tall)
    {
        double? wide = By(across, n.Footprint.X, n.Piece.WideBy), far = By(deep, n.Footprint.Y, n.Piece.DeepBy);
        double kept = n.Stretch.TallKeeping(n, wide ?? n.Piece.WideBy, far ?? n.Piece.DeepBy);
        double? high = By(tall, n.Thickness, n.Piece.TallBy) ?? (kept == n.Piece.TallBy ? null : kept);
        return new SetScale { Layer = n.Layer, Id = n.Piece.Id, Scale = scale, Wide = wide, Deep = far, Tall = high };
    }

    public void StretchSelectionTo(double? across, double? deep, double? tall = null)
    {
        Flush();
        _c.DoAll(_selection.Handled.Select(n => (Command)Stretched(n, n.Piece.Scale, across, deep, tall)).ToList());
    }

    public void Stretch(PieceNode n, double? across, double? deep, double? tall, double delay = 0.35)
    {
        var to = Stretched(n, n.Piece.Scale, across, deep, tall);
        var p = n.Piece;
        float high = tall != null && to.Tall is { } t ? (float)(t / p.TallBy) : 1;
        var shown = new Godot.Vector3((float)((to.Wide ?? p.WideBy) / p.WideBy), high, (float)((to.Deep ?? p.DeepBy) / p.DeepBy));
        _stretched[(n.Layer, p.Id)] = (to, shown);
        n.Stretch.Preview(n, shown);
        _timer = delay;
    }

    public void SetSelectionTransform(double? rot, double? scale)
    {
        if (scale is { } sc) Resize(_selection.Handled, _ => sc, rot);
        else Set(_selection.Handled, c => (c.pos, rot ?? c.rot, c.scale));
    }

    SetScale? Sized(PieceNode n) =>
        _pending.TryGetValue((n.Layer, n.Piece.Id), out var to) && Math.Abs(to.scale - n.Piece.Scale) > SameGrowth && !_stretched.ContainsKey((n.Layer, n.Piece.Id))
            ? new SetScale { Scale = to.scale } : null;

    public void Flush()
    {
        _timer = -1;
        _loads.Clear();
        _standsOver.Clear();
        _wholes = [];
        _stacked = null;
        if (_pending.Count == 0 && _stretched.Count == 0) return;
        var cmds = new List<Command>();
        var standing = _hand.Standing(_pending.Keys.Select(k => _pieces.NodeOf(k.layer, k.id)).OfType<PieceNode>()).ToDictionary(h => (h.Layer, h.Id));
        foreach (var (key, h) in standing) (h.Offset, h.Rot) = (_pending[key].pos, _pending[key].rot);
        var landing = _hand.Landing(standing.Values.ToList(), n => Sized(n) is { } to ? Reshaped.Sized(n, to) : n);
        var alone = standing.Values.GroupBy(h => h.Whole).Where(g => !g.Skip(1).Any()).Select(g => g.Key).ToHashSet();
        var turning = standing.Values.Select(h => h.Node).ToHashSet();
        var parents = PieceTree.Parents(_pending.Keys.Select(k => k.layer).Distinct().SelectMany(_c.S.View.Layer));
        foreach (var ((layer, id), t) in _pending.OrderBy(x => PieceTree.Depth(parents, x.Key.id)))
        {
            var p = _c.S.View.Find(layer, id);
            if (p == null) continue;
            bool moved = (t.pos - p.Pos).Length > 1e-6;
            bool turned = Math.Abs(Table.Norm360(t.rot) - p.RotDeg) > 1e-6, resized = !_stretched.ContainsKey((layer, id)) && Math.Abs(t.scale - p.Scale) > 1e-6;
            bool stacked = standing.TryGetValue((layer, id), out var h) && !alone.Contains(h);
            if (moved || turned || resized && stacked)
            {
                double y = p.Flies || h == null ? p.Y : moved || stacked ? landing.Move(layer, id).Y : _hand.TurnedY(h.Node, t.rot, turning);
                cmds.Add(new MovePiece { Layer = layer, Id = id, Pos = t.pos, RotDeg = Table.Norm360(t.rot), Stack = p.Stack, Y = y });
            }
            if (resized) cmds.Add(new SetScale { Layer = layer, Id = id, Scale = t.scale });
        }
        foreach (var (key, (to, _)) in _stretched)
        {
            if (_pieces.NodeOf(key.layer, key.id) is not { } n) continue;
            n.Stretch.Preview(n, Godot.Vector3.One);
            var p = n.Piece;
            to.Scale = _pending.TryGetValue(key, out var posed) ? posed.scale : p.Scale;
            static bool Same(double a, double b) => Math.Abs(a - b) < 1e-9;
            if (Same(to.Scale, p.Scale) && Same(to.Wide ?? p.WideBy, p.WideBy) && Same(to.Deep ?? p.DeepBy, p.DeepBy) && Same(to.Tall ?? p.TallBy, p.TallBy)) continue;
            cmds.Add(to);
        }
        _stretched.Clear();
        _pending.Clear();
        _c.DoAll(cmds);
    }
}
