using System;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

sealed class GizmoPanel : HudPart
{
    public const string Key = "gizmo";
    public readonly FloatPanel Panel;
    SpinBox? _x, _z, _lift, _turn, _tiltX, _tiltY, _size, _wide, _deep, _tall;
    Label? _measured;
    (double? Per, string Sign) _offered;
    double _per = 1;
    string _sign = TableUnit, _words = TableUnits;
    string? _sheetShown, _nameShown;
    bool _syncing;

    const double PlaceStep = 0.01, TurnStep = 0.1, SizeStep = 0.01, LiftStep = 0.01, Farthest = 100000, FullTurn = 360, HalfTurn = 180;
    const double CoarsestStep = 0.1;
    const float FieldWidth = 128;
    const string TableUnit = "u", TableUnits = "table units", TheirMiddle = " · with several pieces, their middle", NothingElse = " · nothing else changes";

    public GizmoPanel(HudContext ctx, IHudShell shell) : base(ctx) => Panel = shell.MakePanel(Key, "Turn / resize");

    SheetDef? SheetPicked() => T.SelectedNodes.Any() || T.SelectedSheet is not { } id ? null : S.View.Sheets.FirstOrDefault(s => s.Id == id);

    Stroke? NamePicked() => T.SelectedNodes.Any() || T.SelectedSheet != null ? null : T.NamePick.Picked;

    (double? Per, string Sign) Offered => (S.View.Calibration.InOneUnit(S.View.Grid), S.View.Calibration.Sign);

    bool InUnits => _sign == TableUnit;

    void TakeMeasure()
    {
        _offered = Offered;
        (_per, _sign, _words) = Cfg.NumbersMeasured && _offered.Per is { } per ? (per, _offered.Sign, S.View.Calibration.MeasureName.ToLowerInvariant()) : (1, TableUnit, TableUnits);
    }

    double Fine(double step) => InUnits ? step : Math.Min(CoarsestStep, Math.Pow(10, Math.Floor(Math.Log10(step * _per))));

    public void Rebuild()
    {
        if (T == null || !Panel.Visible) return;
        TakeMeasure();
        foreach (var c in Panel.Body.GetChildren())
        {
            Panel.Body.RemoveChild(c);
            c.QueueFree();
        }
        _x = _z = _lift = _turn = _tiltX = _tiltY = _size = _wide = _deep = _tall = null;
        _measured = null;
        _sheetShown = null;
        _nameShown = null;
        if (T.SelectionPose() is { } now)
        {
            Panel.Body.AddChild(Numbers(now));
            AddMeasured("piece");
        }
        else if (SheetPicked() is { } sheet) ShowSheet(sheet);
        else if (NamePicked() is { } name) ShowName(name);
        else Panel.Body.AddChild(Hint(T.SelectedNodes.Any() ? "Outside your zone" : "Nothing selected"));
        Panel.Fit();
    }

    void AddMeasured(string what)
    {
        _measured = Hint("");
        _measured.TooltipText = $"How big the {what} is in {(InUnits ? "the scenario's measure" : TableUnits)}";
        _measured.MouseFilter = Control.MouseFilterEnum.Pass;
        (_measured.AutowrapMode, _measured.CustomMinimumSize) = (TextServer.AutowrapMode.Off, Vector2.Zero);
        _measured.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Group));
        foot.AddChild(_measured);
        foot.AddChild(MeasureSwitch());
        Panel.Body.AddChild(foot);
        ShowMeasured();
    }

    PanelContainer MeasureSwitch()
    {
        var cal = S.View.Calibration;
        bool can = _offered.Per != null;
        var tip = can ? "The numbers in " + cal.MeasureName.ToLowerInvariant() : cal.Units == Calibration.GridCells ? "The table has no grid" : "The map has no scale";
        var both = Ui.Segments(new (string, bool, string, Action)[]
        {
            (TableUnit, InUnits, "The numbers in " + TableUnits, () => MeasureIn(false)),
            (cal.Sign, !InUnits, tip, () => MeasureIn(true)),
        });
        both.SizeFlagsHorizontal = Control.SizeFlags.Expand | Control.SizeFlags.ShrinkEnd;
        both.GetChild(0).GetChild<Button>(1).Disabled = !can;
        return both;
    }

    void MeasureIn(bool measured)
    {
        Cfg.NumbersMeasured = measured;
        Cfg.Save();
        Rebuild();
    }

    void ShowSheet(SheetDef sheet)
    {
        _sheetShown = sheet.Id;
        Panel.Body.AddChild(Hint(sheet.Name.Length > 0 ? sheet.Name : sheet.Id));
        var form = Ui.Form(Ui.PanelLabels);
        _x = Place(form, "X", sheet.Pos.X, "Where the sheet's middle lies across the table", v => MoveSheet(s => (new Vec2(v, s.Pos.Z), s.RotDeg, null)));
        _z = Place(form, "Y", sheet.Pos.Z, "Where the sheet's middle lies up the table", v => MoveSheet(s => (new Vec2(s.Pos.X, v), s.RotDeg, null)));
        _turn = Field(form, "Turn", Table.Norm360(sheet.RotDeg), 0, FullTurn, TurnStep, v => MoveSheet(s => (s.Pos, v, null)));
        _turn.Suffix = "°";
        _turn.TooltipText = "Which way the sheet is turned, in degrees clockwise";
        _wide = Length(form, "Size X", sheet.Size.W, (SheetLayer.LeastSide, Farthest, PlaceStep), "How far the sheet lies across, side to side", v => MoveSheet(s => (s.Pos, s.RotDeg, Sized(s, v, null))));
        _deep = Length(form, "Size Y", sheet.Size.H, (SheetLayer.LeastSide, Farthest, PlaceStep), "How far the sheet lies top to bottom", v => MoveSheet(s => (s.Pos, s.RotDeg, Sized(s, null, v))));
        Ui.AlignForm(form);
        Panel.Body.AddChild(form);
        var keep = new CheckBox { Text = "Keep the proportions", ButtonPressed = Cfg.SheetKeepsShape, FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Size X and Size Y change together, so the map is not stretched" };
        keep.Toggled += on => { Cfg.SheetKeepsShape = on; Cfg.Save(); };
        Panel.Body.AddChild(Ui.UnderControls(keep, Ui.PanelLabels));
        var carry = new CheckBox { Text = "With its pieces", ButtonPressed = Cfg.SheetCarries, FocusMode = Control.FocusModeEnum.None,
            TooltipText = "The pieces standing on the sheet move, turn and spread with it, however it is moved" };
        carry.Toggled += on => { Cfg.SheetCarries = on; Cfg.Save(); };
        Panel.Body.AddChild(Ui.UnderControls(carry, Ui.PanelLabels));
        AddMeasured("sheet");
    }

    void ShowName(Stroke name)
    {
        _nameShown = name.Id;
        var names = T.NamePick;
        Panel.Body.AddChild(Hint(name.Text ?? ""));
        var form = Ui.Form(Ui.PanelLabels);
        var centre = names.Box?.Centre ?? name.Points[0];
        _x = Place(form, "X", centre.X, "Where the name's middle lies across the table", v => names.MoveTo(new Vec2(v, _z!.Value / _per)));
        _z = Place(form, "Y", centre.Z, "Where the name's middle lies up the table", v => names.MoveTo(new Vec2(_x.Value / _per, v)));
        _turn = Field(form, "Turn", Table.Norm360(names.TurnOf(name)), 0, FullTurn, TurnStep, names.TurnTo);
        _turn.Suffix = "°";
        _turn.TooltipText = "Which way the name runs, in degrees clockwise";
        _size = Length(form, "Size", names.LetterOf(name), (Stroke.LeastLetter, Stroke.MostLetter, Stroke.LeastLetter), "How tall the letters stand", names.SizeTo);
        Ui.AlignForm(form);
        Panel.Body.AddChild(form);
        AddMeasured("name");
    }

    void SyncName(Stroke name)
    {
        var names = T.NamePick;
        if (names.Box is { } box)
        {
            ShowLength(_x, box.Centre.X);
            ShowLength(_z, box.Centre.Z);
        }
        Show(_turn, Table.Norm360(names.TurnOf(name)));
        ShowLength(_size, names.LetterOf(name));
    }

    void MoveSheet(Func<SheetDef, (Vec2 Pos, double Rot, Size2? Size)> change)
    {
        if (SheetPicked() is not { } sheet) return;
        var to = change(sheet);
        T.Sheets.Move(sheet, to.Pos, to.Rot, to.Size);
    }

    Size2 Sized(SheetDef sheet, double? wide, double? deep)
    {
        if (!Cfg.SheetKeepsShape) return new Size2(wide ?? sheet.Size.W, deep ?? sheet.Size.H);
        double shape = sheet.Size.H / Math.Max(1e-9, sheet.Size.W);
        return wide is { } w ? new Size2(w, Math.Max(SheetLayer.LeastSide, w * shape)) : new Size2(Math.Max(SheetLayer.LeastSide, deep!.Value / Math.Max(1e-9, shape)), deep.Value);
    }

    GridContainer Numbers((Vec2 Centre, double Rot, double Scale) now)
    {
        var form = Ui.Form(Ui.PanelLabels);
        _x = Place(form, "X", now.Centre.X, "Where the selection stands across the map", v => MovePieces(c => new Vec2(v, c.Z)));
        _x.TooltipText += TheirMiddle;
        _z = Place(form, "Y", now.Centre.Z, "Where the selection stands up the map", v => MovePieces(c => new Vec2(c.X, v)));
        _z.TooltipText += TheirMiddle;
        if (T.SelectedNodes.FirstOrDefault(PieceLift.Can) is { } flyer)
        {
            _lift = Length(form, "Z", flyer.Piece.Aloft, (0, PieceInstance.MostAltitude, LiftStep), "How high it flies over the ground under it", T.LiftSelectionTo);
            _lift.TooltipText += " · 0 stands it on the ground";
        }
        _turn = Field(form, "Turn", Table.Norm360(now.Rot), 0, FullTurn, TurnStep, v => T.SetSelectionTransform(v, null));
        _turn.Suffix = "°";
        _turn.TooltipText = "Which way each piece faces, in degrees clockwise";
        if (T.FirstTiltable is { } tilted)
        {
            _tiltX = Field(form, "Tilt X", tilted.Piece.TiltX, -HalfTurn, HalfTurn, TurnStep, v => T.TiltSelectionTo(v, null));
            _tiltX.Suffix = "°";
            _tiltX.TooltipText = "How far each piece leans forward or back, in degrees · 0 stands it level";
            _tiltY = Field(form, "Tilt Y", tilted.Piece.TiltZ, -HalfTurn, HalfTurn, TurnStep, v => T.TiltSelectionTo(null, v));
            _tiltY.Suffix = "°";
            _tiltY.TooltipText = "How far each piece leans to its side, in degrees · 0 stands it level";
        }
        _size = Field(form, "Size", now.Scale, Table.MinScale, Table.MaxScale, Table.MinScale, v => T.SetSelectionTransform(null, v));
        (_size.CustomArrowStep, _size.Prefix) = (SizeStep, "×");
        _size.TooltipText = "Each piece's size against the size its kind has, every side together";
        if (T.FirstMovable is { } first)
        {
            var side = (0.0, Farthest, PlaceStep);
            _wide = Length(form, "Size X", first.Footprint.X, side, "How far each piece lies across, side to side", v => T.StretchSelectionTo(v, null));
            _wide.TooltipText += NothingElse;
            _deep = Length(form, "Size Y", first.Footprint.Y, side, "How far each piece lies front to back", v => T.StretchSelectionTo(null, v));
            _deep.TooltipText += NothingElse;
            if (PieceStretch.HasHeight(first))
            {
                _tall = Length(form, "Size Z", first.Thickness, side, "How tall each piece stands", v => T.StretchSelectionTo(null, null, v));
                _tall.TooltipText += NothingElse;
            }
            BoundSides(first);
        }
        Ui.AlignForm(form);
        return form;
    }

    void MovePieces(Func<Vec2, Vec2> to)
    {
        if (T.SelectionPose() is { } now) T.MoveSelectionTo(to(now.Centre));
    }

    SpinBox Place(GridContainer form, string name, double units, string tip, Action<double> typed) => Length(form, name, units, (-Farthest, Farthest, PlaceStep), tip, typed);

    SpinBox Length(GridContainer form, string name, double units, (double Least, double Most, double Step) of, string tip, Action<double> typed)
    {
        double step = Fine(of.Step);
        var box = Field(form, name, units * _per, OnStep(of.Least, step), of.Most * _per, step, v => typed(v / _per));
        box.Suffix = _sign;
        box.TooltipText = $"{tip}, in {_words}";
        return box;
    }

    double OnStep(double units, double step) => InUnits ? units : Math.Ceiling(units * _per / step) * step;

    SpinBox Field(GridContainer form, string name, double value, double least, double most, double step, Action<double> typed)
    {
        form.AddChild(new Label { Text = name });
        var box = new SpinBox { MinValue = least, MaxValue = most, Step = step, Value = value, CustomMinimumSize = Ui.Px(FieldWidth, 0) };
        box.ValueChanged += v => { if (!_syncing) typed(v); };
        box.GetLineEdit().TextSubmitted += _ => box.GetLineEdit().ReleaseFocus();
        form.AddChild(box);
        return box;
    }

    void BoundSides(PieceNode first)
    {
        Bound(_wide, first.Footprint.X, first.Piece.WideBy);
        Bound(_deep, first.Footprint.Y, first.Piece.DeepBy);
        Bound(_tall, first.Thickness, first.Piece.TallBy);
    }

    void Bound(SpinBox? box, double now, double by)
    {
        if (box == null || !GodotObject.IsInstanceValid(box) || by <= 0) return;
        var (least, most) = PendingPoses.StretchReach(now, by);
        (least, most) = (OnStep(least, box.Step), most * _per);
        _syncing = true;
        if (Math.Abs(box.MinValue - least) > 1e-9) box.MinValue = least;
        if (Math.Abs(box.MaxValue - most) > 1e-9) box.MaxValue = most;
        _syncing = false;
    }

    void ShowMeasured()
    {
        if (_measured == null || !GodotObject.IsInstanceValid(_measured)) return;
        var nodes = T.SelectedNodes.ToList();
        var said = nodes.Count > 1 ? $"{nodes.Count} pieces" : nodes.Count == 1 ? OtherMeasure(nodes[0].Footprint.X, nodes[0].Footprint.Y, PieceStretch.HasHeight(nodes[0]) ? nodes[0].Thickness : null)
            : SheetPicked() is { } sheet ? OtherMeasure(sheet.Size.W, sheet.Size.H) : "";
        bool shown = said.Length > 0;
        if (_measured.Text != said) _measured.Text = said;
        if (_measured.Visible == shown) return;
        _measured.Visible = shown;
        Panel.Fit();
    }

    string OtherMeasure(double across, double deep, double? tall = null) => InUnits ? Fmt.Measured(across, deep, S.View, tall) ?? "" : Fmt.InUnits(across, deep, tall);

    public void Sync()
    {
        if (T == null || !Panel.Visible) return;
        var now = T.SelectionPose();
        var sheet = now == null ? SheetPicked() : null;
        var name = now == null && sheet == null ? NamePicked() : null;
        if (Offered != _offered || (now == null && name == null) != (_size == null) || sheet?.Id != _sheetShown || name?.Id != _nameShown)
        {
            Rebuild();
            return;
        }
        if (sheet != null) SyncSheet(sheet);
        if (name != null) SyncName(name);
        if (now is not { } pose) return;
        ShowLength(_x, pose.Centre.X);
        ShowLength(_z, pose.Centre.Z);
        if (T.SelectedNodes.FirstOrDefault(PieceLift.Can) is { } flyer) ShowLength(_lift, flyer.Piece.Aloft);
        Show(_turn, Table.Norm360(pose.Rot));
        if (T.FirstTiltable is { } tilted)
        {
            Show(_tiltX, tilted.Piece.TiltX);
            Show(_tiltY, tilted.Piece.TiltZ);
        }
        Show(_size, pose.Scale);
        if (T.FirstMovable is { } first)
        {
            BoundSides(first);
            ShowLength(_wide, first.Footprint.X);
            ShowLength(_deep, first.Footprint.Y);
            ShowLength(_tall, first.Thickness);
        }
        ShowMeasured();
    }

    void SyncSheet(SheetDef sheet)
    {
        ShowLength(_x, sheet.Pos.X);
        ShowLength(_z, sheet.Pos.Z);
        Show(_turn, Table.Norm360(sheet.RotDeg));
        ShowLength(_wide, sheet.Size.W);
        ShowLength(_deep, sheet.Size.H);
        ShowMeasured();
    }

    void ShowLength(SpinBox? box, double units) => Show(box, units * _per);

    void Show(SpinBox? box, double value)
    {
        if (box == null || !GodotObject.IsInstanceValid(box) || box.GetLineEdit().HasFocus()) return;
        if (Math.Abs(box.Value - value) < box.Step / 2) return;
        _syncing = true;
        box.Value = value;
        _syncing = false;
    }
}
