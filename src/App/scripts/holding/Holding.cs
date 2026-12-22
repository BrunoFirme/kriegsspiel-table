using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;
using KTable.Server;
using Held = KTable.Client.Hand.HeldPiece<KTable.App.PieceNode>;

namespace KTable.App;

sealed partial class Carry : IHeldPieces
{
    readonly TableContext _c;
    readonly PointerPress _press;
    readonly PieceLayer _pieces;
    readonly Selection _selection;
    readonly PendingPoses _poses;
    readonly Footing<PieceNode> _footing;
    readonly Sticking<PieceNode> _sticking;

    public Carry(TableContext c, PointerPress press, PieceLayer pieces, Selection selection, PendingPoses poses)
    {
        _c = c;
        _press = press;
        _pieces = pieces;
        _selection = selection;
        _poses = poses;
        _footing = new Footing<PieceNode>(_pieces.Grid.Around, n => n.Away || _heldNodes.Contains(n), () => _c.S.Ground);
        _sticking = new Sticking<PieceNode>(_pieces.NodeOf, l => _c.S.View.Layer(l), _footing);
        Falls = new Falling<PieceNode>(_footing, _pieces.Grid.Around, _pieces.NodeOf, _c.LayerInteractive, () => _pieces.Nodes.Where(n => n.Piece.Y > 0));
    }

    public Falling<PieceNode> Falls { get; }

    Dice _dice = null!;
    public void Connect(Dice dice) => _dice = dice;

    readonly List<Held> _held = new();
    readonly HashSet<PieceNode> _heldNodes = new();
    Vec2 _cursor;
    float _floor = -1;
    public const float LiftHeight = Settings.LiftUsual;

    float LiftSet => Math.Clamp(_c.Settings.LiftHeight, Settings.LiftLeast, Settings.LiftMost);

    public bool Holding => _held.Count > 0;
    public int PlacesWritten { get; private set; }
    public int Count => _held.Count;
    public IEnumerable<string> HeldIds => _held.Select(h => h.Id);
    public bool Has(PieceNode n) => _heldNodes.Contains(n);
    public bool OnOthers(PieceNode n) => n.Piece.Y > 0 && (Has(n) ? _heldNodes : Near(n)).Any(o => o != n && o.Layer == n.Layer && _footing.Against(n, o));
    public HandAt At => new((float)Hand.X, (float)Hand.Z, Math.Max(0, _floor) + Raised);

    Vec2 _snap;
    bool _snapping;
    Vec2 Hand => _cursor + _snap;

    void Snap()
    {
        var grid = _c.S.View.Grid;
        bool may = !Marching && !_still && GridSnap.On(grid);
        var lead = may ? _held.Where(h => h.Parent == null && GodotObject.IsInstanceValid(h.Node) && GridSnap.Snaps(grid, h.Node.Piece.Snaps)).MinBy(h => h.Offset.Length) : null;
        _snapping = lead != null;
        _snap = lead == null ? default : GridSnap.Nearest(grid!, _cursor + lead.Offset) - (_cursor + lead.Offset);
    }

    public IReadOnlyList<CarriedPiece> Shared() =>
        _held.Where(h => GodotObject.IsInstanceValid(h.Node)).Select(h => new CarriedPiece(h.Layer, h.Id, (float)h.Offset.X, (float)h.Offset.Z, (float)h.Rot, Above(h))).ToList();

    static float Above(Held h)
    {
        var root = h.Root;
        double rootAloft = GodotObject.IsInstanceValid(root.Node) ? root.Node.Piece.Aloft : 0;
        return h.High + (float)Math.Max(h.Node.Piece.Aloft, rootAloft);
    }

    public void Lift(Vec2 grab) => Take(grab, _selection.Movable.ToList());

    public void Start(Vec2 grab)
    {
        if (!Holding) Take(grab, _selection.Movable.ToList());
        Go();
    }

    bool _still;

    void Go()
    {
        if (!_still) return;
        _still = false;
        var s = _c.S;
        bool Scripted(Held h) => s.View.Script != null || h.Node.Piece.Script != null || h.Node.Def?.Script != null;
        _c.DoAll(_held.Where(h => GodotObject.IsInstanceValid(h.Node) && s.CanTouch(h.Layer, h.Node.Piece) && Scripted(h))
            .Select(h => (Command)new HoldPiece { Layer = h.Layer, Id = h.Id, Held = true }).ToList());
    }

    void Take(Vec2 grab, List<PieceNode> nodes, bool whole = true)
    {
        EndMarch();
        _held.Clear();
        _heldNodes.Clear();
        _trail.Clear();
        StopShake();
        LeaveFloors();
        _floor = -1;
        _still = true;
        foreach (var n in nodes)
        {
            var c = Drawn(n);
            n.Held = true;
            n.TakenInHand();
            _held.Add(new Held { Node = n, Layer = n.Layer, Id = n.Piece.Id, Offset = c.pos - grab, Rot = c.rot });
            _heldNodes.Add(n);
        }
        Riders.Seat(_held, _footing);
        TakeRiders(grab);
        if (whole) Riders.Join(_held, _footing);
        foreach (var h in _held.Where(h => h.Parent == null)) LandingMark.Under(h.Node);
        _c.Sound.Lift(_heldNodes);
        _poses.Flush();
        _cursor = grab;
        Move(grab);
    }

    void TakeRiders(Vec2 grab)
    {
        var by = _held.ToDictionary(h => h.Node);
        foreach (var (n, on) in With(_held.ConvertAll(h => h.Node), AnyRaised()))
        {
            var (under, at) = (by[on], Drawn(n));
            n.Held = true;
            n.TakenInHand();
            _held.Add(by[n] = new Held { Node = n, Layer = n.Layer, Id = n.Piece.Id, Offset = at.pos - grab, Rot = at.rot, Lift = Math.Max(0, n.RestY - on.RestY), Parent = under });
            _heldNodes.Add(n);
        }
    }

    const string NoLongerAttached = "Dropped; no longer attached";

    public bool AnyRaised(ICollection<PieceNode>? besides = null) => _pieces.Nodes.Any(n => n.Piece.Y > 0 && besides?.Contains(n) != true);

    public List<PieceNode> Load(PieceNode n, bool stacked) => With([n], stacked).ConvertAll(r => r.Piece);

    public List<(PieceNode Piece, PieceNode Under)> With(IReadOnlyCollection<PieceNode> nodes, bool stacked) =>
        Riders.With(nodes, _footing, Near, _pieces.NodeOf, n => !n.Away && _c.LayerInteractive(n.Layer), stacked);

    IEnumerable<PieceNode> Near(PieceNode n) => _pieces.Grid.Around(n.Piece.Pos, Mathf.Max(n.Footprint.X, n.Footprint.Y) + n.HeadingShift.Length());

    (Vec2 pos, double rot) Drawn(PieceNode n)
    {
        if (n.Rolling) return (Coords.FromWorld(n.ModelWorldCenter), Table.Norm360(180 - Mathf.RadToDeg(n.Rotation.Y)));
        if (!n.Placed) { var c = _poses.Current(n); return (c.pos, c.rot); }
        return (Coords.FromWorld(n.Position), Table.Norm360(180 - Mathf.RadToDeg(n.Heading)));
    }

    public void Move(Vec2 cursor)
    {
        bool moved = _floor < 0 || (cursor - _cursor).Length > 1e-9;
        _cursor = cursor;
        Snap();
        if (moved)
        {
            TrailAdd(cursor);
            _floor = _held.GroupBy(h => h.Node.Layer).Select(g => _footing.HighestSurface(g.Select(h => Hand + h.Offset).ToList(), g.Key)).DefaultIfEmpty(0).Max();
        }
        PlaceHeld();
    }

    readonly HashSet<string> _measured = new();

    public void DrawMeasures(ToolOverlay overlay)
    {
        foreach (var id in _measured) _c.Labels.Remove($"moved:{id}");
        _measured.Clear();
        if (Marching) return;
        foreach (var h in _held.Where(h => h.Parent == null && GodotObject.IsInstanceValid(h.Node) && h.Node.Piece.MeasuresMoves))
        {
            Vec2 from = h.Node.Piece.Pos, to = Hand + h.Offset;
            const float Above = 0.3f;
            _measureLine ??= new StandardMaterial3D { AlbedoColor = MeasureColour, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };
            overlay.SegPx(overlay.Mesh, _measureLine, from, to, Above);
            var mid = new Vec2((from.X + to.X) / 2, (from.Z + to.Z) / 2);
            _c.Labels.Set($"moved:{h.Id}", Coords.ToWorld(mid, Above + (float)_c.S.Ground.At(mid)), Fmt.Distance((to - from).Length, _c.S.View), MeasureText, 15,
                new Vector2(0, -18), centered: true, plate: true);
            _measured.Add(h.Id);
        }
    }

    static readonly Color MeasureColour = new(1f, 0.42f, 0.28f), MeasureText = new(1f, 0.95f, 0.85f);
    StandardMaterial3D? _measureLine;

    void PlaceHeld()
    {
        var hand = Hand;
        float level = Math.Max(0, _floor) + Raised;
        foreach (var h in _held)
            if (GodotObject.IsInstanceValid(h.Node))
            {
                var (pos, scale, y) = Pulled(hand + h.Offset, h.Node.Piece.Scale, level + Above(h));
                if (h.Node.Piece.NoTurn) h.Rot = h.Node.Piece.RotDeg;
                if (h.Node.Preview(pos, h.Rot, scale, y)) PlacesWritten++;
            }
    }

    public void Tick(bool overUi)
    {
        LetFall();
        if (_held.Count == 0) return;
        if (Marching) { MarchOn(); return; }
        var m = Pointer.In(_c.Scene.GetViewport());
        bool down = _fromDrawer != null ? Input.IsMouseButtonPressed(MouseButton.Left) : _press.LeftDown;
        bool over = _fromDrawer != null ? _fromDrawer(m) : overUi;
        if (down && !over && !_still) ShakeAt(Time.GetTicksMsec() / 1000.0, new System.Numerics.Vector2(m.X, m.Y));
        if (down && !over && _c.Ground(m) is { } g)
        {
            var at = Pointed(m, g);
            WatchStow(at);
            Move(at);
        }
        else
        {
            if (over) LeaveStow();
            PlaceHeld();
        }
    }

    Func<Vector2, bool>? _fromDrawer;

    public void StartFromDrawer(Vec2 grab, Func<Vector2, bool> overDrawer)
    {
        Start(grab);
        if (Holding) _fromDrawer = overDrawer;
    }

    public void PutBack()
    {
        EndMarch();
        Rehome();
        var nodes = _held.Select(h => h.Node).Where(GodotObject.IsInstanceValid).ToList();
        _c.Sound.Lift(nodes);
        foreach (var n in nodes) n.Held = false;
        var cmds = _held.Where(h => _c.S.CanTouch(h.Layer, h.Node.Piece)).Select(h => (Command)new DeletePiece { Layer = h.Layer, Id = h.Id }).ToList();
        _held.Clear();
        _heldNodes.Clear();
        _floor = -1;
        StopShake();
        LeaveFloors();
        _c.DoAll(cmds);
    }

    void SetDownInPlace()
    {
        var landed = new List<(PieceNode n, bool onPiece, double after)>();
        float drop = 0;
        foreach (var n in _held.Select(h => h.Node).Where(GodotObject.IsInstanceValid))
        {
            var hung = n.Position;
            n.Held = false;
            if (n.IsDie) n.TakeFace(n.Piece.State);
            n.Refresh(n.Piece);
            drop = Mathf.Max(drop, hung.Y - n.Position.Y);
            landed.Add((n, n.Piece.Y > 0.01, Fall(n, hung, n.Quaternion)));
        }
        _held.Clear();
        _heldNodes.Clear();
        _floor = -1;
        _still = false;
        StopShake();
        if (landed.Count > 0) _c.Sound.LandMany(landed, drop / LiftHeight);
    }

    void ReturnHome()
    {
        foreach (var n in _held.Select(h => h.Node).Where(GodotObject.IsInstanceValid))
        {
            n.Held = false;
            if (n.IsDie) n.TakeFace(n.Piece.State);
            n.Refresh(n.Piece);
        }
        _held.Clear();
        _heldNodes.Clear();
        _floor = -1;
        StopShake();
    }

    public void Rehome()
    {
        if (_held.Count == 0) return;
        bool changed = false;
        foreach (var h in _held.ToList())
        {
            var now = _pieces.NodeOf(h.Layer, h.Id);
            if (now == h.Node) continue;
            changed = true;
            if (now != null)
            {
                h.Node = now;
                now.Held = true;
                now.TakenInHand();
                if (h.Parent == null) LandingMark.Under(now);
                continue;
            }
            _held.Remove(h);
            foreach (var x in _held) (x.Parent, x.Lead) = (x.Parent == h ? null : x.Parent, x.Lead == h ? null : x.Lead);
        }
        if (!changed) return;
        _heldNodes.Clear();
        foreach (var h in _held) _heldNodes.Add(h.Node);
        _floor = -1;
    }

    public void Rotate(double deg)
    {
        if (_held.Count > 0 && _held.All(h => h.Node.Piece.NoTurn))
        {
            _c.Say(PendingPoses.TurnLocked);
            return;
        }
        Go();
        FinishClump();
        Formation.Turn(_held, deg);
        _c.Sound.Turn(_heldNodes);
        _floor = -1;
        Move(_cursor);
    }

    public void FormRows(int rows)
    {
        if (Holding)
        {
            FormHeldRows(rows);
            return;
        }
        var nodes = _selection.Nodes.ToList();
        if (nodes.Count < 2) return;
        var cur = nodes.Select(n => _poses.Current(n)).ToList();
        var center = new Vec2(cur.Average(c => c.pos.X), cur.Average(c => c.pos.Z));
        var pos = Formation.Rows(nodes.Select((n, i) => (n, cur[i].pos - center)).ToList(), cur[0].rot, rows, center);
        for (int i = 0; i < nodes.Count; i++) _poses.Set(nodes[i], pos[i], cur[0].rot, cur[i].scale);
        _c.Say($"Formed {rows} row{(rows > 1 ? "s" : "")}");
    }

    void FormHeldRows(int rows)
    {
        Go();
        FinishClump();
        Formation.FormHeld(_held, rows);
        _floor = -1;
        Move(_cursor);
        _c.Say($"{rows} row{(rows > 1 ? "s" : "")} — release to drop");
    }

    public float SurfaceY(Vec2 p, string layer, PieceNode? except = null, HashSet<PieceNode>? skip = null) => _footing.SurfaceY(p, layer, except, skip);

    public double StoredY(Vec2 p, string layer) => _footing.StoredAt(p, SurfaceY(p, layer));

    public double RestingY(PieceNode n, Vec2 pos, double rot, double y) => _footing.Stored(n, pos, rot, y);

    public double StoredAt(Vec2 p, double y) => _footing.StoredAt(p, y);

    public List<Held> Standing(IEnumerable<PieceNode> nodes)
    {
        var standing = nodes.Select(n => new Held { Node = n, Layer = n.Layer, Id = n.Piece.Id, Offset = n.Piece.Pos, Rot = n.Piece.RotDeg }).ToList();
        Riders.Seat(standing, _footing);
        Riders.Join(standing, _footing);
        return standing;
    }

    public Landing<PieceNode, ITablePiece> Landing(List<Held> standing, Func<PieceNode, ITablePiece> form)
    {
        var moving = standing.Select(h => h.Node).ToHashSet();
        bool stacked = AnyRaised(moving);
        moving.UnionWith(With(moving.ToList(), stacked).Select(r => r.Piece));
        return new Landing<PieceNode, ITablePiece>(_footing, Riders.As(standing, form), default, 0, moving);
    }

    public Landing<PieceNode, StandIn> Landing(List<HeldPiece<StandIn>> pasted, Vec2 at) => new(_footing, pasted, at, 0, []);

    public double TurnedY(PieceNode n, double rot, HashSet<PieceNode> with) =>
        n.Piece.Y <= 0 ? 0 : _footing.Stored(n, n.Piece.Pos, rot, _footing.Settled(n, n.Piece.Pos, rot, n.Piece.Y, with), with);

    void SettleDrop(List<Held> held)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var landing = new Landing<PieceNode>(_footing, held, Hand, _snapping ? 0 : SlideAtMost);
        var moved = new List<(PieceNode n, MovePiece m)>();
        var landed = new List<(PieceNode n, bool onPiece, double after)>();
        var inHand = held.ToHashSet();
        float drop = 0;
        foreach (var h in held)
        {
            if (!GodotObject.IsInstanceValid(h.Node)) continue;
            var m = landing.Move(h);
            var hung = h.Node.Position;
            var turn = h.Node.RestingTurn(m.Pos, m.RotDeg, m.Y);
            bool rides = m.Y > 0 && h.Parent != null && inHand.Contains(h.Parent);
            h.Node.Preview(m.Pos, h.Rot, h.Node.Piece.Scale, rides ? h.Node.RidingY(m.Pos, m.RotDeg, m.Y) : h.Node.LandingY(m.Pos, m.RotDeg, m.Y));
            drop = Mathf.Max(drop, hung.Y - h.Node.Position.Y);
            landed.Add((h.Node, m.Y > 0.01, Fall(h.Node, hung, turn)));
            moved.Add((h.Node, m));
        }
        LeaveFloors();
        if (moved.Count == 0) return;
        _c.Sound.LandMany(landed, drop / LiftHeight);
        var cmds = Landing<PieceNode>.ParentsFirst(moved, _c.S.View.Layer(moved[0].n.Layer));
        var lifted = _sticking.LiftedOff(moved.Select(x => x.n).ToList(), moved);
        cmds.AddRange(lifted);
        if (lifted.Count > 0) _c.Say(NoLongerAttached);
        GD.Print($"[drop] {moved.Count} set down on what is under them, nothing shoved, {clock.ElapsedMilliseconds} ms");
        _c.DoAll(cmds);
    }

    const float FallPull = 5 * 9.8f;

    float Fall(PieceNode n, Vector3 from, Quaternion turnTo)
    {
        var to = n.Position;
        var turnFrom = n.Quaternion;
        float t = Mathf.Clamp(Mathf.Sqrt(2 * Mathf.Max(0, from.Y - to.Y) / FallPull), 0.06f, 0.4f);
        n.Position = from;
        n.BeginSettle();
        _c.Moving(n);
        _falling.Add(new Descent(n, from, to, turnFrom, turnTo, Now, t));
        return t;
    }

    readonly record struct Descent(PieceNode Node, Vector3 From, Vector3 To, Quaternion TurnFrom, Quaternion TurnTo, double Began, float Lasts);

    readonly List<Descent> _falling = new();

    void LetFall()
    {
        if (_falling.Count == 0) return;
        double now = Now;
        int still = 0;
        for (int i = 0; i < _falling.Count; i++)
        {
            var fall = _falling[i];
            var n = fall.Node;
            if (!GodotObject.IsInstanceValid(n)) continue;
            float k = (float)Math.Clamp((now - fall.Began) / fall.Lasts, 0, 1);
            if (!n.Held)
            {
                n.Position = fall.From.Lerp(fall.To, k * k);
                n.Quaternion = fall.TurnFrom.Slerp(fall.TurnTo, k * k);
                _c.Moving(n);
            }
            if (k < 1)
            {
                _falling[still++] = fall;
                continue;
            }
            n.EndSettle();
            if (!n.Placed) n.Refresh(n.Piece);
        }
        _falling.RemoveRange(still, _falling.Count - still);
    }

    public const int SimulateAtMost = 32;

    public const int SlideAtMost = 64;

    public const int ShoveAtMost = 48;

    public const int SettleBudgetMs = 1200;
    const int SettleFrames = 150, LongestSettleMs = 3000, FirstFrames = 8, QuietFrames = 3;
    const float SettleMsPerSpeed = 30, AirDrag = 0.2f;

    static int SettleMs(Vector3 fling) => Math.Min(LongestSettleMs, SettleBudgetMs + (int)(ThrowReach.Flat(fling).Length() * SettleMsPerSpeed));

    bool CanPush(PieceNode n)
    {
        var s = _c.S;
        return s.CanTouch(n.Layer, n.Piece);
    }

    static SlidingBody MakeBody(PieceNode n, Transform3D on, PhysicsMaterial mat, bool frozen)
    {
        var rb = new SlidingBody
        {
            Mass = Heft.Of(n.Footprint.X, n.Footprint.Y, n.Thickness), Foot = n.Footprint, GravityScale = 5, LinearDamp = AirDrag, AngularDamp = 5, PhysicsMaterialOverride = mat,
            AxisLockAngularX = true, AxisLockAngularZ = true, ContinuousCd = true, CanSleep = true,
            ContactMonitor = true, MaxContactsReported = 16,
            Freeze = frozen, FreezeMode = RigidBody3D.FreezeModeEnum.Static,
        };
        rb.AddChild(Slab(n, on));
        return rb;
    }

    public async void Drop()
    {
        try { await DropAsync(); }
        catch (Exception e) { GD.PushError(e.ToString()); }
        finally { LeaveFloors(); }
    }

    async Task DropAsync()
    {
        Rehome();
        EndMarch();
        if (_still)
        {
            SetDownInPlace();
            return;
        }
        if (HolderWindow.Under(Pointer.In(_c.Scene.GetViewport())) is { } w && PutInto(w.Layer, w.Holder)) return;
        if (DropIntoHolder()) return;
        if (_held.Any(h => !_c.S.CanTouch(h.Layer, Hand + h.Offset)))
        {
            ReturnHome();
            _c.Say("Outside your zone");
            return;
        }
        foreach (var h in _held) h.Node.Held = false;
        var held = _held.Where(h => GodotObject.IsInstanceValid(h.Node)).ToList();
        bool shaken = _shaken;
        _held.Clear();
        _heldNodes.Clear();
        _floor = -1;
        StopShake();
        var dice = held.Where(h => h.Node.IsDie).ToList();
        held = held.Where(h => !h.Node.IsDie).ToList();
        if (dice.Count > 0) LetDiceGo(dice, shaken);
        var passing = held.Where(h => h.Node.Piece.PassesThrough).ToList();
        if (passing.Count > 0) { SettleDrop(passing); held = held.Where(h => !h.Node.Piece.PassesThrough).ToList(); }
        if (held.Count == 0) return;
        var fling = Released(ThrowFeel.Piece);
        if (_snapping || held.Count > SimulateAtMost || !fling.Thrown) { SettleDrop(held); return; }
        await Throw(held, fling);
    }

    void LetDiceGo(List<Held> dice, bool shaken)
    {
        var cast = Released(ThrowFeel.Die);
        if (shaken || cast.Thrown) _dice.Roll(dice.Select(h => h.Node).ToList(), OnTable(cast.Velocity), hop: false, cast.Turn);
        else SettleDrop(dice);
    }

    readonly record struct Moving(PieceNode N, RigidBody3D B, Held? From, Transform3D On, float Turned, bool Leads)
    {
        public Vector3 Middle => B.GlobalTransform * On.Origin;
        public float Heading => B.GlobalBasis.GetEuler().Y + Turned;
    }

    sealed class DropScene
    {
        public readonly Node3D World = new() { Name = "DropPhysics", TopLevel = true };
        public PhysicsMaterial Mat = null!;
        public readonly List<Moving> Sim = new();
        readonly Dictionary<ulong, SlidingBody> _byBody = new();

        public void Sleeper(SlidingBody rb) => _byBody[rb.GetInstanceId()] = rb;

        public bool AllTaken(RigidBody3D b) => Sim.Where(x => x.B == b).All(x => !GodotObject.IsInstanceValid(x.N) || x.N.Held);

        public void Strike(SlidingBody by, Node other)
        {
            if (other is not SlidingBody { Freeze: true } rb || !_byBody.ContainsKey(rb.GetInstanceId()) || !by.Stirs(rb)) return;
            _byBody.Remove(rb.GetInstanceId());
            rb.SetDeferred(RigidBody3D.PropertyName.Freeze, false);
            by.StrikeAgain();
        }
    }

    async Task Throw(List<Held> held, Fling fling)
    {
        var scene = new DropScene();
        var world = scene.World;
        _c.Scene.AddChild(world);
        var settling = held.Select(h => h.Node).Where(GodotObject.IsInstanceValid).ToList();
        foreach (var n in settling)
        {
            n.BeginSettle();
            n.Flung = true;
        }
        void DoneSettling()
        {
            foreach (var n in settling.Where(GodotObject.IsInstanceValid))
            {
                n.EndSettle();
                n.Flung = false;
            }
            settling.Clear();
        }
        try
        {
            var velocity = OnTable(fling.Velocity);
            var (groundAt, groundSpan) = ThrowReach.Ground(Coords.ToWorld(_cursor), velocity, TerrainCollider.Span);
            TerrainCollider.AddGround(world, _c.S.Ground, groundAt, groundSpan);
            scene.Mat = new PhysicsMaterial { Friction = 0f, Bounce = 0f };
            var layer = held[0].Node.Layer;
            var heldSet = held.Select(h => h.Node).ToHashSet();
            AddNeighbours(scene, layer, heldSet, ThrowReach.Along(held.Select(h => Coords.ToWorld(_cursor + h.Offset)).ToList(), velocity));
            AddThrown(scene, held, velocity, fling.Turn);
            var start = scene.Sim.ToDictionary(x => x.N, x => (pos: x.N.Piece.Pos, rot: x.N.Piece.RotDeg, bodyY: x.Middle.Y));
            var dropWatch = System.Diagnostics.Stopwatch.StartNew();
            int framesRun = await RunUntilSettled(scene, dropWatch, SettleMs(velocity));
            DoneSettling();
            int taken = scene.Sim.Count(x => GodotObject.IsInstanceValid(x.N) && x.N.Held);
            GD.Print($"[drop] {held.Count} dropped, {scene.Sim.Count - held.Count} neighbours simulated, {taken} taken back into a hand, settled after {framesRun} physics frames in {dropWatch.ElapsedMilliseconds} ms");
            CommitThrow(scene, held, heldSet, start, layer);
        }
        finally
        {
            world.QueueFree();
            DoneSettling();
        }
    }

    public const int ModelTrianglesAtMost = 4000;
    const float ModelReachInPieces = 2;

    static Rect2 ModelReach(List<Vector3> area, HashSet<PieceNode> held)
    {
        float margin = ModelReachInPieces * held.Max(n => n.Footprint.Length() + n.Thickness);
        var box = new Rect2(area[0].X, area[0].Z, 0, 0);
        foreach (var a in area) box = box.Expand(new Vector2(a.X, a.Z));
        return box.Grow(margin);
    }

    void AddNeighbours(DropScene scene, string layer, HashSet<PieceNode> heldSet, List<Vector3> area)
    {
        var world = scene.World;
        var mat = scene.Mat;
        var round = new List<(PieceNode n, float d)>();
        foreach (var n in _pieces.Grid.NearAny(area, 20))
        {
            if (heldSet.Contains(n) || n.Layer != layer || n.Piece.PassesThrough) continue;
            float d = float.MaxValue;
            foreach (var a in area) d = Mathf.Min(d, (a - n.Position with { Y = 0 }).Length());
            if (d < 20) round.Add((n, d));
        }
        round.Sort((x, y) => x.d.CompareTo(y.d));
        var path = ModelReach(area, heldSet);
        bool stacked = AnyRaised();
        foreach (var (n, _) in round.Count > ShoveAtMost ? round.GetRange(0, ShoveAtMost) : round)
        {
            if (n.IsEffect) continue;
            if (n.Def?.Kind == "model" && !n.IsDie && n.TableFacesWithin(path, ModelTrianglesAtMost) is { } faces)
            {
                if (faces.Length < 3) continue;
                var sb = new StaticBody3D { PhysicsMaterialOverride = mat };
                sb.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true } });
                world.AddChild(sb);
                continue;
            }
            if (CanPush(n))
            {
                var at = Upright(n);
                var on = at.AffineInverse() * n.RestBox;
                var rb = MakeBody(n, on, mat, frozen: true);
                if (stacked) rb.Mass += Load(n, stacked).Sum(o => Heft.Of(o.Footprint.X, o.Footprint.Y, o.Thickness));
                world.AddChild(rb);
                rb.GlobalTransform = at;
                rb.BodyEntered += other => scene.Strike(rb, other);
                scene.Sleeper(rb);
                scene.Sim.Add(new Moving(n, rb, null, on, 0, true));
            }
            else
            {
                var sb = new StaticBody3D { PhysicsMaterialOverride = mat };
                sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(n.Footprint.X, n.Thickness, n.Footprint.Y) }, Position = n.RestBoxShift });
                world.AddChild(sb);
                sb.GlobalTransform = n.RestBox;
            }
        }
    }

    void AddThrown(DropScene scene, List<Held> held, Vector3 velocity, float turn)
    {
        foreach (var whole in held.GroupBy(h => h.Whole))
        {
            var lead = whole.First();
            var at = Upright(lead.Node);
            var rb = MakeBody(lead.Node, at.AffineInverse() * lead.Node.RestBox, scene.Mat, frozen: false);
            foreach (var h in whole)
            {
                var on = at.AffineInverse() * h.Node.RestBox;
                if (h != lead) Add(rb, h.Node, on);
                scene.Sim.Add(new Moving(h.Node, rb, h, on, h.Node.Heading - lead.Node.Heading, h == lead));
            }
            scene.World.AddChild(rb);
            rb.GlobalTransform = at;
            rb.BodyEntered += other => scene.Strike(rb, other);
            rb.LinearVelocity = velocity;
            rb.AngularVelocity = Vector3.Up * turn;
        }
    }

    static Transform3D Upright(PieceNode n) => new(new Basis(Vector3.Up, n.Heading), n.SlabCentre);

    static CollisionShape3D Slab(PieceNode n, Transform3D on) =>
        new() { Shape = new BoxShape3D { Size = new Vector3(n.Footprint.X * 0.98f, Mathf.Max(0.02f, n.Thickness), n.Footprint.Y * 0.98f) }, Transform = on.TranslatedLocal(n.RestBoxShift) };

    static void Add(SlidingBody rb, PieceNode n, Transform3D on)
    {
        rb.AddChild(Slab(n, on));
        rb.Mass += Heft.Of(n.Footprint.X, n.Footprint.Y, n.Thickness);
    }

    async Task<int> RunUntilSettled(DropScene scene, System.Diagnostics.Stopwatch dropWatch, int budgetMs)
    {
        int framesRun = 0, quiet = 0;
        var knocks = new Knocks();
        int most = SettleFrames * budgetMs / SettleBudgetMs;
        for (int frame = 0; frame < most; frame++)
        {
            framesRun = frame + 1;
            await _c.Scene.ToSignal(_c.Scene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            bool still = true;
            float dt = (float)_c.Scene.GetPhysicsProcessDeltaTime();
            foreach (var moving in scene.Sim)
            {
                var (n, b) = (moving.N, moving.B);
                if (b.Freeze || !GodotObject.IsInstanceValid(n)) continue;
                if (n.Held)
                {
                    if (scene.AllTaken(b)) b.SetDeferred(RigidBody3D.PropertyName.Freeze, true);
                    continue;
                }
                n.SlabTo(moving.Middle, moving.Heading);
                _c.Moving(n);
                if (!moving.Leads) continue;
                knocks.Frame(b, dt, jolt => _c.Sound.Knock(n, WorldShift.ToGlobal(b.GlobalPosition), jolt));
                if (!b.Sleeping && b.LinearVelocity.Length() > 0.05f) still = false;
            }
            quiet = still ? quiet + 1 : 0;
            if (frame > FirstFrames && quiet >= QuietFrames) break;
            if (dropWatch.ElapsedMilliseconds > budgetMs) break;
        }
        return framesRun;
    }

    void CommitThrow(DropScene scene, List<Held> held, HashSet<PieceNode> heldSet, Dictionary<PieceNode, (Vec2 pos, double rot, float bodyY)> start, string layer)
    {
        var thrown = new List<Thrown<PieceNode>>();
        foreach (var moving in scene.Sim)
        {
            var (n, b, middle) = (moving.N, moving.B, moving.Middle);
            if (b.Freeze || !GodotObject.IsInstanceValid(n) || n.Held) continue;
            var pos = Coords.FromWorld(middle);
            double rot = Table.Norm360(180 - Mathf.RadToDeg(moving.Heading));
            var s0 = start[n];
            if (n.Piece.NoTurn) rot = s0.rot;
            if (moving.From == null && (pos - s0.pos).Length < 0.01 && Math.Abs(Mathf.Wrap((float)(rot - s0.rot), -180, 180)) < 0.3 && Math.Abs(middle.Y - s0.bodyY) < Footing<PieceNode>.Settle)
            {
                n.Refresh(n.Piece);
                continue;
            }
            thrown.Add(new Thrown<PieceNode>(n, pos, rot, middle.Y - n.SlabRise, moving.From, Struck: moving.From == null));
        }
        var moved = ThrowLanding.Land(_footing, thrown, With(thrown.ConvertAll(t => t.Node), AnyRaised()).Select(r => r.Piece));
        foreach (var (n, m) in moved) SettleInto(n, m);
        var cmds = Landing<PieceNode>.ParentsFirst(moved, _c.S.View.Layer(layer));
        int pushed = moved.Count(x => !heldSet.Contains(x.n));
        var lifted = _sticking.LiftedOff(held.Select(h => h.Node).Where(n => GodotObject.IsInstanceValid(n) && !n.Held).ToList(), moved);
        cmds.AddRange(lifted);
        if (lifted.Count > 0) _c.Say(NoLongerAttached);
        else if (pushed > 0) _c.Say($"Dropped; pushed {pushed} piece{(pushed > 1 ? "s" : "")}");
        _c.DoAll(cmds);
    }

    void SettleInto(PieceNode n, MovePiece m)
    {
        var hung = n.Position;
        var turn = n.RestingTurn(m.Pos, m.RotDeg, m.Y);
        n.Preview(m.Pos, m.RotDeg, n.Piece.Scale, n.LandingY(m.Pos, m.RotDeg, m.Y));
        Fall(n, hung, turn);
    }

    readonly Shake _shake = new();
    static readonly Random ShakeRng = new();
    const double ClumpTime = 0.12;
    Dictionary<Held, (Vec2 from, double fromRot, float fromLift, Vec2 to, double toRot, float toLift)>? _clumping;
    Dictionary<PieceNode, (Quaternion from, Quaternion to)>? _tumbling;
    double _clumpStart;
    bool _shaken;

    internal void ShakeAt(double now, System.Numerics.Vector2 pointer)
    {
        if (_shake.Add(now, pointer)) Clump(now);
        if (_clumping == null) return;
        double t = Math.Clamp((now - _clumpStart) / ClumpTime, 0, 1);
        float k = (float)(t * (2 - t));
        foreach (var (h, c) in _clumping)
        {
            h.Offset = new Vec2(c.from.X + (c.to.X - c.from.X) * k, c.from.Z + (c.to.Z - c.from.Z) * k);
            h.Rot = c.fromRot + Mathf.Wrap((float)(c.toRot - c.fromRot), -180, 180) * k;
            h.Lift = c.fromLift + (c.toLift - c.fromLift) * k;
        }
        if (_tumbling != null)
            foreach (var (n, q) in _tumbling)
                if (GodotObject.IsInstanceValid(n)) n.TurnInHandTo(q.from.Slerp(q.to, k));
        if (t >= 1) FinishClump();
    }

    void Clump(double now)
    {
        FinishClump();
        var from = _held.ToDictionary(h => h, h => (h.Offset, h.Rot, h.Lift));
        Formation.Gather(_held, ShakeRng);
        _clumping = _held.ToDictionary(h => h, h => (from[h].Offset, from[h].Rot, from[h].Lift, h.Offset, h.Rot, h.Lift));
        _tumbling = _heldNodes.Where(n => n.IsDie).ToDictionary(n => n, n => (n.TurnInHand, PieceNode.AnyTurn(ShakeRng)));
        _shaken = true;
        _clumpStart = now;
        _c.Sound.Shaking(_heldNodes);
    }

    void FinishClump()
    {
        if (_clumping == null) return;
        foreach (var (h, c) in _clumping)
        {
            h.Offset = c.to;
            h.Rot = c.toRot;
            h.Lift = c.toLift;
        }
        _clumping = null;
        foreach (var (n, q) in _tumbling ?? []) if (GodotObject.IsInstanceValid(n)) n.TurnInHandTo(q.to);
        _tumbling = null;
        _floor = -1;
        _c.Sound.Gathered(_heldNodes);
    }

    void StopShake()
    {
        LeaveStow();
        _shake.Clear();
        _clumping = null;
        _tumbling = null;
        _shaken = false;
        _fromDrawer = null;
    }

    readonly ThrowTrail _trail = new();

    void TrailAdd(Vec2 at) => _trail.Add(Time.GetTicksMsec() / 1000.0, at);

    public Fling Released(ThrowFeel feel) => feel.Release(_trail.Hand(Time.GetTicksMsec() / 1000.0), _c.Rig.ViewSpanAt(Coords.ToWorld(Hand)));

    public static Vector3 OnTable(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
