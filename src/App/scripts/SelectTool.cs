using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class SelectTool
{
    readonly TableContext _c;
    readonly PointerPress _press;
    readonly SheetLayer _sheets;
    readonly PieceLayer _pieces;
    readonly Selection _selection;
    readonly Carry _hand;
    readonly NameEditor _names;
    readonly PieceActions _actions;
    readonly NamePick _namePick;
    public SelectTool(TableContext c, PointerPress press, SheetLayer sheets, PieceLayer pieces, Selection selection, Carry hand, NameEditor names, PieceActions actions, NamePick namePick)
    {
        _c = c;
        _press = press;
        _sheets = sheets;
        _pieces = pieces;
        _selection = selection;
        _hand = hand;
        _names = names;
        _actions = actions;
        _namePick = namePick;
    }

    public bool Dragging { get; private set; }
    public bool BoxSelecting { get; private set; }
    Vector3 _dragStartWorld;
    readonly Dictionary<string, Vec2> _dragOrigin = new();
    Vec2 _sheetDragOrigin;
    string? _pressedInGroup;
    (PieceNode node, string what, Vec2 g, bool toggle, bool still)? _onFace;

    Session S => _c.S;

    bool MapOpen => _c.Settings is { LeftOpen: true, LeftPage: "map" };

    public void Reset()
    {
        Dragging = false;
        BoxSelecting = false;
        _onFace = null;
    }

    public void Press(InputEventMouseButton mb, Vec2 g)
    {
        var hit = _pieces.Pick(g, screen: mb.Position);
        if (hit != null && PressOnFace(hit, mb, g)) return;
        if (hit == null && _names.Node != null) _names.End(commit: true);
        if (hit != null)
        {
            PressPiece(mb, g, hit);
            if (!_hand.Holding && _dragOrigin.ContainsKey(hit.Piece.Id)) _hand.Lift(g);
            return;
        }
        if (!mb.ShiftPressed && PressName(mb, g)) return;
        if (S.IsUmpire && !mb.ShiftPressed && _sheets.Selected is { } sn && !sn.Def.Locked && sn.ContainsWorld(Coords.ToWorld(g)) && (!mb.AltPressed || _sheets.TopAt(g) == sn))
        {
            if (MapOpen)
            {
                _dragStartWorld = Coords.ToWorld(g);
                _sheetDragOrigin = sn.Def.Pos;
                _dragOrigin.Clear();
                return;
            }
            _c.Say("A sheet moves while Map is open; here a drag picks pieces");
        }
        if (!mb.ShiftPressed)
        {
            _selection.Set(Array.Empty<string>());
            _namePick.Pick(null);
        }
        if (mb.AltPressed && S.IsUmpire)
        {
            _sheets.Select(_sheets.TopAt(g)?.Def.Id);
            return;
        }
        BoxSelecting = true;
    }

    bool PressName(InputEventMouseButton mb, Vec2 g)
    {
        if (_namePick.GripAt(mb.Position, g) is var grip and not NameGrip.None)
        {
            if (mb.DoubleClick && grip == NameGrip.Body && _namePick.Picked is { } open) _namePick.Edit(open);
            else _namePick.Grip(grip, g, mb.Position);
            return true;
        }
        if (!mb.DoubleClick || _namePick.Under(g) is not { } twice) return false;
        _namePick.Edit(twice);
        return true;
    }

    public const string NameLine = "Drag the name to move it, a corner to size it, the round knob to turn it · Q and E turn it, = and − size it, arrows nudge it · double-click or Enter edits it · Delete rubs it out";

    void ClickedTheGround(InputEventMouseButton mb, Vec2? g)
    {
        if (!S.IsUmpire || mb.ShiftPressed || g == null) return;
        if (_namePick.Under(g.Value) is { } name)
        {
            _sheets.Select(null);
            _namePick.Pick(name.Id);
            if (_c.Tool == Tool.Select) _c.Say(NameLine);
            return;
        }
        var free = MapOpen && _sheets.TopAt(g.Value) is { Def.Locked: false } top ? top.Def.Id : null;
        if (free != _sheets.SelectedId) _sheets.Select(free);
    }

    public void SelectAlike(PieceNode like, bool add)
    {
        var cam = _c.Rig.Cam;
        var seen = cam.GetViewport().GetVisibleRect();
        _selection.SetGroup(_pieces.Nodes.Where(n => n.Layer == like.Layer && n.Piece.Def == like.Piece.Def && _c.LayerInteractive(n.Layer)
            && !cam.IsPositionBehind(n.GlobalPosition) && seen.HasPoint(cam.UnprojectPosition(n.GlobalPosition))).Select(n => n.Piece.Id), add);
    }

    bool PressOnFace(PieceNode hit, InputEventMouseButton mb, Vec2 g)
    {
        var f = hit.FacePoint(mb.Position) ?? g;
        var names = _names;
        if (names.Node != null)
        {
            bool again = hit == names.Node && names.NotePart is { } part && hit.NotePartAt(f) == part;
            names.End(commit: true);
            if (again) return true;
        }
        if (FaceItem(hit, f, mb.Position) is not { } what) return false;
        if (what.StartsWith('w') && int.TryParse(what.AsSpan(1), out var wi)) hit.FlashWidget(wi);
        _onFace = (hit, what, g, mb.ShiftPressed || mb.CtrlPressed, mb.CtrlPressed);
        return true;
    }

    public const string NoteItem = "note";

    string? FaceItem(PieceNode hit, Vec2 f, Vector2 screen) => FaceItem(S, hit, f, screen);

    public static string? FaceItem(Session s, PieceNode hit, Vec2 f, Vector2 screen)
    {
        bool mine = s.CanTouch(hit.Layer, hit.Piece);
        if (mine && hit.WidgetUnder(screen) is { } wh) return "w" + wh.index;
        if (mine && hit.PanelAt(f) is { } panel) return "u:" + panel.Id;
        if (mine && hit.NotePartAt(f) is { } part) return part ? NoteItem + " body" : NoteItem + " title";
        if (hit.CardButtonAt(f) is { } cb) return $"c:{cb.name}:{cb.value}";
        if (mine && hit.PageButtonAt(f) is { } page) return $"page:{page}";
        return null;
    }

    void ClickOnFace(PieceNode hit, string what, Vector2 screen, Vec2 g)
    {
        if (!GodotObject.IsInstanceValid(hit)) return;
        var f = hit.FacePoint(screen) ?? g;
        if (FaceItem(hit, f, screen) != what) return;
        if (S.CanTouch(hit.Layer, hit.Piece) && hit.WidgetUnder(screen) is { } wh)
        {
            if (wh.widget.Kind == "input") { _names.BeginWidget(hit, wh.index, wh.widget); return; }
            _actions.PressWidget(hit, wh.index, wh.widget);
            return;
        }
        if (S.CanTouch(hit.Layer, hit.Piece) && hit.PanelAt(f) is { } panel) { hit.PressPanel(panel); return; }
        if (S.CanTouch(hit.Layer, hit.Piece) && hit.NotePartAt(f) is { } part) { _names.BeginNote(hit, part); return; }
        if (hit.CardButtonAt(f) is { } cb) { S.Do(new SetCounter { Layer = hit.Layer, Id = hit.Piece.Id, Name = cb.name, Value = cb.value }); return; }
        if (S.CanTouch(hit.Layer, hit.Piece) && hit.PageButtonAt(f) is { } page) S.Do(new SetState { Layer = hit.Layer, Id = hit.Piece.Id, State = page });
    }

    void PressPiece(InputEventMouseButton mb, Vec2 g, PieceNode hit) => PressPiece(mb.ShiftPressed || mb.CtrlPressed, mb.CtrlPressed, g, hit);

    void PressPiece(bool toggle, bool still, Vec2 g, PieceNode hit)
    {
        var selected = _selection.Ids;
        if (toggle) _selection.Toggle(hit);
        else if (!selected.Contains(hit.Piece.Id)) _selection.Set(new[] { hit.Piece.Id });
        else if (selected.Count > 1) _pressedInGroup = hit.Piece.Id;
        if (_sheets.SelectedId != null) _sheets.Select(null);
        _dragStartWorld = Coords.ToWorld(g);
        _dragOrigin.Clear();
        if (still) return;
        foreach (var n in _selection.Movable) _dragOrigin[n.Piece.Id] = n.Piece.Pos;
        if (hit.Piece.Locked) _c.Say($"{(hit.Piece.Label is { Length: > 0 } nm ? nm : "That piece")} is pinned down · the Turn / resize tool still moves it · right-click → Unlock to let it go.");
    }

    public void Motion(InputEventMouseMotion mm, Vec2? g)
    {
        var pressPos = _press.Pos;
        if (_namePick.Gripping)
        {
            if (g != null) _namePick.GripTo(g.Value, mm.Position, mm.ShiftPressed, mm.CtrlPressed);
            return;
        }
        if (BoxSelecting) { _c.NotifyScreenRect(new Rect2(pressPos, mm.Position - pressPos).Abs()); return; }
        if (g == null) return;
        if (!Dragging && (mm.Position - pressPos).Length() < Ui.Pxf(4)) return;
        if (_onFace is { } of)
        {
            _onFace = null;
            if (!GodotObject.IsInstanceValid(of.node)) return;
            PressPiece(of.toggle, of.still, of.g, of.node);
        }
        Dragging = true;
        var delta = Coords.ToWorld(g.Value) - _dragStartWorld;
        if (_dragOrigin.Count == 0 && _sheets.Selected is { } sn && !sn.Def.Locked)
        {
            _sheets.Dragged = true;
            var np = _sheets.SnapTo(sn, Coords.FromWorld(Coords.ToWorld(_sheetDragOrigin) + delta), free: mm.AltPressed);
            sn.Position = Coords.ToWorld(np, sn.Def.Z * SheetNode.ZStep);
            bool met = _sheets.SnappedAcross != null || _sheets.SnappedUp != null;
            _c.Say(mm.AltPressed ? "Placing freely" : met ? "Edge to edge · hold Alt to place freely" : "Edges snap to the other sheets when close · hold Alt to place freely");
            return;
        }
        if (_dragOrigin.Count == 0) return;
        _hand.Start(Coords.FromWorld(_dragStartWorld));
        var d0 = (g.Value - Coords.FromWorld(_dragStartWorld)).Length;
        _c.Say($"Moving: {Fmt.Distance(d0, S.View)}");
    }

    public void Release(InputEventMouseButton mb, Vec2? g)
    {
        var narrowTo = _pressedInGroup;
        _pressedInGroup = null;
        if (_namePick.Gripping)
        {
            _namePick.End(lay: true);
            return;
        }
        if (_onFace is { } of)
        {
            _onFace = null;
            if (Dragging || g == null || !GodotObject.IsInstanceValid(of.node)) return;
            if (of.toggle && of.what.StartsWith(NoteItem)) PressPiece(true, of.still, of.g, of.node);
            else ClickOnFace(of.node, of.what, mb.Position, g.Value);
            return;
        }
        if (BoxSelecting)
        {
            BoxSelecting = false;
            _c.NotifyScreenRect(null);
            var pressPos = _press.Pos;
            var r = new Rect2(pressPos, mb.Position - pressPos).Abs();
            if (r.Size.Length() > Ui.Pxf(6))
            {
                var cam = _c.Rig.Cam;
                var ids =
                    _pieces.Nodes.Where(n => _c.LayerInteractive(n.Layer) && n.Piece is { NotBoxSelected: false, NotInteractable: false, Locked: false })
                    .Where(n => !cam.IsPositionBehind(n.GlobalPosition) && r.HasPoint(cam.UnprojectPosition(n.GlobalPosition)))
                    .Select(n => n.Piece.Id);
                _selection.SetGroup(ids, add: mb.ShiftPressed);
            }
            else ClickedTheGround(mb, g);
            return;
        }
        if (!Dragging)
        {
            if (_hand.Holding) _hand.Drop();
            if (narrowTo != null && !mb.ShiftPressed && !mb.CtrlPressed && _selection.Ids.Contains(narrowTo)) _selection.Set(new[] { narrowTo });
            return;
        }
        Dragging = false;
        if (_dragOrigin.Count == 0 && _sheets.Selected is { } sn)
        {
            _sheets.SendDragged(sn);
            return;
        }
        if (_hand.Holding) _hand.Drop();
        if (g != null && _dragOrigin.Count > 0)
        {
            var moved = (g.Value - Coords.FromWorld(_dragStartWorld)).Length;
            _c.Say($"Moved {Fmt.Distance(moved, S.View)}");
        }
    }

    public void FinishSheetDrag()
    {
        _namePick.End(lay: true);
        if (Dragging && _dragOrigin.Count == 0 && _sheets.Selected is { } sn && !sn.Def.Locked)
            _sheets.SendDragged(sn);
    }

    public void Forget()
    {
        Dragging = BoxSelecting = false;
        _sheets.Dragged = false;
        _dragOrigin.Clear();
        _pressedInGroup = null;
        _onFace = null;
    }
}
