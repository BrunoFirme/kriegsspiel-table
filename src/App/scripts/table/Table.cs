using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

public enum Tool { Select, Transform, Place, Ruler, Draw, Erase, Calibrate, Sighting, Capture, Zone, Crop, Range, Shape, Relief, Formation, Letter, Decal, Build, Crowds, Order }

public partial class Table : Node3D
{
    readonly TableContext _c;
    CrowdLayer? _crowds;
    readonly HashSet<string> _toldWaiting = new();
    FlightView _flight = null!;
    PingMarks _pings = null!;
    ThrownDice _thrown = null!;
    AvatarPreload _preload = null!;
    internal ThrownDice Thrown => _thrown;
    internal AvatarPreload Preload => _preload;
    internal AimMeasure Measure { get; private set; } = null!;
    public Session S => _c.S;
    public Settings Settings => _c.Settings;
    public CameraRig Rig => _c.Rig;
    internal TableSounds Sound => _c.Sound;
    public Tool Tool => _c.Tool;
    public string? PlaceDef => _c.PlaceDef;
    public Rect2? LastCaptureRect { get => Router.LastCaptureRect; internal set => Router.LastCaptureRect = value; }

    public event Action? SelectionChanged { add => _c.SelectionChanged += value; remove => _c.SelectionChanged -= value; }
    public event Action? ToolChanged;
    public event Action<string>? Hint { add => _c.Hint += value; remove => _c.Hint -= value; }
    public event Action<Rect2?>? ScreenRect { add => _c.ScreenRect += value; remove => _c.ScreenRect -= value; }
    public event Action<PieceNode, int>? ContentsAsked { add => _c.ContentsAsked += value; remove => _c.ContentsAsked -= value; }
    public event Action<double>? CalibrationMeasured { add => Router.CalibrationMeasured += value; remove => Router.CalibrationMeasured -= value; }
    public event Action? SightingChanged { add => Sighting.Changed += value; remove => Sighting.Changed -= value; }
    public event Action? SightingRecounted { add => Sighting.Recounted += value; remove => Sighting.Recounted -= value; }
    public event Action? MenuRequested { add => Keys.MenuRequested += value; remove => Keys.MenuRequested -= value; }
    public event Action? PublishRequested { add => Keys.PublishRequested += value; remove => Keys.PublishRequested -= value; }
    public event Action<Rect2>? CaptureRequested { add => Router.CaptureRequested += value; remove => Router.CaptureRequested -= value; }
    public event Action? BoxCaptureRequested { add => Router.BoxCaptureRequested += value; remove => Router.BoxCaptureRequested -= value; }
    public Func<bool>? StopRecording { get => Keys.StopRecording; set => Keys.StopRecording = value; }
    public event Action<string>? PanelRequested { add => Keys.PanelRequested += value; remove => Keys.PanelRequested -= value; }
    public event Action<Vector2, PieceNode?>? ContextMenu { add => Router.ContextMenu += value; remove => Router.ContextMenu -= value; }
    public event Action? BoardsChanged;
    public event Action<string?, Vector2>? HoverChanged { add => Hover.Changed += value; remove => Hover.Changed -= value; }
    public event Action? CropChanged { add => Crop.Changed += value; remove => Crop.Changed -= value; }
    public event Action<List<Vec2>>? ZoneDrawn { add => Zones.Drawn += value; remove => Zones.Drawn -= value; }
    public event Action<string, Command>? ReliefShaped { add => Relief.Shaped += value; remove => Relief.Shaped -= value; }
    public event Action? ReliefPicked { add => Relief.Picked += value; remove => Relief.Picked -= value; }
    public event Action<Vec2>? PointerMoved { add => Pointers.Moved += value; remove => Pointers.Moved -= value; }
    public event Action<IReadOnlyList<KTable.Server.CarriedPiece>, KTable.Client.Hand.HandAt, double>? CarryLayoutShared
    {
        add => Motion.LayoutShared += value;
        remove => Motion.LayoutShared -= value;
    }
    public event Action<KTable.Client.Hand.HandAt, double>? CarryPlaceShared { add => Motion.PlaceShared += value; remove => Motion.PlaceShared -= value; }
    public event Action<double, IReadOnlyList<KTable.Client.Hand.MotionSample>>? FlightShared { add => Motion.FlightShared += value; remove => Motion.FlightShared -= value; }

    public ScreenLabels Labels => _c.Labels;

    public const uint WorldLayer = 1u << 0;
    public const uint LiveOnlyLayer = 1u << 2;
    public const uint PictureOnlyLayer = 1u << 3;
    public const uint OutOfPictureLayer = 1u << 4;
    public const uint TextLayer = 1u << 7;
    public const uint FromAboveLayer = 1u << 8;
    public const uint TiltedLayer = 1u << 9;
    public const uint TiltedOutOfPictureLayer = 1u << 10;
    const uint TiltedLayers = TiltedLayer | TiltedOutOfPictureLayer;
    public const uint CaptureLayers = WorldLayer | TextLayer | OutOfPictureLayer | TiltedLayers;

    public static uint Seen(uint layers, bool fromAbove) => fromAbove ? (layers | FromAboveLayer) & ~TiltedLayers : (layers | TiltedLayers) & ~FromAboveLayer;

    public static uint CapturedLike(Camera3D main) => Seen(CaptureLayers, main.Projection == Camera3D.ProjectionType.Orthogonal);

    public const float ToolPx = 3f;

    internal TableStage Stage { get; }
    internal EyeLook Eye { get; }
    internal CameraControl Cam { get; }
    internal SheetLayer Sheets { get; }
    internal ContourLines Contours { get; }
    internal TableLamps Lamps { get; }

    internal TableRaised Raised { get; }
    internal CrowdLayer Crowds => _crowds ??= new CrowdLayer(_c, Sheets, Pieces) { Worn = id => Avatars.OwnerOf(id) != null || Walk.BodyPiece == id };

    internal MapLettering MapLettering { get; }
    internal PieceLayer Pieces { get; }
    PieceOrders? _orders;
    internal PieceOrders Orders => _orders ??= new PieceOrders(_c, Pieces, Overlay, Selection) { Riders = n => Hand.Load(n, Hand.AnyRaised()) };
    internal DrawingLayer Drawings { get; }
    internal Sighting Sighting { get; }
    internal ToolOverlay Overlay { get; }
    internal ViewSync Sync { get; }
    internal Selection Selection { get; }
    internal SelectionReport Report { get; }
    internal PendingPoses Poses { get; }
    internal Gizmo Gizmo { get; }
    internal Carry Hand { get; }
    internal SharedMotion Motion { get; }
    internal Dice Dice { get; }
    internal PieceClipboard Clip { get; }
    internal Hover Hover { get; }
    internal PieceActions Actions { get; }
    internal NameEditor Names { get; }
    internal PaletteDrag Palette { get; }
    internal PenTool Pen { get; }
    internal LetterTool Letters { get; }
    internal NamePick NamePick { get; }
    internal RulerTool Ruler { get; }
    internal RangeRings Ranges { get; }
    internal StampTool Decals { get; }
    internal CropTool Crop { get; }
    internal MapBox Box { get; }
    internal ZoneLayer Zones { get; }
    internal ReliefTool Relief { get; }
    internal BuildTool Build { get; }
    internal FormationTool Forms { get; }
    internal UmpirePointers Pointers { get; }
    internal SelectTool SelectTool { get; }
    internal TableInput Router { get; }
    internal TableKeys Keys { get; }
    internal Walker Walk { get; }
    internal AvatarFigures Avatars { get; }
    internal RideSuspension Suspension { get; } = new();
    internal WallCutaway Cutaway { get; }
    internal MotionPreview Preview { get; }

    SelectionAura _aura = null!, _hoverAura = null!;

    public Table()
    {
        _c = new TableContext(this, SetTool);
        var picked = new HashSet<string>();
        var press = new PointerPress();
        Stage = new TableStage(_c);
        Eye = new EyeLook(_c, Stage, this);
        Cam = new CameraControl(_c);
        Sheets = new SheetLayer(_c, Cam);
        MapLettering = new MapLettering(_c);
        Contours = new ContourLines(_c, Sheets, MapLettering);
        Lamps = new TableLamps(_c, Sheets);
        Raised = new TableRaised(_c, Sheets, Lamps);
        Pieces = new PieceLayer(_c, picked);
        Drawings = new DrawingLayer(_c, MapLettering);
        Sighting = new Sighting(_c, Sheets, Pieces);
        Overlay = new ToolOverlay(_c);
        NamePick = new NamePick(_c, Drawings, Overlay);
        Sync = new ViewSync(_c, picked, Stage, Sheets, Pieces, Drawings);
        Selection = new Selection(_c, picked, Pieces);
        Report = new SelectionReport(_c, Selection);
        Poses = new PendingPoses(_c, Pieces, Selection);
        Gizmo = new Gizmo(_c, Sheets, Overlay, Selection, Poses, NamePick);
        Hand = new Carry(_c, press, Pieces, Selection, Poses);
        Motion = new SharedMotion(_c, Pieces, Hand);
        _c.Moving = Motion.Moving;
        Dice = new Dice(_c, Pieces, Selection, Hand);
        Clip = new PieceClipboard(_c, Pieces, Selection, Hand);
        Hover = new Hover(_c, press, Pieces, Hand) { Resting = () => Walk?.Immersed == true, Busy = PointerIsBusy, Built = g => Build?.Cursor(g) };
        Actions = new PieceActions(_c, Selection, Poses, Hand, Hover);
        Names = new NameEditor(_c);
        Palette = new PaletteDrag(_c, Pieces, Selection, Hand);
        Pen = new PenTool(_c, Overlay, Drawings, Sighting);
        Letters = new LetterTool(_c, Overlay, Drawings, NamePick);
        Ruler = new RulerTool(_c, Overlay);
        Ranges = new RangeRings(_c, Overlay, Selection);
        Decals = new StampTool(_c, Overlay, Pieces, Drawings);
        (Crop, Box) = (new CropTool(_c, Overlay, Gizmo), new MapBox(_c, Overlay, Gizmo));
        Zones = new ZoneLayer(_c, Overlay);
        Relief = new ReliefTool(_c, Overlay, Sheets);
        Build = new BuildTool(_c, Overlay, Sheets, Raised);
        _converter = new PaintConverter(_c, Relief);
        Sheets.GroundChanged += _ => _converter.Look();
        Forms = new FormationTool(_c, Overlay, Selection, Hand);
        Pointers = new UmpirePointers(_c, p => Hand.SurfaceY(p, Layers.Umpire), Motion.Carrying, name => UmpireHue.Of(_c.S, name) ?? UmpireHue.Unassigned);
        SelectTool = new SelectTool(_c, press, Sheets, Pieces, Selection, Hand, Names, Actions, NamePick);
        Router = new TableInput(_c, press, Cam, Pieces, Sighting, Selection, Poses, Gizmo, Hand, Actions, Names, Palette, Pen, Letters, Ruler, Ranges, Crop, Zones, SelectTool, Relief, Forms, Build)
        {
            Decals = Decals, Box = Box, Orders = Orders,
        };
        Keys = new TableKeys(_c, Router, Cam, Sheets, Pieces, Sighting, Selection, Poses, Hand, Dice, Clip, Hover, Actions, Pen, Ruler, Forms, NamePick);

        Walk = new Walker(_c, Pieces, () => Typing, Stage.Shelter) { Standing = Raised.Standing };
        _flight = new FlightView(_c, Walk);
        (_pings, Measure, _thrown) = (new PingMarks(_c), new AimMeasure(_c, Walk), new ThrownDice(_c));
        Avatars = new AvatarFigures(_c, Pieces, n => Hand.Has(n) || Motion.CarriedByOthers(n));
        _preload = new AvatarPreload(_c, Walk, Avatars, _thrown);
        Cutaway = new WallCutaway(Pieces);
        Preview = new MotionPreview(_c, Pieces, n => Hand.Has(n) || Motion.CarriedByOthers(n) || Avatars.Drives(n));
        WireWalking();
        Stage.ShadeChanged += Pieces.ShadeEffects;
        Stage.WindChanged += Pieces.SteerEffects;
        Pieces.Resynced += Hand.Rehome;
        WireSighting();
        Overlay.Drawing += Gizmo.Draw;
        Overlay.Drawing += Relief.Draw;
        Overlay.Drawing += Build.Draw;
        Overlay.Drawing += Crop.Draw;
        Overlay.Drawing += Zones.DrawDraft;
        Overlay.Drawing += Ranges.Draw;
        Overlay.Drawing += Decals.Draw;
        Overlay.Drawing += Ruler.Draw;
        Overlay.Drawing += () => Hand.DrawMeasures(Overlay);
        Overlay.Drawing += Pen.DrawInHand;
        Overlay.Drawing += Letters.Draw;
        Overlay.Drawing += NamePick.Draw;
        Overlay.Drawing += Forms.Draw;
        Sync.Connect(Poses, Clip, Zones);
        Sync.BoardsChanged += RefreshDrawings;
        Sync.LookChanged += () => Contours.Due(Stage.LightNow());
        Sync.LookChanged += Lamps.Due;
        Sync.LookChanged += Raised.Due;
        Stage.Lit += Lamps.Light;
        Sheets.Built += Lamps.Due;
        Sheets.Built += Raised.Due;
        Sheets.GroundChanged += Lamps.Reground;
        Sheets.GroundChanged += Raised.Reground;
        Sheets.GroundChanged += Pieces.Resettle;
        Sheets.GroundChanged += Drawings.Reground;
        Sheets.GroundChanged += Zones.Resync;
        Sheets.GroundChanged += _ => Contours.Due();
        Poses.Connect(Hand, Gizmo);
        Gizmo.Connect(SelectTool);
        Hand.Connect(Dice);
        Dice.Connect(Hover);
        NamePick.EditAsked += EditName;
        Selection.Picked += () => { if (Selection.Ids.Count > 0) NamePick.Pick(null); };
        Router.KeyPressed += Keys.OnKey;
        Router.KeyReleased += Keys.OnKeyUp;
    }

    public override void _Ready()
    {
        WorldShift.Shifts(this);
        _c.Rig = new CameraRig
        {
            Terrain = () => _c.S?.Ground ?? KTable.Core.Model.Ground.Flat, Leash = () => _c.S?.View.Sheets is { } sheets ? KTable.Core.Model.SheetLeash.Of(sheets) : null,
            Blocking = at => Raised.Ceiling(at),
        };
        AddChild(Rig);
        Build.Roofed = screen => Rig.RayFrom(screen) is var from && Rig.GroundAt(screen) is { } ground ? Raised.Under(from, Rig.Cam.ProjectRayNormal(screen), (ground - from).Length()) : null;
        _aura = new SelectionAura(Rig.Cam);
        AddChild(_aura);
        _hoverAura = new SelectionAura(Rig.Cam, SelectionAura.HoverLayer, new Color(1f, 1f, 1f, 0.95f));
        AddChild(_hoverAura);
        Stage.BuildLightAndSurface();
        Rig.FlatChanged += () => Stage.ShowFlat(Rig.Flat);
        Stage.ShowFlat(Rig.Flat);
        _c.Labels = new ScreenLabels(() => Rig?.Cam);
        AddChild(Labels);
        SetStandIn(true);
        AddChild(Sheets.Root = new Node3D { Name = "Sheets" });
        GroundTiles.PicturesSettled = _picturesSettled = () => Sheets.Settled;
        AddChild(Contours.Root);
        AddChild(Lamps.Root);
        AddChild(Raised.Root);
        AddChild(Crowds.Root);
        AddChild(MapLettering.Root);
        AddChild(Pieces.Root = new Node3D { Name = "Pieces" });
        AddChild(Drawings.Root = new Node3D { Name = "Drawings" });
        AddChild(Sighting.Root = new Node3D { Name = "Sightings" });
        AddChild(Overlay.Root = new Node3D { Name = "Overlay" });
        Overlay.Build();
        Sighting.BuildPlanes();
        Stage.BuildGrid();
        Sighting.BuildOutline();
        AddChild(new AfterPieces { Then = AfterPiecesMoved });
    }

    public void Bind(Session s, Settings settings)
    {
        _c.S = s;
        _c.Settings = settings;
        s.Art.Look.ShowFaceText = settings.FaceText;
        s.Art.Look.LabelPlates = settings.LabelPlates;
        s.Art.Look.LetteringReach = settings.LetteringReach;
        s.Art.Look.Detail = settings.PieceDetail;
        s.Art.Look.FaceTextScale = settings.FaceTextScale;
        ShowCursors = settings.ShowCursors;
        ShowZones = settings.ShowZones;
        ApplyGraphics();
        S.Reset += Rebuild;
        S.Applied += Sync.OnApplied;
        Drawings.SightOpen = () => Sighting.Draft != null;
        S.Applied += Sighting.Noted;
        S.Applied += _ => Sighting.TableChanged();
        S.Outgoing = Hand.Falls.With;
        S.Error += _ => Sync.Refused = true;
        S.Error += Relief.Refused;
        Rebuild();
        if (!Cam.Restore()) FrameAll();
        S.RoleChanged += Walk.FollowRole;
        Rig.Floor = Cutaway.FloorAt;
        Cutaway.Driven = Avatars.Drives;
        Avatars.CutAway = Cutaway.Hides;
        Cutaway.Changed += Rig.Resettle;
        Walk.FollowRole();
    }

    public void Rebuild()
    {
        var drawClock = System.Diagnostics.Stopwatch.StartNew();
        ApplyLighting(Stage.LightNow());
        Stage.FitTable(TableExtent.Of(S.View));
        Stage.ApplyGrid();
        ApplyScale(S.View.Calibration);
        Stage.ApplyWind(S.View.Wind);
        Sheets.Clear();
        Pieces.Clear();
        Sheets.AddAll(S.View.Sheets);
        Cam.FitRange();
        foreach (var layer in S.View.Layers.Keys.ToList()) Pieces.SyncLayer(layer);
        Hand.Rehome();
        Drawings.Sync();
        Sighting.Sync();
        Zones.Sync();
        if (Selected.Count > 0)
        {
            var onTable = Pieces.Keys.Select(k => k.id).ToHashSet();
            Selected.RemoveWhere(id => !onTable.Contains(id));
        }
        if (!Cam.Restored && Cam.Restore()) Cam.Restored = true;
        _c.NotifySelectionChanged();
        if (drawClock.ElapsedMilliseconds > 100)
            GD.Print($"[table] drew {Pieces.Count} pieces and {Sheets.Count} sheet(s) in {drawClock.ElapsedMilliseconds} ms");
    }

    public void RefreshLayers()
    {
        Pieces.SyncAllLayers();
        Hand.Rehome();
        Drawings.Sync();
        Sighting.Sync();
    }

    public void RefreshDrawings()
    {
        Drawings.Sync();
        BoardsChanged?.Invoke();
        CheckDrawingLock();
    }

    public void ApplyGraphics()
    {
        if (_c.Settings is not { } cfg) return;
        Graphics.ApplyEdges(GetViewport(), cfg);
        Stage.ApplyGraphics(cfg);
        GroundTiles.Resize(cfg.GroundSlots);
        Sheets.PlanLevels();
        ApplyLettering();
        if (Mathf.IsEqualApprox(S.Art.Look.Detail, cfg.PieceDetail)) return;
        S.Art.Look.Detail = cfg.PieceDetail;
        Pieces.RebuildAll();
    }

    const double FitEverySeconds = 0.5;
    double _fitIn;

    void FitTableNow(double delta)
    {
        _fitIn -= delta;
        if (_fitIn > 0) return;
        _fitIn = FitEverySeconds;
        Stage.FitTable(TableExtent.Of(S.View));
    }

    public void ApplyLettering()
    {
        if (_c.Settings is not { } cfg) return;
        var look = S.Art.Look;
        bool shown = look.ShowFaceText != cfg.FaceText;
        bool sized = !Mathf.IsEqualApprox(look.FaceTextScale, cfg.FaceTextScale);
        bool reached = !Mathf.IsEqualApprox(look.LetteringReach, cfg.LetteringReach);
        look.ShowFaceText = cfg.FaceText;
        look.FaceTextScale = cfg.FaceTextScale;
        look.LetteringReach = cfg.LetteringReach;
        if (shown) RefreshLayers();
        if (sized) RefreshFaceText();
        if (reached) RefreshLettering();
    }

    public void CheckDrawingLock()
    {
        if (DrawingLocked && Tool is Tool.Draw or Tool.Shape or Tool.Erase or Tool.Letter) SetTool(Tool.Select);
    }

    public override void _Process(double delta)
    {
        if (S == null) return;
        SurfaceReaches.NextFrame();
        S.Assets.Process();
        Router.CatchLostReleases();
        Rig.Tick(delta);
        if (Sync.Refused) Sync.ResyncRefused();
        Poses.Tick(delta);
        Clip.Tick(delta);
        Names.Tick(delta);
        Palette.Tick(Input.IsMouseButtonPressed(MouseButton.Left), Pointer.In(GetViewport()));
        Sighting.TickBlur(delta);
        Sighting.TickShade();
        Cam.TickMemory(delta);
        _aura.Active = Selected.Count > 0;
        _hoverAura.Active = Hand.StowTarget != null || Hover.Node is { } hv && GodotObject.IsInstanceValid(hv) && !hv.Ringed;
        _hoverAura.Faint = Hand.StowTarget == null && !Hover.Movable;
        Sighting.TickFraming();
        Sighting.FollowTable();
        if (S.Art.Look.FlatSelection != Rig.TopDown) { S.Art.Look.FlatSelection = Rig.TopDown; foreach (var n in SelectedNodes) n.RefreshSelectionLook(); }
        GroundTiles.For(this).Steady = Walk.Walking && !Walk.GodView;
        Eye.Tick(Walk.Immersed, AvatarPose.UnitsPerMetreOf(Walk.Height), Rig.Cam);
        Pieces.Lettering.Tick();
        var mouse = Pointer.In(GetViewport());
        bool overUi = GetViewport().GuiGetHoveredControl() is { } hc && hc.MouseFilter != Control.MouseFilterEnum.Ignore;
        Orders.Tick(delta);
        Hand.Tick(overUi);
        Motion.Tick();
        if (!overUi)
        {
            Hover.Update(mouse, delta);
            if (S.IsUmpire && (Settings.ShareCursor || S.View.PointersAlwaysShown || S.View.PointersToPlayers)) Pointers.Track(mouse, delta);
        }
        else Hover.Clear(mouse);
        Pointers.Tick(delta);
        Sheets.TickLoadingLabels();
        Cam.TickKeys(delta, Typing);
        Stage.FollowView(Rig.Distance, Rig.FarthestGroundDepth());
        FitTableNow(delta);
        Relief.Tick(delta, overUi);
        if (Relief.Readout() is { } read) Say(read + " · " + ReliefLine());
        Sheets.Tick();
        Contours.Tick(delta);
        Lamps.Tick(delta);
        Raised.Tick(delta);
        Crowds.Tick(delta);
        Drawings.Raise(Overlay.Lift);
        Overlay.Redraw();
    }

    internal bool Typing => Names.Node != null || AnyTextFocus();

    internal static bool AnyTextFocus()
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        if (root.GuiGetFocusOwner() is LineEdit or TextEdit or SpinBox) return true;
        foreach (var w in root.GetEmbeddedSubwindows())
            if (w.Visible && w.GuiGetFocusOwner() is LineEdit or TextEdit or SpinBox) return true;
        return false;
    }

    public override void _Input(InputEvent e)
    {
        if (Walk.TakesFirst(e)) GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Walk.Takes(e) || Bounding.Takes(e)) GetViewport().SetInputAsHandled();
        else Router.Handle(e);
    }

    public override void _PhysicsProcess(double delta) => Walk.Step(delta);

    const double LifeSizeLookEvery = 1, GlideSeconds = 1.4;
    const float FlyToHeights = 7f;
    CameraRig.View? _beforeFlight;
    (Vector3 From, float FromDistance, Vector3 To, float ToDistance, double Spent)? _glide;

    public void ShowSpeech(Speak said)
    {
        if (said.Layer == CrowdPiece.Layer) Crowds.Watch.Speak(said.Id, said.Text);
        else if (NodeOf(Layers.Umpire, said.Id) is { } body) new SpeechBubbles(_c).Show(said.Text, body.TablePosition(), body.Thickness);
    }

    public bool FlewTo => _beforeFlight != null;

    public void FlyToFigure(long peer)
    {
        if (Avatars.At(peer) is not { } at) return;
        _beforeFlight ??= Rig.Now;
        StartGlide(at, Avatars.HeightOf(peer) * FlyToHeights);
    }

    (Vector3 At, float Tall)? PlayerSeen(string name)
    {
        long peer = S.Peers.FirstOrDefault(p => p.Name == name)?.PeerId ?? 0;
        if (peer != 0 && Avatars.At(peer) is { } at) return (at, Avatars.HeightOf(peer));
        return Avatars.Bodies.FirstOrDefault(b => b.Name == name).Piece is { } id && NodeOf(Layers.Umpire, id) is { } body ? (body.TablePosition(), body.Thickness) : null;
    }

    public bool CanFlyTo(string name) => PlayerSeen(name) != null;

    public void FlyToPlayer(string name)
    {
        if (PlayerSeen(name) is not var (at, tall)) return;
        _beforeFlight ??= Rig.Now;
        StartGlide(at, tall * FlyToHeights);
    }

    public void FlyBack()
    {
        if (_beforeFlight is not { } back) return;
        _beforeFlight = null;
        StartGlide(back.Target, back.Distance);
    }

    public void CentreOn(PieceNode n)
    {
        Rig.Still();
        _glide = (Rig.Target, Rig.Distance, Coords.ToWorld(n.Piece.Pos), Rig.Distance, 0);
    }

    void StartGlide(Vector3 to, float distance)
    {
        Rig.Still();
        if (Rig.TopDown) Rig.ToggleTopDown();
        _glide = (Rig.Target, Rig.Distance, to, Mathf.Max(distance, CameraRig.LifeSizeMinDistance), 0);
    }

    void Glide(double delta)
    {
        if (_glide is not { } g) return;
        double spent = g.Spent + delta;
        float k = (float)Math.Min(1, spent / GlideSeconds), e = k * k * (3 - 2 * k);
        Rig.Target = g.From.Lerp(g.To, e);
        Rig.Distance = Mathf.Exp(Mathf.Lerp(Mathf.Log(g.FromDistance), Mathf.Log(g.ToDistance), e));
        Rig.Apply();
        if (k < 1) { _glide = g with { Spent = spent }; return; }
        _glide = null;
        Rig.Centre(g.To);
    }

    double _lifeSizeIn;

    void AfterPiecesMoved(double delta)
    {
        if (S == null) return;
        _lifeSizeIn -= delta;
        if (_lifeSizeIn <= 0)
        {
            _lifeSizeIn = LifeSizeLookEvery;
            bool life = S.View.Layers.Values.Any(l => l.Any(p => S.Store.Def(p.Def)?.Tags.Contains(PieceDef.LifeSizeTag) == true));
            Rig.MinDistance = life ? CameraRig.LifeSizeMinDistance : CameraRig.Closest(S.View.Calibration.UnitsPerMeter ?? 0);
        }
        Suspension.Tick(delta, (Walk.Ride is { } own ? Avatars.Rides().Append(own) : Avatars.Rides()).Where(n => !Hand.OnOthers(n)));
        Glide(delta);
        Walk.Tick(delta);
        if (Walk.Walking) Avatars.Show(AvatarFigures.Self, "", Walk.Pose, Walk.Colour, snap: true, hidden: !Walk.ShowsSelf, speed: Walk.Speed * Walk.Height);
        else Avatars.Forget(AvatarFigures.Self);
        Avatars.Tick(delta);
        Preview.Tick(delta);
        _flight.Tick(delta);
        Measure.Tick();
        _thrown.Tick();
        _preload.Tick(delta);
        TickFences(delta);
        Cutaway.Tick(delta, Rig.Cam.GlobalPosition);
    }

    public event Action<AvatarPose>? AvatarMoved { add => Walk.Moved += value; remove => Walk.Moved -= value; }
    public void ShowAvatar(long peer, string name, AvatarPose pose, int slot) => Avatars.Show(peer, name, pose, slot);

    public double ThrowDice(RollDice rd) => _thrown.Throw(rd, UmpireHue.Of(S, rd.ActorName) ?? Ui.Accent);

    public void PingArrived(long peer, string name, Vector3 at, int slot) =>
        _pings.Show(name, at, UmpireHue.OfSlot(slot), peer == S.Me.PeerId && Walk.Walking ? Walk.Height : Avatars.HeightOf(peer));

    public void BodiesArrived(IReadOnlyList<BodyOf> bodies)
    {
        bool was = InPerson;
        Avatars.Bodies = bodies;
        Walk.BodyIs(bodies.FirstOrDefault(b => b.Name == S.Me.Name).Piece);
        if (InPerson != was) InPersonChanged?.Invoke();
    }

    public event Action? InPersonChanged;

    void WireSighting()
    {
        Sighting.Connect(Selection, Overlay, () => HiddenBoards);
        Selection.Picked += Sighting.Aim;
        Sheets.GroundChanged += _ => Sighting.TableChanged();
        Sync.GridChanged += Sighting.GridChanged;
    }

    void WireWalking()
    {
        MakeFences();
        Walk.Burst += () => Avatars.Burst(AvatarFigures.Self);
        Walk.CarriedElsewhere = n => Hand.Has(n) || Motion.CarriedByOthers(n);
        Keys.StepStorey = by => { if (S.IsUmpire) Cutaway.Step(by); };
        Keys.Walking = () => Walk.Walking;
    }

    public override void _Notification(int what)
    {
        if (what is not ((int)NotificationApplicationFocusOut or (int)NotificationWMWindowFocusOut)) return;
        Callable.From(() => { if (IsInstanceValid(this) && S != null) Router.LetGoOfEverything(); }).CallDeferred();
    }

    public void SetTool(Tool t, string? placeDef = null)
    {
        if (t is Tool.Draw or Tool.Shape or Tool.Erase or Tool.Letter && DrawingLocked)
        {
            Say("Layer is hidden · show it to unlock");
            return;
        }
        if (t == Tool.Letter && DrawsSight) t = Tool.Draw;
        if (t != Tool) Router.EndGesture();
        if (t == Tool.Sighting && Draft == null) { if (!Sighting.Begin()) return; }
        if (Tool == Tool.Crop && t != Tool.Crop) Crop.End();
        if (Tool == Tool.Relief && t != Tool.Relief) Relief.Cancel();
        if (Tool == Tool.Build && t != Tool.Build) Build.Cancel();
        if (Tool == Tool.Crowds && t != Tool.Crowds) Crowds.Tool.LetGo();
        if (Tool == Tool.Letter && t != Tool.Letter) Letters.Commit();
        var was = Tool;
        _c.Tool = t;
        KeepDrawMode(t);
        if (t == Tool.Decal) Decals.ArmAsBefore();
        _c.PlaceDef = placeDef;
        if (t != Tool.Ruler && t != Tool.Calibrate) Ruler.Clear();
        if (t != Tool.Range) Ranges.ClearReadings();
        ToolChanged?.Invoke();
        if (ToolLine(t) is { } line) Say(line);
        else if (ToolLine(was) != null) Say("");
    }

    public void RefreshHint()
    {
        if (ToolLine(Tool) is { } line) Say(line);
    }

    static readonly Tool[] DrawModeTools = { Tool.Draw, Tool.Shape, Tool.Erase, Tool.Letter };

    public Tool DrawMode => DrawModeTools[Math.Max(0, Array.IndexOf(Settings.DrawModes, _c.Settings.DrawMode))];

    void KeepDrawMode(Tool t)
    {
        int i = Array.IndexOf(DrawModeTools, t);
        if (i < 0 || _c.Settings.DrawMode == Settings.DrawModes[i]) return;
        _c.Settings.DrawMode = Settings.DrawModes[i];
        _c.Settings.Save();
    }

    string SelectLine() =>
        "Drag a piece to move it · drag the table for a box, Shift adds to it · right-click a thing for what it can do"
        + (S.IsUmpire ? " · click a free map sheet to pick it, Alt+click a locked one" : "");

    string? ToolLine(Tool t) => t switch
    {
        Tool.Select => SelectLine(),
        Tool.Range => Ranges.Hint(),
        Tool.Order => Orders.Hint(),
        Tool.Decal => Decals.Hint(),
        Tool.Sighting => Sighting.Hint(),
        Tool.Place => "Shift+click places another",
        Tool.Relief => ReliefLine(),
        Tool.Build => Build.Hint(),
        Tool.Crowds => Crowds.Tool.Hint(),
        Tool.Formation => Forms.Hint(),
        Tool.Transform => "The round knob turns, the corner square resizes · the arrows move along X or Y, the upright one lifts · with Alt they size one piece along its own sides · Shift snaps",
        Tool.Ruler => Ruler.Hint(),
        Tool.Calibrate => "Drag along the map's scale bar, then type what it measures and pick its measure",
        Tool.Draw => Pen.Hint(),
        Tool.Shape => Polyline.IsPath(ShapeKind) ? PathHint() : Pen.ShapeHint(),
        Tool.Erase => "Drag over strokes to rub them out · only the layer picked in the panel",
        Tool.Letter => Letters.Hint(),
        Tool.Capture when _c.Settings.CaptureBoxed =>
            $"Drag a box on the map, pull its knobs · Enter captures it from above · {_c.Settings.Keys.Label("captureAgain")} again",
        Tool.Capture => _c.Settings.CaptureGif
            ? $"Drag the region to record a GIF · Enter or Stop ends it · {_c.Settings.Keys.Label("captureAgain")} records it again"
            : $"Drag the region to capture · {_c.Settings.Keys.Label("captureAgain")} captures it again",
        Tool.Zone => "Drag a rectangle on the board to give it to an umpire",
        Tool.Crop => "Drag the knobs to trim the sheet · Apply or Cancel in the Map page",
        _ => null,
    };

    string PathHint() => ShapeKind == Polyline.Area
        ? "Drag round the area · release lays it · Shift+click sets exact corners, a plain click or the start closes it · Backspace takes one back · the see-through slider sets how strong the wash is"
        : "Drag its course · release lays it · Shift+click sets exact bends, a plain click lays the last · Backspace takes one back";

    string FormLine() => _c.Settings.ReliefMode switch
    {
        ReliefTool.HillMode => "Drag from the summit to the foot · release lays the hill at its Height · a click lays one of the Radius",
        ReliefTool.SlopeMode => "Drag from the top to the foot · release grades the ground evenly between them",
        _ => "Click along the line, then the last point again or double-click to lay it · Backspace takes one back · Esc drops it",
    };

    string ReliefLine() => !_c.Settings.ReliefMode.StartsWith("paint:", StringComparison.Ordinal)
        ? ReliefTool.Forms(_c.Settings.ReliefMode) ? FormLine()
        : ReliefTool.Finishes(_c.Settings.ReliefMode) ? "Point at a sheet to see its whole ground take the pass · a click lays it · one undo"
        : _c.Settings.ReliefMode == ReliefTool.ContoursMode
            ? "Click along a contour · the last point again ends it, the first closes it · Backspace takes one back · each line takes the Height · the yellow ground is not laid yet: Enter or Raise the ground lays it · Esc drops the line"
        : _c.Settings.ReliefMode is "raise" or "lower"
            ? "Hold to raise or lower at the Rate · Ctrl turns one into the other · Alt+click takes the height there · = and − size the brush"
            : "Drag to shape the ground · Shift+click runs straight on · Alt+click takes the height there · = and − size the brush"
        : S.Relief.PaintBlocked ? (S.Relief.Locked ? ReliefTool.LockedWords : ReliefTool.HiddenWords) + " Pick another in Layers, or unlock it"
        : _c.Settings.ReliefPaint switch
        {
            ReliefTool.Line => "Drag the line across the ground · it lays a band of the Width, finer cells under a narrow one · Alt+click takes what is there",
            ReliefTool.Curve => "Click along its course, then the last point again or double-click to lay a band of the Width · Backspace takes one back · Esc drops it",
            "fill" => "Click a patch of ground to fill it up to other ground types, or a bare sheet whole; on its own kind, lays it afresh · Alt+click takes what is there",
            "rect" => "Drag the rectangle across the ground · Shift: a square · Alt: from the centre",
            "ellipse" => "Drag the ellipse across the ground · Shift: a true circle · Alt: from the centre · a click lays a circle of the Radius",
            "polygon" => "Click the polygon's corners, then the first again or double-click to close it · Backspace takes one back · Esc drops it",
            _ => "Drag over a sheet to paint the ground · Shift+click goes straight on from the last stroke · Alt+click takes what is there · = and − or Ctrl+wheel size the brush",
        };

    internal Vec2? Ground(Vector2 screen) => _c.Ground(screen);

    internal static double Norm360(double d) => KTable.Client.Hand.Angles.Norm360(d);

    internal void Say(string hint) => _c.Say(hint);

    public List<string> Players() => S.Peers.Where(p => p.Role == Role.Player).Select(p => p.Name).ToList();

    public bool InPerson => Avatars.Bodies.Count > 0 || S.Peers.Any(p => p.Role == Role.Player);

    public List<string> Waiting() =>
        S.Peers.Where(p => p.Role == Role.Player && Avatars.Bodies.All(b => b.Name != p.Name) && !Avatars.Peers().Contains(p.PeerId)).Select(p => p.Name).ToList();

    public void TellWaiting()
    {
        if (!S.IsUmpire) return;
        foreach (var name in Waiting().Where(_toldWaiting.Add)) Say($"{name} waits · place them from the bar or by right-click");
    }

    public Vector3? StandAt(Vector2 screen) => StandOn(screen)?.At;

    public (Vector3 At, PieceNode? On)? StandOn(Vector2 screen)
    {
        if (Rig.GroundAt(screen) is not { } ground) return null;
        Vector3 from = Rig.Cam.ProjectRayOrigin(screen), along = Rig.Cam.ProjectRayNormal(screen);
        float best = float.MaxValue;
        PieceNode? on = null;
        foreach (var n in Near(Coords.FromWorld(ground)))
            if (n.HasFloors && n.ModelAlong(from, along) is { At: { } t } && t > 0 && t < best) (best, on) = (t, n);
        return on != null ? (WorldShift.ToTable(from + along * best), on) : (ground, null);
    }

    public PieceNode? NodeOf(string layer, string id) => Pieces.NodeOf(layer, id);
    public PieceInstance? Find(string layer, string id) => S.View.Find(layer, id);
    public IEnumerable<PieceNode> Near(Vec2 p) => Pieces.Grid.Near(p);
    public IEnumerable<PieceNode> NearAny(IEnumerable<Vector3> places, float radius) => Pieces.Grid.NearAny(places, radius);
    public void SyncLayer(string layer) => Pieces.SyncLayer(layer);
    public void RebuildPiecesOf(string defId) => Pieces.RebuildPiecesOf(defId);
    public void RefreshFaceText() => Pieces.RefreshFaceText();

    public void ShowLabelPlates(bool on)
    {
        S.Art.Look.LabelPlates = on;
        RefreshFaceText();
    }
    public void RefreshLettering() => Pieces.Lettering.Refresh();
    public int LetteredCount => Pieces.Lettering.Count;
    public long LetteredWeight => Pieces.Lettering.Weight;
    public string GridDebug() => Pieces.Grid.Debug();
    public int RingedCount() => Pieces.RingedCount();
    public float SurfaceY(Vec2 p, string layer, PieceNode? except = null, HashSet<PieceNode>? skip = null) => Hand.SurfaceY(p, layer, except, skip);

    public HashSet<string> Selected => Selection.Ids;
    public IEnumerable<PieceNode> SelectedNodes => Selection.Nodes;
    public IEnumerable<PieceNode> MovableNodes => Selection.Movable;
    public void SetSelection(IEnumerable<string> ids, bool add = false) => Selection.Set(ids, add);
    public void SelectAllEditable() => Selection.SelectAllEditable();
    public PieceNode? HoveredNode => Hover.Node;

    public void FlipPieces(IEnumerable<PieceNode> nodes) => Actions.Flip(nodes);
    public void FlipSelection() => Actions.Flip(SelectedNodes.ToList());
    public void DeleteSelection() => Actions.Delete();
    public void CycleState(int dir) => Actions.CycleState(dir);
    public bool SetStateNumber(int n) => Actions.SetStateNumber(n);
    public void PressWidget(PieceNode hit, int index, Widget w) => Actions.PressWidget(hit, index, w);
    public void CopySelection() => Clip.Copy();
    public void CutSelection() { Clip.Copy(cut: true); DeleteSelection(); }
    public void Paste(Vec2 at) => Clip.Paste(at);
    public int Clipped => Clip.Count;

    public const double MinScale = PendingPoses.MinScale, MaxScale = PendingPoses.MaxScale;
    public (Vec2 pos, double rot, double scale) Current(PieceNode n) => Poses.Current(n);
    public void RotateSmooth(double deg) => Poses.RotateSmooth(deg);
    public void ScaleSmooth(double factor) => Poses.ScaleSmooth(factor);
    public void SetSelectionTransform(double? rot, double? scale) => Poses.SetSelectionTransform(rot, scale);
    public (Vec2 Centre, double Rot, double Scale)? SelectionPose() => Poses.SelectionPose();
    public void MoveSelectionTo(Vec2 centre) => Poses.MoveSelectionTo(centre);
    public PieceNode? FirstMovable => Poses.FirstMovable;
    public void LiftSelectionTo(double high) => Poses.LiftSelectionTo(high);
    public PieceNode? FirstTiltable => Poses.FirstTiltable;
    public void TiltSelectionTo(double? across, double? along) => Poses.TiltSelectionTo(across, along);
    public void StretchSelectionTo(double? across, double? deep, double? tall = null) => Poses.StretchSelectionTo(across, deep, tall);
    public bool Holding => Hand.Holding;
    public void FormRows(int rows) => Hand.FormRows(rows);
    public const int SimulateAtMost = Carry.SimulateAtMost, SlideAtMost = Carry.SlideAtMost, ShoveAtMost = Carry.ShoveAtMost, SettleBudgetMs = Carry.SettleBudgetMs;

    public static bool IsDie(PieceNode n) => n.IsDie;
    public bool RollDiceAtHand() => Dice.RollAtHand();
    public void RollDicePhysics(List<PieceNode> dice, Vector3 throwVel, bool hop) => Dice.Roll(dice, throwVel, hop);
    public string DiceDebug() => Dice.Debug();

    public bool PaletteDragging => Palette.Dragging;
    public void BeginPaletteDrag(string def, Func<Vector2, bool> overDrawer) => Palette.Begin(def, overDrawer);
    public void EndPaletteDrag(bool drop) => Palette.End(drop);
    public void BeginTakeOut(string layer, string holder, string id, Func<Vector2, bool> overWindow) => Palette.BeginTakeOut(layer, holder, id, overWindow);

    public string? SelectedSheet { get => Sheets.SelectedId; set => Sheets.SelectedId = value; }
    public void SelectSheet(string? id)
    {
        if (id != null) Selection.Set(Array.Empty<string>());
        if (id != null) NamePick.Pick(null);
        Sheets.Select(id);
    }

    public string? PickedName => NamePick.Id;

    public void PickName(string? id)
    {
        if (id != null)
        {
            Selection.Set(Array.Empty<string>());
            Sheets.Select(null);
        }
        NamePick.Pick(id);
    }

    void EditName(KTable.Core.Model.Stroke name)
    {
        SetTool(Tool.Letter);
        if (Tool == Tool.Letter) Letters.Edit(name);
    }
    public string SheetStats() => Sheets.Stats();
    public void FrameAll() => Cam.FrameAll();
    public void FrameSheet(SheetDef sheet) => Cam.FrameSheet(sheet);

    public void Locate(IReadOnlyCollection<PieceInstance> pieces)
    {
        SetSelection(pieces.Select(p => p.Id));
        Cam.FramePieces(pieces);
    }

    public void DeletePieces(IEnumerable<(string Layer, PieceInstance Piece)> pieces) =>
        _c.DoAll(pieces.Select(x => (Command)new DeletePiece { Layer = x.Layer, Id = x.Piece.Id }).ToList());
    public string? CropSheetId => Crop.SheetId;
    public FaceBox CropRect => Crop.Rect;
    public void BeginCrop(string sheetId) => Crop.Begin(sheetId);
    public void SetCropRect(FaceBox r) => Crop.SetRect(r);
    public void ApplyCrop() => Crop.Apply();
    public void CancelCrop() => SetTool(Tool.Select);
    public void CaptureBox() => Router.CaptureBox();

    public Lighting LightNow() => Stage.LightNow();
    public void ApplyLighting(Lighting l) { Stage.ApplyLighting(l); Contours.Due(l); }
    public static Color LightTint(float warmth) => TableStage.LightTint(warmth);
    public void ApplyGrid() => Stage.ApplyGrid();
    public void ApplyWind(Wind w) => Stage.ApplyWind(w);
    PaintConverter _converter = null!;

    double _builtShown = 1;

    public void ApplyBuildingScale()
    {
        if (S.View.Lighting.Building != _builtShown) ApplyScale(S.View.Calibration);
    }

    public void ApplyScale(Calibration c)
    {
        Stage.ApplyScale(c);
        ReliefSurface.ShowScale(c, S.View.BuiltPerMetre ?? 0);
        _builtShown = S.View.Lighting.Building;
        Sheets.Rescaled();
        Contours.Due();
        Lamps.Due();
        Raised.Due();
        _converter.Look();
    }

    public bool Resting { get; private set; }

    bool PointerIsBusy(Vector2 screen) =>
        Router is { Orbiting: true } or { Panning: true } || Input.IsKeyPressed(Key.Space) || Tool == Tool.Transform && Gizmo.At(screen) != Gizmo.Handle.None;

    List<CanvasLayer> _restingLayers = new();

    Func<bool>? _picturesSettled;

    public override void _ExitTree()
    {
        if (GroundTiles.PicturesSettled == _picturesSettled) GroundTiles.PicturesSettled = null;
        Eye.Leave();
        Hover.Release();
        WorldShift.Leave(this);
    }

    public void Rest(bool resting, bool pause = false)
    {
        if (resting) Hover.Clear(Vector2.Zero);
        SetProcessUnhandledInput(!resting);
        if (pause) ProcessMode = resting ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (Resting == resting) return;
        Resting = resting;
        Visible = !resting;
        if (resting) _restingLayers = FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>().Where(l => l.Visible).ToList();
        foreach (var layer in _restingLayers.Where(IsInstanceValid)) layer.Visible = !resting;
        if (!resting) _restingLayers = new();
        Stage.Rest(resting);
        if (resting) { Rig.Cam.ClearCurrent(false); return; }
        Rig.Cam.MakeCurrent();
        if (!WorldShift.Moves(this)) WorldShift.Shifts(this);
        ApplyLighting(LightNow());
        ApplyScale(S.View.Calibration);
        Stage.ApplyGrid();
        Stage.ApplyWind(S.View.Wind);
        Woke?.Invoke();
    }

    public event Action? Woke;

    public bool Lent { get; private set; }

    List<CanvasLayer> _lentLayers = new();

    public void Lend(bool lent)
    {
        if (Lent == lent) return;
        Lent = lent;
        if (lent) _lentLayers = FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>().Where(l => l.Visible).ToList();
        foreach (var layer in _lentLayers.Where(IsInstanceValid)) layer.Visible = !lent;
        if (lent) return;
        _lentLayers = new();
        if (!Resting) Woke?.Invoke();
    }

    public void SetStandIn(bool on, float shade = 0) => Stage.SetStandIn(on, shade);

    public string Board { get => Drawings.Board; set => Drawings.Board = value; }
    public IReadOnlySet<string> HiddenBoards => Drawings.HiddenBoards;
    public IReadOnlySet<string> HiddenSheets => Sheets.Hidden;
    public void ShowSheet(string id, bool shown) => Sheets.Show(id, shown);
    public void ShowBoard(string id, bool shown) => Drawings.ShowBoard(id, shown);
    public string BoardName(string id) => Drawings.BoardName(id);
    public string DrawBoard() => Drawings.DrawBoard();
    public bool BoardShown(string board) => Drawings.BoardShown(board);
    public bool DrawingLocked => Drawings.Locked;
    public bool DrawsSight => Drawings.DrawsSight;
    public bool DrawLockedToSight => Drawings.SightLocked;

    public void DrawOnSight()
    {
        if (!S.IsUmpire) return;
        if (!S.View.Boards.Any(b => b.Sight)) S.Do(SightBoard.Made("x-b" + Guid.NewGuid().ToString("N")[..10]));
        SetTool(Tool.Draw);
    }
    public string SightLineKind => Sighting.LineKind;
    public void SetSightLineKind(string kind) => Sighting.SetLineKind(kind);
    public bool OnDrawBoard(string board) => Drawings.OnDrawBoard(board);
    public int DrawnSurfaces() => Drawings.DrawnSurfaces();
    public int DrawingCount() => Drawings.DrawingCount();
    public void EraseAllDrawings() => Drawings.EraseAll();
    public string ShapeKind { get => Pen.ShapeKind; set => Pen.ShapeKind = value; }
    public Color PenColor { get => Pen.PenColor; set => Pen.PenColor = value; }
    public double PenThickness { get => Pen.PenThickness; set => Pen.PenThickness = value; }
    public float PenOpacity { get => Pen.PenOpacity; set => Pen.PenOpacity = value; }
    public double RubRadius() => Pen.RubRadius();
    public static List<Vec2> ShapePoints(string kind, Vec2 a, Vec2 b) => Polyline.ShapePoints(kind, a, b);

    public static double NiceStep(double span) => RulerTool.NiceStep(span);
    public double RangeMetres { get => Ranges.RangeMetres; set => Ranges.RangeMetres = value; }
    public double CircleReach { get => Pen.CircleReach; set => Pen.CircleReach = value; }
    public double RangeOf(PieceNode n) => Ranges.RangeOf(n);
    public int RangeReadings => Ranges.Readings;

    public SightingDraft? Draft => Sighting.Draft;
    public bool DraftCloseUp => Sighting.CloseUp;
    public void ShowDraft() => Sighting.ShowDraft();
    public void FrameOnDraft() => Sighting.FrameOnDraft();
    public void CancelSighting() => Sighting.Cancel();
    public void EndDraft() => Sighting.End();
    public void RefreshSightingPanel() => Sighting.NotifyChanged();
    public KTable.Client.Prefs.CaptureProfile CaptureProfile() => Sighting.Profile();
    public void TakeCaptureProfile(KTable.Client.Prefs.CaptureProfile p) => Sighting.Take(p);
    public void SetSightingFirstPerson(bool on) => Sighting.SetFirstPerson(on);
    public void SetSightingLens(double degrees) => Sighting.SetLens(degrees);
    public void SetSightingFormat(SightingFormat format) => Sighting.SetFormat(format);
    public void SetSightingRings(int rings) => Sighting.SetRings(rings);
    public void SetSightingViewshed(bool on) => Sighting.SetSurveyed(on);
    public void SetSightingEye(double height) => Sighting.SetEyeHeight(height);
    public void SetSightingWatch(double metres) => Sighting.SetWatch(metres);
    public void SetSightingSharp(double share) => Sighting.SetSharp(share);
    public void SetSightingBlur(double share) => Sighting.SetBlur(share);
    public double SightingEyeHighest => Sighting.EyeHighest;
    public void SetSightingHideText(bool on) => Sighting.SetHideText(on);
    public void FaceSighting(string cardinal) => Sighting.Face(cardinal);
    public void ClearOutline() => Sighting.ClearOutline();
    public int StrokesDrawn => Sighting.StrokesDrawn;
    public int StrokesTakenBack => Sighting.StrokesTakenBack;
    public void UndoStroke() => Sighting.UndoStroke();
    public void RedoStroke() => Sighting.RedoStroke();
    public IEnumerable<PieceInstance> UmpirePiecesIn(SightingShape shape) => Sighting.UmpirePiecesIn(shape);
    public System.Threading.Tasks.Task<Image?> RenderSighting(SightingDraft d, int px) => Sighting.Render(d, px);

    public bool ShowZones { get => Zones.Show; set => Zones.Show = value; }
    public void SyncZones() => Zones.Sync();
    public bool ShowCursors { get => Pointers.Show; set => Pointers.Show = value; }
    public void ShowRemoteCursor(long peer, string name, Vec2 pos) => Pointers.ShowRemote(peer, name, pos);
    public IEnumerable<long> CursorPeers() => Pointers.Peers();
    public void ForgetCursor(long peer) => Pointers.Forget(peer);
    public void CarryLayoutArrived(long carrier, IReadOnlyList<KTable.Server.CarriedPiece> pieces, KTable.Client.Hand.HandAt at, double t) => Motion.LayoutArrived(carrier, pieces, at, t);
    public void CarryPlaceArrived(long carrier, KTable.Client.Hand.HandAt at, double t) => Motion.HandArrived(carrier, at, t);
    public void FlightArrived(long carrier, double t, IReadOnlyList<KTable.Client.Hand.MotionSample> samples) => Motion.FlightArrived(carrier, t, samples);
}
