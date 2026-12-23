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
    const ulong WheelRestMs = 350;

    public BuildHand Hand { get; }

    bool Carried => Doing == BuildPrefs.Things && P.Mode != BuildPrefs.Pick && BuildHand.Carries(P.Block, P.FromCorner);

    bool _armed;
    Func<Vector2, bool>? _overWindow;
    ulong _wheeled;
    (Vec2 At, ulong When, Input.CursorShape? Shape) _cursor;

    public Func<bool> TileHeld { get; set; } = () => Input.IsMouseButtonPressed(MouseButton.Left);

    public bool Placing => _armed && Carried;

    public bool DraggingOut => _overWindow != null;

    public string Chosen => !Carried || _armed || DraggingOut ? P.Block : "";

    int Lays => Manners.Parse(P.Manner).Lays;

    public void Choose()
    {
        Hand.Empty();
        (_armed, _overWindow) = (Carried, null);
        Told();
    }

    public void DragOut(Func<Vector2, bool> overWindow)
    {
        Hand.Empty();
        (_armed, _overWindow) = (false, Carried ? overWindow : null);
        if (_c.Tool == Tool.Build) _c.Say(Hint());
    }

    public void DragOver(Vec2? ground, bool overWindow, bool free)
    {
        if (_overWindow == null) return;
        if (overWindow || ground is not { } g)
        {
            Hand.Unplace();
            return;
        }
        if (!Hand.Fresh) Hand.Take(Known(P.Block), Lays);
        Hand.Follow(g, free);
    }

    public void DragEnd(bool drop)
    {
        var view = _c.Scene.GetViewport();
        DragEnd(drop, _c.Rig == null ? null : _c.Ground(Pointer.In(view)), Input.IsKeyPressed(Key.Shift), Input.IsKeyPressed(Key.Alt));
    }

    public void DragEnd(bool drop, Vec2? at, bool again, bool free)
    {
        if (_overWindow == null) return;
        _overWindow = null;
        if (drop && Hand.Fresh && at is { } g) SetDown(g, free);
        Hand.Empty();
        _armed = drop && again && Carried;
        Told();
    }

    void Told()
    {
        PickChanged?.Invoke();
        if (_c.Tool == Tool.Build) _c.Say(Hint());
    }

    void Tiles()
    {
        if (_overWindow is not { } over) return;
        var mouse = Pointer.In(_c.Scene.GetViewport());
        if (!TileHeld()) DragEnd(!over(mouse));
        else DragOver(_c.Rig == null ? null : _c.Ground(mouse), over(mouse), Input.IsKeyPressed(Key.Alt));
    }

    void PlaceAt(Vec2 g, bool again, bool free)
    {
        Hand.Take(Known(P.Block), Lays);
        bool stood = SetDown(g, free);
        Hand.Empty();
        _armed = (again || !stood) && Carried;
        Told();
    }

    bool SetDown(Vec2 g, bool free)
    {
        if (!Ready(g, out var sheet)) return false;
        Hand.Follow(g, free);
        if (Hand.Sheet?.Id != sheet.Id || !Hand.Fresh || Hand.Posed() is not { Parts.Count: > 0 } stood) return false;
        Pick(null, -1);
        _sheet = sheet;
        Stand(stood);
        _sheet = null;
        Hand.SetDown();
        return true;
    }

    public Input.CursorShape? Cursor(Vec2? g)
    {
        if (_c.Tool != Tool.Build) return null;
        if (Hand.Holding && !Hand.InPlace) return GloveCursors.Closed;
        if (g is not { } at || !(Carried || P.Mode == BuildPrefs.Pick) || !_c.S.CanEdit(Layers.Umpire)) return null;
        if (_cursor.At == at && Time.GetTicksMsec() - _cursor.When < PreviewEveryMs) return _cursor.Shape;
        _cursor = (at, Time.GetTicksMsec(), Liftable(at) != null ? GloveCursors.Open : null);
        return _cursor.Shape;
    }

    (BuiltThing Thing, IReadOnlyList<int> Parts, SheetDef Sheet)? Liftable(Vec2 at)
    {
        var (id, part) = Under(Aimed(at));
        if (id == null || _c.S.View.Built.FirstOrDefault(b => b.Id == id) is not { } thing || SheetOf(thing.Sheet) is not { } sheet) return null;
        IReadOnlyList<int> parts = P.Mode != BuildPrefs.Pick ? Lifting(thing, part) : id == _picked ? PickedParts : [];
        return BuildHand.Liftable(thing, parts) ? (thing, parts, sheet) : null;
    }

    public bool TurnHeld(double degrees) => _c.Tool == Tool.Build && Hand.Turn(degrees);

    public bool WheelTurn(Vec2? g, double degrees)
    {
        if (_c.Tool != Tool.Build) return false;
        if (!Hand.Holding)
        {
            if (g is not { } at || !(Carried || P.Mode == BuildPrefs.Pick) || !_c.S.CanEdit(Layers.Umpire) || Liftable(at) is not var (thing, parts, sheet)) return false;
            if (thing.Id != _picked && !_c.Settings.WheelTurnsHovered) return false;
            if (!Hand.Lift(thing, parts, sheet, at, inPlace: true)) return false;
        }
        _wheeled = Time.GetTicksMsec();
        if (g is { } heard) _c.Sound.Turned(Coords.ToWorld(heard, _c.SheetsTop));
        Hand.Turn(degrees);
        _c.Say(WheelLine);
        return true;
    }

    public const string WheelLine = "The wheel turns 10° a notch · Ctrl 2° · Shift ½° · Alt+wheel zooms";

    void Wheeled()
    {
        if (Hand.InPlace && Time.GetTicksMsec() - _wheeled >= WheelRestMs) LetGo();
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
