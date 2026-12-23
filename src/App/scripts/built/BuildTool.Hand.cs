using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed partial class BuildTool
{
    public BuildHand Hand { get; }

    bool Carried => Doing == BuildPrefs.Things && P.Mode != BuildPrefs.Pick && BuildHand.Carries(P.Block, P.FromCorner);

    public string Chosen => Carried ? Hand.FreshId ?? "" : P.Block;

    const float DragOutPx = 12;
    bool _draggedOut;
    Vector2 _draggedFrom;
    (Vec2 At, ulong When, Input.CursorShape? Shape) _cursor;

    public void Take(bool pressed = false)
    {
        if (!Carried) return;
        Hand.Take(Known(P.Block), Manners.Parse(P.Manner).Lays);
        (_draggedOut, _draggedFrom) = (pressed, Pointer.In(_c.Scene.GetViewport()));
    }

    public Input.CursorShape? Cursor(Vec2? g)
    {
        if (_c.Tool != Tool.Build) return null;
        if (Hand.Holding) return GloveCursors.Closed;
        if (g is not { } at || !(Carried || P.Mode == BuildPrefs.Pick) || !_c.S.CanEdit(Layers.Umpire)) return null;
        if (_cursor.At == at && Time.GetTicksMsec() - _cursor.When < PreviewEveryMs) return _cursor.Shape;
        var (id, part) = Under(at);
        var thing = id == null ? null : _c.S.View.Built.FirstOrDefault(b => b.Id == id);
        IReadOnlyList<int> parts = thing == null ? [] : P.Mode != BuildPrefs.Pick ? Lifting(thing, part) : id == _picked ? PickedParts : [];
        _cursor = (at, Time.GetTicksMsec(), thing != null && BuildHand.Liftable(thing, parts) ? GloveCursors.Open : null);
        return _cursor.Shape;
    }

    void LetGoOfTheTile(Vec2? pointed)
    {
        if (!_draggedOut || Input.IsMouseButtonPressed(MouseButton.Left)) return;
        _draggedOut = false;
        var view = _c.Scene.GetViewport();
        bool overUi = view.GuiGetHoveredControl() is { } over && over.MouseFilter != Control.MouseFilterEnum.Ignore;
        bool dragged = (Pointer.In(view) - _draggedFrom).Length() > Ui.Px(DragOutPx);
        if (Hand.Fresh && dragged && !overUi && pointed is { } at) SetDown(at, Input.IsKeyPressed(Key.Shift), Input.IsKeyPressed(Key.Alt));
    }

    public bool TurnHeld(double degrees) => _c.Tool == Tool.Build && Hand.Turn(degrees);

    void SetDown(Vec2 g, bool again, bool free)
    {
        if (!Ready(g, out var sheet)) return;
        Hand.Follow(g, free);
        if (Hand.Sheet?.Id != sheet.Id || Hand.FreshId is not { } id || Hand.Posed() is not { Parts.Count: > 0 } stood) return;
        double turned = Hand.Turned;
        Pick(null, -1);
        _sheet = sheet;
        Stand(stood);
        _sheet = null;
        Hand.SetDown();
        if (again) Hand.Again(id, Manners.Parse(P.Manner).Lays, turned);
    }

    static IReadOnlyList<int> Lifting(BuiltThing thing, int part) => thing.Kind == BuiltKinds.Building || part < 0 ? [] : Groups.Of(thing, part);

    void PressBuilding(string? best, int bestPart, Vec2 g)
    {
        var thing = best == null ? null : _c.S.View.Built.FirstOrDefault(b => b.Id == best);
        var parts = thing == null ? [] : Lifting(thing, bestPart);
        _pressedPicked = false;
        if (thing == null || !BuildHand.Liftable(thing, parts))
        {
            Pick(null, -1);
            _grabbed = null;
            return;
        }
        if (_picked != best || !PickedParts.SequenceEqual(parts)) Pick(best, parts.Count > 0 ? bestPart : -1);
        _grabbed = _c.S.CanEdit(Layers.Umpire) ? g : null;
    }

    void LetGo()
    {
        var parts = Hand.LiftedParts;
        if (!Hand.Moved || Hand.Posed() is not { } posed)
        {
            Hand.Empty();
            return;
        }
        Hand.SetDown();
        if (parts.Count > 0) Relaid(posed, parts);
        else _c.S.Do(new SetBuilt { Thing = posed });
    }
}
