using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

public partial class PieceNode : Node3D
{
    public string Layer { get; private set; } = "";
    public PieceInstance Piece { get; private set; } = null!;
    public PieceDef? Def { get; private set; }
    public bool Ghost { get; private set; }
    public bool PrintingOnly { get; private set; }
    public Vector2 Footprint { get; private set; } = Vector2.One;
    public Vector2 FootprintCentre { get; private set; }
    public Vector2 GroundCentre => Piece.Lying(FootprintCentre.X, FootprintCentre.Y) is var (x, z) ? new Vector2((float)x, (float)z) : default;
    public string Shape { get; private set; } = "box";
    internal (int x, int z)? Cell;

    Session _s = null!;
    internal TableSounds? Sounds;
    MeshInstance3D? _sel, _model, _body, _addOn;
    StandardMaterial3D? _modelMat;
    StandardMaterial3D? _sideMat;
    ShaderMaterial? _selMat;
    float _thickness = 0.2f;
    Color _layerTint = Colors.White;
    int _shownState = -1;
    string? _shownPicture;
    string? _shownDef;
    string? _shownTint;
    string? _texPackage, _texRel;
    int _texSize;
    bool _texLoaded;
    Quaternion _modelRest = Quaternion.Identity;
    Vector3 _modelRestPos;
    const float CutoutFraction = 0.2f;

    readonly PieceWidgets _widgets;
    PieceReach? _reach;
    readonly PieceUi _plates;
    readonly PieceLines _lines;
    readonly PieceDecals _decals;
    readonly PiecePrints _prints;
    readonly NoteFace _note;
    readonly PieceAura _aura;
    public PieceStretch Stretch { get; } = new();

    public PieceNode()
    {
        _widgets = new PieceWidgets(this);
        _plates = new PieceUi(this);
        _lines = new PieceLines(this);
        _decals = new PieceDecals(this);
        _prints = new PiecePrints(this);
        _note = new NoteFace(this);
        _aura = new PieceAura(this);
        Fit = new GroundFit(this);
    }

    internal Session Session => _s;
    internal MeshInstance3D? Model => _model;
    internal MeshInstance3D? AddOn => _addOn;
    internal MeshInstance3D? SelectionMesh => _sel;
    internal MeshInstance3D? HoleCoverMesh => _aura.Cover;
    public GroundFit Fit { get; }
    public bool FollowsGround => Def is { FollowsGround: true } && ShowsModel && !IsDie && !IsPart && !Ghost;
    public bool LiesDown => FollowsGround && !Piece.FaceDown && !Piece.HasTilt;

    public static PieceNode Create(Session s, string layer, PieceInstance p, bool ghost = false, Color? layerTint = null, bool lettered = true, bool printingOnly = false, bool partsOnly = false)
    {
        var n = new PieceNode { _s = s, Layer = layer, Piece = p, Ghost = ghost, _layerTint = layerTint ?? Colors.White, Lettered = lettered, PrintingOnly = printingOnly, PartsOnly = partsOnly };
        n.Build();
        n.SyncHighlight();
        return n;
    }

    PieceStateDef? CurState => Def != null && Piece.State >= 0 && Piece.State < Def.States.Count ? Def.States[Piece.State] : null;

    public bool ShowsModel => (CurState?.Kind ?? Def?.Kind) == "model";

    PieceArt Art => _s.Art;

    readonly List<(MeshInstance3D node, int surface)> _edgeSlots = new();
    Color _edgeColor = Colors.Transparent;

    void PaintEdges(Color c)
    {
        _edgeColor = c;
        _sideMat = Art.Edge(c);
        foreach (var (node, surface) in _edgeSlots)
            if (IsInstanceValid(node))
            {
                if (surface < 0) node.MaterialOverride = _sideMat;
                else node.SetSurfaceOverrideMaterial(surface, _sideMat);
            }
    }

    StandardMaterial3D Print(bool scissor)
    {
        var (pkg, rel, size) = TexKey();
        return Art.Print(pkg, rel, size, PrintTint(), scissor);
    }

    void Build()
    {
        Def = _s.Def(Piece.Def);
        var worn = WornModel;
        var shown = worn ?? Def;
        var shownKind = worn?.Kind ?? CurState?.Kind ?? Def?.Kind;
        var size = shown?.Size ?? new Size2(1.5, 0.75);
        if (worn == null && CurState?.Size is { } ss) size = ss;
        float w = (float)(size.W * Piece.Scale * Piece.WideBy), h = (float)(size.H * Piece.Scale * Piece.DeepBy);
        Footprint = new Vector2(w, h);
        FootprintCentre = Vector2.Zero;
        Stretch.Built = (Piece.Scale, Piece.WideBy, Piece.DeepBy, Piece.TallBy);
        _thickness = (float)(PieceDef.Thick(ShownThickness(worn) ?? shown?.Thickness ?? 0.2, Piece.Scale) * Piece.TallBy);
        Shape = worn?.Shape ?? CurState?.Shape ?? Def?.Shape ?? "box";
        if (Shape == "box" && shownKind != "model" && Def?.ModuleType == null && !IsEffect && TexKey() is { pkg: not null } k && _s.Assets.Mask(k.pkg, k.rel!, k.size) is { } mk && mk.TransparentFraction > 0.01f)
            Shape = mk.TransparentFraction > CutoutFraction ? "alpha" : "rounded";
        (_shownState, _shownDef, _shownPicture, _shownTint, _shownNoShadow) = (Piece.State, Piece.Def, Piece.Picture, Piece.TintOverride, Piece.NoShadow);
        var tint = Tint();

        if (PartsOnly) { BuildCarried(); return; }
        if (IsEffect) { Shape = Def!.Effect != null ? "box" : "circle"; BuildEffect(); }
        else if (PrintingOnly) { if (shownKind != "model") LoadTexture(); }
        else if (Piece.WebMesh == "") BuildPolygon();
        else if (Piece.WebMesh is { Length: > 0 } web)
            BuildMesh(KTable.Core.Protocol.UploadAsset.ReliefPackage, web, KTable.Core.Protocol.UploadAsset.ReliefPackage, Piece.WebTexture, null, w, h, tint);
        else if (shownKind == "model" && CrowdPiece.LookOf(Piece, Def) is { } look) AddChild(_model = CrowdFigures.Model(look, (float)Piece.Scale, !PieceShadow.None(this)));
        else if (shownKind == "model" && CurrentMesh() is { } meshHash)
        {
            BuildModel(meshHash, w, h, tint);
            if (Def?.Effect != null) BuildEffect();
        }
        else if (Shape == "alpha")
            BuildCutout(tint);
        else
            BuildPolygon();
        if (!PrintingOnly && !IsEffect && Def is { Kind: not "model" } && KTable.Client.StateLooks.AddOnOf(Def, Piece.State) is { Mesh: { } addOn } shapes) BuildAddOn(addOn, shapes, tint);

        BuildLiveText();
        BuildParts();
        PieceLights.Build(this);
        PieceShadow.Cast(this);
        _shownFaceDown = Piece.FaceDown;
        Refresh(Piece);
    }

    public bool Lettered { get; private set; } = true;

    public void LetterForPicture(bool on)
    {
        _widgets.ForPicture(on);
        _prints.ForPicture(on);
        _note.ForPicture(on);
    }

    public void SetLettered(bool on)
    {
        if (on == Lettered) return;
        Lettered = on;
        SyncWidgets(force: true);
        _prints.Sync();
        if (!on) return;
        if (_selected) SetMaskLayer(true);
        if (_hovered) SetAuraLayer(SelectionAura.HoverLayer, true);
    }

    internal PieceReach Reach => _reach ??= new PieceReach(this);
    public float LetteringRange() => Reach.Range();

    internal PieceLook Look => _s.Art.Look;

    public int LetteringWeight => 2 + Piece.Widgets.Count;

    public float BodyRange() => Mathf.Clamp(Mathf.Max(Footprint.X, Footprint.Y) * 80f, 30f, 1500f);

    FarSides? _far;

    void AddFarQuads()
    {
        var (pkg, rel, size) = TexKey();
        var (face, under, underTurn) = Art.FarFaces(Shape, Footprint, SamePrintUnderside);
        _far = new FarSides(this, BodyRange(), face, Art.Print(pkg, rel, size, PrintTint(), scissor: true, oneSided: true), _thickness, under, BackPrint(scissor: true, oneSided: true), underTurn);
        ShowFarSide();
    }

    void ShowFarSide() => _far?.Show(Piece.FaceDown, fromUnderToo: _flipping || Placed || Piece.HasTilt || Piece.Flies || Piece.Y > 0);

    public bool ScriptDrawingShows => Piece.State == Piece.DrawnOnState;

    public void SyncWidgets(bool force = false)
    {
        SyncUi(force);
        _widgets.Sync(force);
        _prints.Sync();
        _decals.Sync(force);
        _note.Sync(force);
    }

    public void SyncUi(bool force = false) => _plates.Sync(force);
    public void PanelChanged(KTable.Core.Protocol.Command c) => _plates.Changed(c);
    public (string Id, Control Control, Vector2 Pixel)? PanelAt(Vec2 point) => _flipping ? null : _plates.ControlAt(Coords.ToLocal(point, Piece.Pos, Piece.RotDeg));
    public void PressPanel((string Id, Control Control, Vector2 Pixel) at) => _plates.Press(at.Id, at.Control, at.Pixel);

    public void SyncLines() => _lines.Sync();

    public int DrawnWidgets => _widgets.Drawn;

    public void SetWidgetHover(int index) => _widgets.SetHover(index);

    public void FlashWidget(int index) => _widgets.Flash(index);

    public void SetWidgetText(int index, string text, bool selected) { _widgets.SetEditText(index, text, selected); SyncWidgets(force: true); }
    public void ClearWidgetText()
    {
        if (!_widgets.Editing) return;
        _widgets.ClearEditText();
        SyncWidgets(force: true);
    }

    public (int index, Widget widget)? WidgetAt(Vec2 point) => _flipping ? null : _widgets.At(Coords.ToLocal(point, Piece.Pos, Piece.RotDeg));

    public (int index, Widget widget, float t)? WidgetAlong(Vector3 origin, Vector3 dir)
    {
        if (_flipping) return null;
        var inv = GlobalTransform.AffineInverse();
        return _widgets.Along(inv * origin, inv.Basis * dir);
    }

    public (int index, Widget widget)? WidgetUnder(Vector2 screen)
    {
        var cam = GetViewport()?.GetCamera3D();
        return cam != null && WidgetAlong(cam.ProjectRayOrigin(screen), cam.ProjectRayNormal(screen)) is { } w ? (w.index, w.widget) : null;
    }

    public bool? NotePartAt(Vec2 point) => _flipping ? null : _note.PartAt(Coords.ToLocal(point, Piece.Pos, Piece.RotDeg));

    public string NoteLine(bool body) => _note.Line(body);

    public void SetNoteText(bool body, string text, bool selected) => _note.SetEditing(body, text, selected);

    public void ClearNoteText() => _note.StopEditing();

    public Vec2? FacePoint(Vector2 screen)
    {
        var cam = GetViewport()?.GetCamera3D();
        if (cam == null) return null;
        var o = cam.ProjectRayOrigin(screen);
        var d = cam.ProjectRayNormal(screen);
        var up = Up;
        var face = Position + up * ((Piece.FaceDown ? 0 : _thickness) + (Piece.FaceDown ? FaceInk.Below : 0.006f));
        float facing = d.Dot(up);
        if (Mathf.Abs(facing) < 1e-5f) return null;
        float t = (face - o).Dot(up) / facing;
        if (t < 0) return null;
        var level = _tilt.Inverse() * (o + d * t - Position);
        return Coords.FromWorld(Position + new Vector3(level.X, 0, level.Z));
    }

    Color Tint() => Spoken ? Colors.Transparent : Coords.ParseColor(Piece.TintOverride ?? CurState?.Tint ?? Def?.Tint, Colors.White) * _layerTint;
    Color SideColor() => (Tint() * 0.82f) with { A = Tint().A };
    Color PrintTint() => PieceArt.PictureTint(Def != null && KTable.Client.StateLooks.TintsPicturesOf(Def, Piece.State), Spoken, Tint(), _layerTint);

    (string? pkg, string? rel, int size) TexKey()
    {
        if (Spoken || Piece.WebMesh == "") return (null, null, 0);
        if (Piece.FacePicture is { } fp && !Piece.FaceDown && KTable.Client.PieceFiles.DecalFile(_s.View, _s.Store, fp, Piece.Def) is { } own)
            return (own.Package, own.Path, Assets.PieceTexSize(Mathf.Max(Footprint.X, Footprint.Y)));
        var pack = _s.PackOfDef(PictureDefId);
        var img = CurrentImage();
        if (pack == null || img == null || !pack.Assets.TryGetValue(img, out var a)) return (null, null, 0);
        return (pack.Id, a.File, Assets.PieceTexSize(Mathf.Max(Footprint.X, Footprint.Y)));
    }

    public float Thickness => _thickness;
    public float ModelTop => _plates.ModelTop;
    public float BaseY(PieceInstance p) => BaseAt(p.Pos, p.RotDeg, p.Y, p.Stack);

    float BaseAt(Vec2 pos, double rotDeg, double y, int stack)
    {
        float ground = GroundUnder(pos, rotDeg);
        return Clearance(FeltGap) + (y > 0 ? Math.Max((float)y, ground) : ground + stack * (_thickness + Clearance(StackGap)));
    }

    const float FeltGap = 0.03f, StackGap = 0.01f, HeldAbove = 0.05f;

    public float StackRise(int stack) => stack * (_thickness + Clearance(StackGap));
    float Clearance(float tableUnits) => LifeSize ? tableUnits * (float)Piece.Scale : tableUnits;

    public float LandingY(Vec2 pos, double rotDeg, double storedY) => RestAt(pos, rotDeg, storedY, 0).Y;

    Basis _tilt = Basis.Identity;
    public Vector3 Up => _tilt * Vector3.Up;
    public bool Tilted => _tilt != Basis.Identity;
    public float Heading => IsDie ? Rotation.Y : _poseYaw;
    public Func<PieceNode, Vec2, double, double, int, Resting?>? Seating;

    Resting RestAt(Vec2 pos, double rotDeg, double y, int stack) =>
        Piece.Flies && !IsPart && !IsDie ? new Resting(BaseAt(pos, rotDeg, 0, 0) + (float)Piece.Aloft, Vector3.Up)
            : Seating?.Invoke(this, pos, rotDeg, y, stack) ?? new Resting(BaseAt(pos, rotDeg, y, stack), Vector3.Up);

    static Basis TiltTo(Vector3 up) => up.IsEqualApprox(Vector3.Up) ? Basis.Identity : new Basis(ArcTo(Vector3.Up, up.Normalized()));

    void Rest(Vec2 pos, double rotDeg, double y, int stack)
    {
        if (IsPart) { Transform = PartRest(); return; }
        var (baseY, up, onGround) = RestAt(pos, rotDeg, y, stack);
        var euler = Pose(rotDeg);
        _tilt = TiltTo(up);
        baseY += PartsBelow;
        Transform = Piece.HasTilt ? TiltedRest(_tilt, pos, baseY) : new Transform3D(_tilt * Basis.FromEuler(euler), Coords.ToWorld(pos, baseY) + Up * LiftY);
        Fit.Fit(onGround);
    }

    public Quaternion RestingTurn(Vec2 pos, double rotDeg, double storedY)
    {
        var up = RestAt(pos, rotDeg, storedY, 0).Up;
        return new Quaternion((TiltTo(up) * PoseBasis(Coords.Yaw(rotDeg), Piece.FaceDown ? Mathf.Pi : 0)).Orthonormalized());
    }

    float GroundUnder(Vec2 pos, double rotDeg) => _s.Ground is { Any: true } g ? (float)g.Under(MiddleAt(pos, rotDeg), rotDeg, Footprint.X, Footprint.Y) : 0;

    public float RestY => BaseY(Piece) - Clearance(FeltGap);

    public void Resettle()
    {
        if (IsPart) return;
        if (IsDie) { Position = Coords.ToWorld(Piece.Pos, BaseY(Piece)); return; }
        if (_flipping || Placed || Held) return;
        Fit.Stale();
        Rest(Piece.Pos, Piece.RotDeg, Piece.Y, Piece.Stack);
    }
    public float TopY => PartsTop(Piece.HasTilt ? TiltedTop : (Position + Up * (Piece.FaceDown ? 0 : _thickness)).Y);

    public float TopAt(Vector3 world)
    {
        if (!Tilted) return TopY;
        var up = Up;
        var top = Position + up * (Piece.FaceDown ? 0 : _thickness);
        return top.Y - (up.X * (world.X - top.X) + up.Z * (world.Z - top.Z)) / Mathf.Max(0.2f, up.Y);
    }

    string PictureDefId => Piece.Picture is { Length: > 0 } pic && _s.Def(pic) != null ? pic : Piece.Def;
    PieceDef? PictureDef => Piece.Picture is { Length: > 0 } pic ? _s.Def(pic) ?? Def : Def;

    string? CurrentImage()
    {
        if (PictureDef is { } other && !ReferenceEquals(other, Def)) return other.Image ?? other.Texture;
        if (Def == null) return null;
        if (CurState is { } st && (st.Image ?? st.Texture) is { } si) return si;
        return Def.Image ?? Def.Texture;
    }

    string? CurrentMesh() => WornModel?.Mesh ?? CurState?.Mesh ?? Def?.Mesh;

    PieceDef? WornModel => PictureDef is { Kind: "model", Mesh.Length: > 0 } worn && !ReferenceEquals(worn, Def) ? worn : null;

    string? CurrentBack() => PictureDef is { } other && !ReferenceEquals(other, Def) ? other.Back
        : CurState is { } st && Piece.State > 0 ? st.Back : Def?.Back;

    bool SamePrintUnderside => CurrentBack() is not { } back || back == CurrentImage();

    void BuildPolygon()
    {
        var face = Print(scissor: true);
        _body = new MeshInstance3D
        {
            Mesh = Art.Slab(Shape, Footprint.X, Footprint.Y, _thickness, SamePrintUnderside),
            VisibilityRangeEnd = BodyRange(),
        };
        _body.SetSurfaceOverrideMaterial(0, face);
        _body.SetSurfaceOverrideMaterial(2, BackMat(scissor: false));
        AddChild(_body);
        _edgeSlots.Add((_body, 1));
        PaintEdges(SideColor());
        AddFarQuads();
        LoadTexture();
    }

    void BuildCutout(Color tint)
    {
        float t = _thickness;
        var faceMat = Print(scissor: true);
        AddChild(new MeshInstance3D
        {
            Mesh = Art.Plane(Footprint), Position = new Vector3(0, t, 0),
            MaterialOverride = faceMat, VisibilityRangeEnd = BodyRange(),
        });
        AddFarQuads();
        var (outline, mask, picture) = CutoutShape();
        _wallsPending = mask == null && outline == null;
        var walls = outline != null ? Art.PictureWalls(outline, Footprint.X, Footprint.Y, t) : mask != null ? Art.Walls(picture!, mask, Footprint.X, Footprint.Y, t) : null;
        if (walls != null)
        {
            var node = new MeshInstance3D { Mesh = walls, VisibilityRangeEnd = BodyRange(), MaterialOverride = outline != null ? faceMat : null };
            AddChild(node);
            if (outline == null) _edgeSlots.Add((node, -1));
        }
        PaintEdges(SideColor());
        bool same = SamePrintUnderside;
        AddChild(new MeshInstance3D { Mesh = Art.Plane(Footprint, flip: same), RotationDegrees = same ? Vector3.Zero : new Vector3(0, 0, 180), Position = new Vector3(0, 0, 0),
            MaterialOverride = BackMat(scissor: true, oneSided: true), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _aura.CutOut();
        LoadTexture();
    }

    bool _wallsPending;

    internal AlphaMask? PictureMask => _texPackage != null ? _s.Assets.Mask(_texPackage, _texRel!, _texSize) : null;

    internal (List<List<Vec2>>? outline, AlphaMask? mask, string? picture) CutoutShape() =>
        TexKey() is (string pkg, var rel, var size) ? (Outlined, _s.Assets.Mask(pkg, rel!, size), $"{pkg}|{rel}|{size}") : (Outlined, null, null);

    List<List<Vec2>>? Outlined => Piece.Picture != null || WornModel != null ? null : CurState?.Image != null ? CurState.Outline : Def?.Outline;

    internal static ArrayMesh? SilhouetteWalls(AlphaMask mask, float w, float h, float t) => PieceArt.SilhouetteWalls(mask, w, h, t);

    void LoadTexture()
    {
        var (pkg, rel, size) = TexKey();
        if (pkg == null) return;
        _texPackage = pkg;
        _texRel = rel;
        _texSize = size;
        var tex = _s.Assets.Texture(pkg, rel!, t => { if (IsInstanceValid(this)) ApplyTexture(t); }, maxSize: size);
        if (tex != null) ApplyTexture(tex);
    }

    void ApplyTexture(Texture2D t)
    {
        _texLoaded = true;
        if (_selMat != null) SelectionRing.Picture(_selMat, t, _aura.CoverTexture);
        _aura.CoverHoles(_thickness, Art.Plane(Footprint));
        if (!ShowsModel && _texPackage != null && _s.Assets.Mask(_texPackage, _texRel!, _texSize) is { } mk
            && (Shape == "box" ? Def?.ModuleType == null && mk.TransparentFraction > 0.01f : Shape == "alpha" && _wallsPending))
            Callable.From(Rebuild).CallDeferred();
    }

    void Bumps(string pack, string file, params StandardMaterial3D[] mats) => Dress(pack, file, mats, (m, t) => { m.NormalEnabled = true; m.NormalTexture = t; });

    void Dress(string pack, string file, IReadOnlyList<StandardMaterial3D> mats, Action<StandardMaterial3D, Texture2D> wear)
    {
        var tex = _s.Assets.Texture(pack, file, t => { if (IsInstanceValid(this)) foreach (var m in mats) wear(m, t); }, maxSize: 2048);
        if (tex != null) foreach (var m in mats) wear(m, tex);
    }

    void BuildModel(string meshHash, float w, float h, Color tint)
    {
        var pack = _s.PackOfDef(PictureDefId)!;
        if (!pack.Assets.TryGetValue(meshHash, out var ma)) return;
        var texHash = WornModel?.Texture ?? CurState?.Texture ?? Def!.Texture;
        string? texFile = texHash != null && pack.Assets.TryGetValue(texHash, out var ta) ? ta.File : null;
        string? normalFile = Def!.Normal != null && pack.Assets.TryGetValue(Def.Normal, out var na) ? na.File : null;
        var finish = WornModel == null ? KTable.Client.StateLooks.FinishOf(Def, Piece.State) : null;
        BuildMesh(pack.Id, ma.File, pack.Id, texFile, normalFile, w, h, tint, finish != null && pack.Assets.TryGetValue(finish, out var fa) ? fa.File : null);
    }

    void BuildMesh(string meshPack, string meshFile, string texPack, string? texFile, string? normalFile, float w, float h, Color tint, string? finishFile = null)
    {
        bool die = Def!.Tags.Contains("die");
        StandardMaterial3D Body(Color c) => die
            ? new StandardMaterial3D { AlbedoColor = c, Roughness = 0.32f, Metallic = 0f, MetallicSpecular = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Back,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic }
            : new StandardMaterial3D { AlbedoColor = c, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Transparency = PieceArt.SeeThrough(c) ? BaseMaterial3D.TransparencyEnum.Alpha
                : BaseMaterial3D.TransparencyEnum.AlphaScissor };
        var mat = _modelMat = Body(tint);
        var untinted = Body(_layerTint);
        if (!die)
        {
            PieceFinish.Apply(mat, Def!);
            PieceFinish.Apply(untinted, Def!);
        }
        var shadow = PieceShadow.None(this) ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        _model = new MeshInstance3D { RotationDegrees = new Vector3(0, 180, 0), CastShadow = shadow };
        AddChild(_model);
        var worn = new List<StandardMaterial3D> { mat, untinted };
        if (texFile != null)
        {
            var tex = _s.Assets.Texture(texPack, texFile, t => { if (IsInstanceValid(this)) foreach (var m in worn) m.AlbedoTexture = t; }, maxSize: die ? 1024 : 2048);
            if (tex != null) mat.AlbedoTexture = untinted.AlbedoTexture = tex;
        }
        if (normalFile != null) Bumps(meshPack, normalFile, mat, untinted);
        if (finishFile != null && !die) Dress(texPack, finishFile, worn, PieceFinish.Painted);
        var model = _model;
        _s.Assets.EnsureFile(meshPack, meshFile, () =>
        {
            if (!IsInstanceValid(this)) return;
            var mesh = ModelCache.Get(_s.Assets.Abs(meshPack, meshFile));
            if (mesh == null) return;
            model.Mesh = mesh;
            var drawn = new Dictionary<(bool, SurfaceDraw), StandardMaterial3D>();
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var (tinted, draw) = die ? (s == 0, SurfaceDraw.Plain) : ObjLoader.Surface(mesh, s);
                var basis = tinted ? mat : untinted;
                if (draw != SurfaceDraw.Plain && !drawn.TryGetValue((tinted, draw), out var own))
                {
                    drawn[(tinted, draw)] = own = PieceArt.Drawn(basis, draw);
                    worn.Add(own);
                    if (normalFile != null) Bumps(meshPack, normalFile, own);
                }
                model.SetSurfaceOverrideMaterial(s, draw == SurfaceDraw.Plain ? basis : drawn[(tinted, draw)]);
            }
            if (!die && (mesh.SurfaceGetFormat(0) & Mesh.ArrayFormat.FormatColor) != 0) foreach (var m in worn) { m.VertexColorUseAsAlbedo = true; m.VertexColorIsSrgb = true; }
            var aabb = mesh.GetAabb();
            float sx = aabb.Size.X > 0 ? w / aabb.Size.X : 1, sz = aabb.Size.Z > 0 ? h / aabb.Size.Z : 1;
            float sy = Stretch.Upright(sx, sz, die ? null : Def?.HeightScale, Piece);
            model.Scale = FinishGrain.Fitted(worn, new Vector3(sx, sy, sz));
            _plates.ModelTop = aabb.Size.Y * sy;
            if (Piece.Ui.Count > 0) SyncUi(force: true);
            if (Piece.Widgets.Count > 0) SyncWidgets(force: true);
            if (IsDie)
            {
                var verts = Enumerable.Range(0, mesh.GetSurfaceCount()).SelectMany(s => mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array());
                _hull = verts.Select(vv => vv * model.Scale).ToArray();
                _meshReady = true;
                ApplyFace(Piece.ShownFace);
            }
            else
            {
                float below = (float)Math.Clamp((Def?.Below ?? 0) * Piece.Scale * Piece.TallBy, 0, aabb.Size.Y * sy);
                model.Position = new Vector3(0, -aabb.Position.Y * sy - below, 0);
                _thickness = aabb.Size.Y * sy - below;
                _modelRest = model.Quaternion;
                _modelRestPos = model.Position;
                var (mx, mz) = _s.Store.MeshMiddle(_s.Assets.Abs(meshPack, meshFile));
                CentreOn(new Vector2((float)mx * w, (float)mz * h));
                if ((FollowsGround || Piece.FaceDown) && IsInsideTree()) Resettle();
            }
        });
    }

    void CentreOn(Vector2 centre)
    {
        if (centre.IsEqualApprox(FootprintCentre)) return;
        FootprintCentre = centre;
        if (_sel != null) _sel.Position = _sel.Position with { X = centre.X, Z = centre.Y };
        if (IsInsideTree() && _s.Ground is { Any: true }) Resettle();
    }

    void BuildAddOn(string meshHash, KTable.Client.StateLooks.AddOn shapes, Color tint)
    {
        if (_s.PackOfDef(Piece.Def) is not { } pack || !pack.Assets.TryGetValue(meshHash, out var ma)) return;
        var mat = new StandardMaterial3D { AlbedoColor = tint, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor };
        var worn = new List<StandardMaterial3D> { mat };
        var node = _addOn = new MeshInstance3D { MaterialOverride = mat, Scale = new Vector3(1, (float)Piece.TallBy, 1) * (float)Piece.Scale, VisibilityRangeEnd = BodyRange() };
        AddChild(node);
        if (shapes.Texture is { } texHash && pack.Assets.TryGetValue(texHash, out var ta))
        {
            var tex = _s.Assets.Texture(pack.Id, ta.File, t => { if (IsInstanceValid(this)) foreach (var m in worn) m.AlbedoTexture = t; }, maxSize: 2048);
            if (tex != null) mat.AlbedoTexture = tex;
        }
        if (shapes.Finish is { } finishHash && pack.Assets.TryGetValue(finishHash, out var fa)) Dress(pack.Id, fa.File, worn, PieceFinish.Painted);
        _s.Assets.EnsureFile(pack.Id, ma.File, () =>
        {
            if (!IsInstanceValid(this) || !IsInstanceValid(node)) return;
            if (ModelCache.Get(_s.Assets.Abs(pack.Id, ma.File)) is { } mesh) PieceArt.Wear(node, mesh, mat, worn, (float)Piece.Scale);
        });
    }

    static Quaternion ArcTo(Vector3 from, Vector3 to)
    {
        var d = from.Dot(to);
        if (d > 0.9999f) return Quaternion.Identity;
        if (d < -0.9999f) return new Quaternion(Vector3.Right, Mathf.Pi);
        return new Quaternion(from.Cross(to).Normalized(), Mathf.Acos(Mathf.Clamp(d, -1, 1)));
    }

    public void Refresh(PieceInstance p)
    {
        if (IsDie) { RefreshDie(p); return; }
        bool rebuild = p.State != _shownState || p.Picture != _shownPicture || p.TintOverride != _shownTint || p.Def != _shownDef || p.NoShadow != _shownNoShadow || LooksChanged(p);
        Piece = p;
        if (rebuild || EffectSwitched) { Rebuild(); return; }
        SyncWidgets();
        SyncLines();
        SyncHighlight();
        if (!Placed) Scale = Stretch.Shown = Vector3.One;
        if (!_flipping && !Placed) Rest(p.Pos, p.RotDeg, p.Y, p.Stack);
        var edge = SideColor();
        if (_edgeSlots.Count > 0 && edge != _edgeColor) PaintEdges(edge);
        ShowFarSide();

        SyncSide();
    }

    public static string TextOf(PieceInstance p, TextLineDef t) => (p.Text.TryGetValue(t.Name, out var v) ? v : t.Default).Trim();
    internal bool Boxy => Shape is "box" or "rounded" && Def?.Kind != "model";

    public string HoverText()
    {
        var parts = new List<string>();
        var title = Piece.Label is { Length: > 0 } lb ? lb : Def?.Name ?? Piece.Def;
        if (IsDie && Def is { States.Count: > 0 } die) title += ": " + die.States[Math.Clamp(Piece.State, 0, die.States.Count - 1)].Name;
        if (NoteCard.Is(Def)) title = NoteFace.Told(title);
        parts.Add(title);
        if (NoteCard.Is(Def)) parts.AddRange(new[] { _note.Line(body: false), _note.Line(body: true) }.Select(NoteFace.Told).Where(l => l.Length > 0 && l != title));
        else if (Piece.Text.GetValueOrDefault("Name") is { Length: > 0 } nm && nm != title) parts.Add(nm);
        foreach (var (k, v) in Piece.Text) if (!NoteCard.Is(Def) && k != "Name" && v.Length > 0) parts.Add($"{k}: {v}");
        if (Def != null) foreach (var c in Def.Counters) parts.Add($"{c.Name} {Piece.Counters.GetValueOrDefault(c.Name, c.Default)}");
        if (Def != null && Def.States.Count > 1 && Def.States[Math.Clamp(Piece.State, 0, Def.States.Count - 1)].Name is { Length: > 0 } st
            && !double.TryParse(st, out _)
            && !System.Text.RegularExpressions.Regex.IsMatch(st.Trim(), @"^(state|look)\s*\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            && !string.Equals(st, title, StringComparison.OrdinalIgnoreCase))
            parts.Add(st);
        if (Piece.Note is { Length: > 0 } note && NoteFace.Told(note) is { Length: > 0 } said && !parts.Contains(said)) parts.Add(said);
        if (Piece.Stowed is { Count: > 0 } held) parts.Add($"holds {held.Count}");
        return string.Join("\n", parts);
    }

    void Rebuild()
    {
        bool selected = _selected, hovered = _hovered;
        _hovered = false;
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
        _sel = _model = _body = _addOn = _lit = null;
        _aura.Forget();
        _far = null;
        _litColor = null;
        _selMat = null;
        _sideMat = null;
        _modelMat = null;
        _edgeSlots.Clear();
        _edgeColor = Colors.Transparent;
        _backMat = null;
        _flipGen++;
        _flipping = false;
        _widgets.Forget();
        _note.Forget();
        _plates.Forget();
        _lines.Forget();
        _prints.Forget();
        _decals.Forget();
        Fit.Forget();
        _hull = null;
        _meshReady = false;
        _spinning = false;
        _animGen++;
        ResetEffect();
        _built = false;
        Scale = Vector3.One;
        Build();
        SyncHighlight();
        if (selected) SetSelected(true);
        if (hovered) SetHovered(true);
    }

    public void Preview(Vec2 pos, double rotDeg, double scale, float? y = null)
    {
        _tilt = Basis.Identity;
        Position = Coords.ToWorld(pos, (y ?? RestAt(pos, rotDeg, Piece.Y, Piece.Stack).Y + Clearance(HeldAbove)) + LiftY + PartsBelow);
        Turn(PoseBasis(Pose(rotDeg)));
        Scale = Stretch.Shown * (float)(scale / Math.Max(1e-6, Stretch.Built.Scale));
    }

    bool _selected;

    public void SetSelected(bool on)
    {
        _selected = on;
        RefreshSelectionLook();
        SetMaskLayer(on);
    }

    public void RefreshSelectionLook()
    {
        bool ringed = _selected && (Look.FlatSelection || IsEffect);
        if (ringed == (_sel != null)) return;
        _sel?.QueueFree();
        (_sel, _selMat) = (null, null);
        if (!ringed) return;
        var (mesh, mat, halo) = Ring(new Color(1, 0.93f, 0.5f));
        var at = new Vector3(FootprintCentre.X, halo ? -0.015f : Fit.High, FootprintCentre.Y);
        _sel = new MeshInstance3D { Mesh = mesh, Position = at, MaterialOverride = _selMat = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.LiveOnlyLayer };
        AddChild(_sel);
    }

    (Mesh mesh, ShaderMaterial mat, bool halo) Ring(Color c)
    {
        float pad = Mathf.Clamp(Footprint.Length() * 0.035f, 0.04f, 0.3f);
        var mat = SelectionRing.Material(c);
        if (Shape == "alpha" && !ShowsModel)
            return (SelectionRing.Halo(mat, c, Footprint, pad, _texPackage != null ? _s.Assets.Texture(_texPackage, _texRel!, null, maxSize: _texSize) : null, _aura.CoverTexture), mat, true);
        return (SelectionRing.Bands(ShowsModel ? "box" : Shape, Footprint, ShowsModel ? 0.006f : _thickness + 0.004f), mat, false);
    }

    public bool Ringed => _selected;

    public bool Masked => Visuals.Under(this).Any(vi => vi != _sel && (vi.Layers & SelectionAura.MaskLayer) != 0);

    void SetMaskLayer(bool on) => SetAuraLayer(SelectionAura.MaskLayer, on);

    bool _hovered;

    public bool Hovered => _hovered;

    public void SetHovered(bool on)
    {
        if (on == _hovered) return;
        _hovered = on;
        SetAuraLayer(SelectionAura.HoverLayer, on);
        _prints.Sync();
    }

    void SetAuraLayer(uint layer, bool on) => _aura.Set(layer, on);

    public bool Contains(Vec2 point) => ContainsAt(point, Piece.Pos, Piece.RotDeg);

    public bool ContainsAt(Vec2 point, Vec2 at, double rotDeg)
    {
        var l = Coords.ToLocal(point, at, rotDeg);
        return ContainsLocal(l) || PartsContain(l);
    }

    bool ContainsLocal(Vector2 l)
    {
        l -= GroundCentre;
        if (Piece.HasTilt) return InsideTilted(l);
        if (!KTable.Client.Geometry.PieceShapes.Inside(Shape, Footprint.X, Footprint.Y, new System.Numerics.Vector2(l.X, l.Y))) return false;
        switch (Shape)
        {
            case "alpha":
                if (_texPackage == null) return true;
                var m = _s.Assets.Mask(_texPackage, _texRel!, _texSize);
                if (m == null) return true;
                float u = Piece.FaceDown ? 0.5f - l.X / Footprint.X : l.X / Footprint.X + 0.5f, v = l.Y / Footprint.Y + 0.5f, e = 1.5f / AlphaMask.N;
                return m.At(u, v) || m.At(u + e, v) || m.At(u - e, v) || m.At(u, v + e) || m.At(u, v - e);
            default:
                return true;
        }
    }
}

public static class ModelCache
{
    static readonly Dictionary<string, ArrayMesh?> Cache = new();
    public static ArrayMesh? Get(string path)
    {
        if (Cache.TryGetValue(path, out var m)) return m;
        Cache[path] = m = ObjLoader.Load(path);
        if (m != null) MeshTops.Warm(m);
        return m;
    }

    public static string? PathOf(Mesh mesh) => Cache.FirstOrDefault(kept => kept.Value == mesh).Key;
}
