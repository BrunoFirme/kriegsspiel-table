using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

internal sealed partial class EffectKnob : Control
{
    const int Side = 15, Dark = 9, Light = 7;

    public Action<Vector2, bool>? Dragged;
    public Action? Dropped;
    public bool Upright;
    bool _held;

    public EffectKnob()
    {
        CustomMinimumSize = Ui.Px(Side, Side);
        Size = Ui.Px(Side, Side);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Move;
    }

    public bool Held => _held;

    public void PutAt(Vector2 screen) => GlobalPosition = screen - Size / 2;

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } press)
        {
            _held = press.Pressed;
            if (!_held) Dropped?.Invoke();
            QueueRedraw();
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion move && _held)
        {
            Dragged?.Invoke(move.GlobalPosition, move.ShiftPressed || Upright);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        var middle = Size / 2;
        float dark = Ui.Px(Dark), light = Ui.Px(Light);
        DrawRect(new Rect2(middle - Vector2.One * dark / 2, Vector2.One * dark), new Color(0, 0, 0, 0.75f));
        DrawRect(new Rect2(middle - Vector2.One * light / 2, Vector2.One * light), _held ? Ui.Accent : Ui.Ink);
    }
}

internal sealed partial class EffectHandles : Control
{
    const float GuideWide = 1.5f, Dash = 5;
    static readonly Color Guide = new(0.08f, 0.07f, 0.05f, 0.8f);

    sealed record Dot(string Id, Vec3 At, bool Upright, Action<EffectLayerDef, Vec3> Put);

    readonly PieceStudio _s;
    readonly Dictionary<string, EffectKnob> _knobs = new();
    readonly Dictionary<string, Vec3> _moved = new();
    string _shownFor = "";

    public EffectHandles(PieceStudio s)
    {
        _s = s;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    internal IReadOnlyCollection<string> Shown => _knobs.Keys;

    internal EffectKnob? Knob(string id) => _knobs.GetValueOrDefault(id);

    EffectLayerDef? Picked(out PieceNode? node, out EffectDef? effect)
    {
        (node, effect) = (null, null);
        if (_s.Gone || _s.View != "table" || _s.Sel is not { Effect: { Layered: true, Layers: { } layers } e } sel) return null;
        var pick = _s.EffectPick;
        if (pick.Def != sel.Id || pick.Child >= 0 || pick.Layer < 0 || pick.Layer >= layers.Count || layers[pick.Layer].Hidden) return null;
        if (_s.Paper.Instance(sel) is not { } placed || _s.T.Pieces.NodeOf(Layers.Umpire, placed.Id) is not { } shown) return null;
        (node, effect) = (shown, e);
        return layers[pick.Layer];
    }

    static Vec3 Turned(Vec3 v, double degrees)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vec3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
    }

    static IEnumerable<Dot> Dots(EffectLayerDef l)
    {
        static double Wide(double v) => Math.Max(Math.Abs(v), 0.01);
        if (l.Line is { } line)
        {
            yield return new("from", line.From, false, (x, v) => x.Line!.From = v);
            yield return new("to", line.To, false, (x, v) => x.Line!.To = v);
        }
        else if (l.Surface is { } s)
        {
            double tall = s.Shape == SurfaceDef.Dome ? 0.5 : 1;
            yield return new("at", s.At, false, (x, v) => x.Surface!.At = v);
            yield return new("size", s.At + Turned(new Vec3(s.Size.X / 2, 0, s.Size.Z / 2), s.Facing), false, (x, v) =>
            {
                var across = Turned(v - x.Surface!.At, -x.Surface.Facing);
                x.Surface.Size = new Vec3(Wide(across.X) * 2, x.Surface.Size.Y, Wide(across.Z) * 2);
            });
            if (s.Shape != SurfaceDef.Disc)
                yield return new("top", s.At + new Vec3(0, s.Size.Y * tall, 0), true, (x, v) => x.Surface!.Size = x.Surface.Size with { Y = Wide(v.Y - x.Surface.At.Y) / tall });
        }
        else if (l.Light is { } light) yield return new("at", light.At, false, (x, v) => x.Light!.At = v);
        else if (l.Flight is { } f)
        {
            yield return new("from", f.From, false, (x, v) => x.Flight!.From = v);
            yield return new("to", f.To, false, (x, v) => x.Flight!.To = v);
            yield return new("spread", f.To + new Vec3(f.ToBox.X, 0, f.ToBox.Z), false,
                (x, v) => x.Flight!.ToBox = new Vec3(Math.Abs(v.X - x.Flight.To.X), x.Flight.ToBox.Y, Math.Abs(v.Z - x.Flight.To.Z)));
        }
        else if (l.Particles is { } p)
        {
            yield return new("at", p.At, false, (x, v) => x.Particles!.At = v);
            yield return new("box", p.At + new Vec3(p.Box.X, 0, p.Box.Z), false,
                (x, v) => x.Particles!.Box = new Vec3(Math.Abs(v.X - x.Particles.At.X), x.Particles.Box.Y, Math.Abs(v.Z - x.Particles.At.Z)));
        }
    }

    static Vector3 Scales(EffectDef e, PieceNode node)
    {
        var k = LayeredEffect.Sizes(e, node.Footprint.X, node.Footprint.Y);
        return new Vector3(k.X, k.Y, k.Z);
    }

    static Vector3 Global(PieceNode node, Vector3 k, Vec3 v) => node.GlobalTransform * new Vector3((float)v.X * k.X, (float)v.Y * k.Y, (float)v.Z * k.Z);

    Vector2 OnScreen(PieceNode node, Vector3 k, Vec3 v) => _s.T.Rig.Screen(WorldShift.ToTable(Global(node, k, v)));

    public override void _Process(double delta)
    {
        var layer = Picked(out var node, out var effect);
        string key = layer == null ? "" : _s.Sel!.Id + "/" + _s.EffectPick.Layer + "/" + layer.Type;
        if (key != _shownFor)
        {
            foreach (var knob in _knobs.Values) knob.QueueFree();
            _knobs.Clear();
            _moved.Clear();
            _shownFor = key;
        }
        if (layer == null || node == null || effect == null)
        {
            QueueRedraw();
            return;
        }
        var k = Scales(effect, node);
        foreach (var dot in Dots(layer))
        {
            if (!_knobs.TryGetValue(dot.Id, out var knob))
            {
                string id = dot.Id;
                knob = new EffectKnob { Upright = dot.Upright, TooltipText = dot.Upright ? "Drag to raise or lower it" : "Drag to move it · Shift raises or lowers it" };
                knob.Dragged = (mouse, lift) => Drag(id, mouse, lift);
                knob.Dropped = () => Drop(id);
                AddChild(knob);
                _knobs[id] = knob;
            }
            var at = _moved.GetValueOrDefault(dot.Id, dot.At);
            knob.Visible = !_s.T.Rig.Behind(WorldShift.ToTable(Global(node, k, at)));
            knob.PutAt(OnScreen(node, k, at));
        }
        QueueRedraw();
    }

    void Drag(string id, Vector2 mouse, bool lift)
    {
        if (Picked(out var node, out var effect) is not { } layer || node == null || effect == null || Dots(layer).FirstOrDefault(d => d.Id == id) is not { } dot) return;
        var k = Scales(effect, node);
        var was = _moved.GetValueOrDefault(id, dot.At);
        var held = WorldShift.ToTable(Global(node, k, was));
        Vector3 to;
        if (lift)
        {
            float perUnit = Mathf.Max(_s.T.Rig.PixelsPerUnitAt(held), 0.001f);
            to = held with { Y = Mathf.Max(held.Y + (_s.T.Rig.Screen(held).Y - mouse.Y) / perUnit, 0) };
        }
        else if (_s.T.Rig.PlaneAt(mouse, held.Y) is { } hit) to = hit;
        else return;
        var local = node.GlobalTransform.AffineInverse() * WorldShift.ToGlobal(to);
        _moved[id] = new Vec3(Math.Round(local.X / k.X, 2), Math.Round(local.Y / k.Y, 2), Math.Round(local.Z / k.Z, 2));
    }

    void Drop(string id)
    {
        if (!_moved.Remove(id, out var to) || Picked(out _, out _) is not { } layer || Dots(layer).FirstOrDefault(d => d.Id == id) is not { } dot) return;
        int at = _s.EffectPick.Layer;
        _s.Apply(x => { if (x.Effect?.Layers is { } layers && at < layers.Count) dot.Put(layers[at], to); }, inspector: true, what: "the effect's layers");
    }

    void Dashed(Vector2 a, Vector2 b) => DrawDashedLine(a, b, Guide, GuideWide, Dash, true, true);

    public override void _Draw()
    {
        if (Picked(out var node, out var effect) is not { } layer || node == null || effect == null) return;
        var k = Scales(effect, node);
        var copy = layer.Clone();
        foreach (var dot in Dots(layer))
            if (_moved.TryGetValue(dot.Id, out var to)) dot.Put(copy, to);
        var shift = GlobalPosition;
        Vector2 P(Vec3 v) => OnScreen(node, k, v) - shift;
        if (copy.Line is { } line) Dashed(P(line.From), P(line.To));
        else if (copy.Flight is { } f)
        {
            Dashed(P(f.From), P(f.To));
            Ring(P, f.To, f.ToBox.X, f.ToBox.Z, 0);
        }
        else if (copy.Particles is { } p) Ring(P, p.At, p.Box.X, p.Box.Z, 0);
        else if (copy.Surface is { } s)
        {
            Ring(P, s.At, s.Size.X / 2, s.Size.Z / 2, s.Facing);
            if (s.Shape != SurfaceDef.Disc) Dashed(P(s.At), P(s.At + new Vec3(0, s.Size.Y * (s.Shape == SurfaceDef.Dome ? 0.5 : 1), 0)));
        }
        else if (copy.Light is { } light) Dashed(P(light.At with { Y = 0 }), P(light.At));
    }

    void Ring(Func<Vec3, Vector2> p, Vec3 at, double x, double z, double facing)
    {
        var corners = new[] { new Vec3(x, 0, z), new Vec3(-x, 0, z), new Vec3(-x, 0, -z), new Vec3(x, 0, -z) }.Select(c => p(at + Turned(c, facing))).ToArray();
        for (int i = 0; i < corners.Length; i++) Dashed(corners[i], corners[(i + 1) % corners.Length]);
    }
}
