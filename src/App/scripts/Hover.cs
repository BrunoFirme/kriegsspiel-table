using System;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

sealed class Hover
{
    readonly TableContext _c;
    readonly PointerPress _press;
    readonly PieceLayer _pieces;
    readonly Carry _hand;
    public Hover(TableContext c, PointerPress press, PieceLayer pieces, Carry hand)
    {
        _c = c;
        _press = press;
        _pieces = pieces;
        _hand = hand;
    }

    public event Action<string?, Vector2>? Changed;
    public Func<bool> Resting { get; init; } = () => false;

    public Func<Vec2?, Input.CursorShape?> Built { get; init; } = _ => null;
    public Func<Vector2, bool> Busy { get; init; } = _ => false;

    public PieceNode? Node { get; private set; }
    int _widget;
    double _time;

    public const double StillPointerLooksEvery = 0.1;
    Vector2? _lookedAt;
    double _sinceLook;

    public void Update(Vector2 screen, double delta)
    {
        if (_press.LeftDown || _hand.Holding || Resting())
        {
            _lookedAt = null;
            Point(_hand.Holding ? GloveCursors.Closed : Built(null) ?? Input.CursorShape.Arrow);
            if (Node != null)
            {
                Leave(Node);
                Node = null;
                _widget = 0;
                Changed?.Invoke(null, screen);
            }
            return;
        }
        _sinceLook += delta;
        if (screen != _lookedAt || _sinceLook >= StillPointerLooksEvery)
        {
            _lookedAt = screen;
            _sinceLook = 0;
            if (Look(screen)) return;
        }
        if (Node == null) return;
        if (!GodotObject.IsInstanceValid(Node))
        {
            Node = null;
            _widget = 0;
            Point(Input.CursorShape.Arrow);
            Changed?.Invoke(null, screen);
            return;
        }
        _time += delta;
        if (_time > 0.45 && _time - delta <= 0.45)
        {
            var tip = _widget > 0 && _widget <= Node.Piece.Widgets.Count ? Node.Piece.Widgets[_widget - 1].Tooltip : null;
            Changed?.Invoke(tip is { Length: > 0 } ? tip : Node.HoverText(), screen);
        }
    }

    bool Look(Vector2 screen)
    {
        var g = _pieces.Pointed(screen);
        var hit = g != null ? _pieces.Pick(g.Value, interactiveOnly: false, screen: screen) : null;
        int wi = hit != null && g != null && _c.S.CanTouch(hit.Layer, hit.Piece) ? hit.WidgetUnder(screen)?.index ?? 0 : 0;
        Point(g is { } at && hit != null ? Over(hit, wi, at, screen) : Built(g) ?? Input.CursorShape.Arrow);
        if (hit == Node && wi == _widget) return false;
        if (Node != null && Node != hit) Leave(Node);
        Node = hit;
        _widget = wi;
        _time = 0;
        hit?.SetWidgetHover(wi);
        hit?.SetHovered(true);
        LightCarrier(hit);
        Changed?.Invoke(null, screen);
        return true;
    }

    public void Clear(Vector2 screen)
    {
        _lookedAt = null;
        Point(Input.CursorShape.Arrow);
        if (Node == null) return;
        Leave(Node);
        Node = null;
        _widget = 0;
        Changed?.Invoke(null, screen);
    }

    PieceNode? _carrier;

    void LightCarrier(PieceNode? rider)
    {
        var carrier = rider != null && _c.Settings.HoverLightsCarrier
            ? _pieces.Nodes.FirstOrDefault(n => n != rider && n.Layer == rider.Layer && n.Piece.Attached.Contains(rider.Piece.Id)) : null;
        if (carrier == _carrier) return;
        if (_carrier != null && GodotObject.IsInstanceValid(_carrier) && _carrier != Node) _carrier.SetHovered(false);
        _carrier = carrier;
        carrier?.SetHovered(true);
    }

    void Leave(PieceNode n)
    {
        LightCarrier(null);
        if (!GodotObject.IsInstanceValid(n)) return;
        n.SetWidgetHover(0);
        n.SetHovered(false);
    }

    Input.CursorShape _shape = Input.CursorShape.Arrow;

    public Input.CursorShape Pointer => _shape;

    public void Release() => Point(Input.CursorShape.Arrow);

    public bool Movable => Node is { } n && GodotObject.IsInstanceValid(n) && !n.Piece.Locked && _c.S.CanTouch(n.Layer, n.Piece);

    Input.CursorShape Over(PieceNode hit, int widget, Vec2 at, Vector2 screen)
    {
        if (widget > 0 && widget <= hit.Piece.Widgets.Count)
            return hit.Piece.Widgets[widget - 1].Kind == "input" ? Input.CursorShape.Ibeam : Input.CursorShape.PointingHand;
        if (_c.Tool is not (Tool.Select or Tool.Transform or Tool.Range or Tool.Formation) || Busy(screen)) return Input.CursorShape.Arrow;
        var taken = _c.LayerInteractive(hit.Layer) && !hit.Piece.NotInteractable ? hit : _pieces.Pick(at, screen: screen);
        if (taken == null) return Input.CursorShape.Arrow;
        var face = SelectTool.FaceItem(_c.S, taken, taken.FacePoint(screen) ?? at, screen);
        if (face != null && !face.StartsWith(SelectTool.NoteItem)) return Input.CursorShape.PointingHand;
        if (!_c.S.CanTouch(taken.Layer, taken.Piece)) return Input.CursorShape.Arrow;
        if (!taken.Piece.Locked) return GloveCursors.Open;
        return IsTheBoard(taken) ? Input.CursorShape.Arrow : GloveCursors.Pinned;
    }

    const float BoardFillsOfView = 1 / 3f;

    bool IsTheBoard(PieceNode n)
    {
        var view = n.GetViewport().GetVisibleRect().Size;
        return Mathf.Min(n.Footprint.X, n.Footprint.Y) * _c.Rig.PixelsPerUnitAt(n.GlobalPosition) > Mathf.Min(view.X, view.Y) * BoardFillsOfView;
    }

    void Point(Input.CursorShape shape)
    {
        if (shape == _shape) return;
        _shape = shape;
        GloveCursors.Fit();
        Input.SetDefaultCursorShape(shape);
    }
}
