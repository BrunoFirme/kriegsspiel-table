using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

internal sealed class EffectPick
{
    public string Def = "";
    public int Layer = -1;
    public int Child = -1;

    public bool Is(int layer, int child) => Layer == layer && Child == child;
}

internal sealed partial class EffectBar : Control
{
    const float Track = 0.3f, Solid = 0.55f, PickedSolid = 0.85f;
    const int Tall = 9, Least = 2;

    public LayerBar Bar;
    public float Every = 5;
    public bool Picked;

    public override void _Draw()
    {
        float w = Size.X, h = Mathf.Min(Size.Y, Ui.Px(Tall)), y = (Size.Y - h) / 2, every = Mathf.Max(Every, 0.01f);
        DrawRect(new Rect2(0, y, w, h), new Color(0, 0, 0, Track));
        float from = Bar.From / every * w, to = Mathf.Max(Bar.To / every * w, from + Ui.Px(Least)), tail = Bar.Tail / every * w;
        var ink = Ui.Ink with { A = Picked ? PickedSolid : Solid };
        DrawRect(new Rect2(from, y, Mathf.Min(to, w) - from, h), ink);
        if (tail <= to + 1) return;
        var clear = ink with { A = 0 };
        DrawPolygon(new[] { new Vector2(to, y), new Vector2(tail, y), new Vector2(tail, y + h), new Vector2(to, y + h) }, new[] { ink, clear, clear, ink });
    }
}

internal sealed class EffectLayersPanel
{
    const int RowTall = 24, EyeWide = 24, Indent = 16, BarWide = 92, TypeWide = 58, RulerTall = 18;
    const int TileWide = 70, TileTall = 62, TilePicture = 36, TilesToARow = 4;
    const float Picked = 0.13f, Resting = 0.03f;
    internal const string TopLine = "Drag the picked layer's dots in the view, Shift raises them · lengths are map units at the piece's size: X across, Y up, Z back to front · " +
        "a row's bar is when it shows; click the ruler to stop there · Play shows the layers marked Played only";

    static readonly (string Type, string Name)[] Types =
    {
        (EffectLayerDef.ParticlesType, "Particles"), (EffectLayerDef.LineType, "Line"), (EffectLayerDef.SurfaceType, "Surface"), (EffectLayerDef.LightType, "Light"), (EffectLayerDef.FlightType, "Flight"),
    };

    readonly PieceStudio _s;
    readonly Inspector _i;
    readonly EffectPick _pick;

    public EffectLayersPanel(PieceStudio s)
    {
        _s = s;
        _i = s.Inspector;
        _pick = s.EffectPick;
    }

    internal static string TypeName(string type) => Types.FirstOrDefault(t => t.Type == type).Name ?? type;

    static string Shown(EffectLayerDef l) => l.Name.Length > 0 ? l.Name : TypeName(l.Type);

    void Edit(Action<EffectDef> change, bool rebuild = false) => _s.Apply(x => { if (x.Effect is { } fx) change(fx); }, list: rebuild, inspector: rebuild, what: "the effect's layers");

    static List<EffectLayerDef>? Carried(List<EffectLayerDef> layers, int layer) => layer >= 0 && layer < layers.Count ? layers[layer].Flight?.Layers : null;

    public void Build(VBoxContainer page, PieceDef d, EffectDef e)
    {
        var layers = e.Layers ?? new List<EffectLayerDef>();
        if (_pick.Def != d.Id) (_pick.Def, _pick.Layer, _pick.Child) = (d.Id, layers.Count > 0 ? 0 : -1, -1);
        if (_pick.Layer >= layers.Count || _pick.Layer < 0 && layers.Count > 0) (_pick.Layer, _pick.Child) = (Math.Min(Math.Max(_pick.Layer, 0), layers.Count - 1), -1);
        if (_pick.Child >= 0 && (Carried(layers, _pick.Layer) is not { } held || _pick.Child >= held.Count)) _pick.Child = -1;
        float every = (float)LayeredEffect.Every(e);
        var p = _i.Section(page, "Layers", count: layers.Count > 0 ? layers.Count.ToString(CultureInfo.InvariantCulture) : null);
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Hair));
        if (layers.Count > 0) list.AddChild(Ruler(every));
        for (int n = 0; n < layers.Count; n++)
        {
            var l = layers[n];
            int at = n;
            list.AddChild(Row(l, null, every, at, -1, on => Edit(x => x.Layers![at].Hidden = !on, rebuild: true)));
            if (l.Flight is not { } flight) continue;
            for (int k = 0; k < flight.Layers.Count; k++)
            {
                int child = k;
                list.AddChild(Row(flight.Layers[k], l, every, at, child, on => Edit(x => x.Layers![at].Flight!.Layers[child].Hidden = !on, rebuild: true)));
            }
        }
        if (layers.Count == 0) list.AddChild(Ui.Hint("No layers"));
        p.AddChild(list);
        p.AddChild(Buttons(layers, e.MadeAt ?? d.Size));
        if (_pick.Layer < 0 || _pick.Layer >= layers.Count) return;
        var picked = _pick.Child >= 0 ? layers[_pick.Layer].Flight!.Layers[_pick.Child] : layers[_pick.Layer];
        EffectLayerForms.Build(_i, page, picked, _pick.Child >= 0, (change, rebuild) => Edit(x => change(Now(x)), rebuild));
    }

    EffectLayerDef Now(EffectDef x) => _pick.Child >= 0 ? x.Layers![_pick.Layer].Flight!.Layers[_pick.Child] : x.Layers![_pick.Layer];

    static PanelContainer Strip(Color fill)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(fill, 3, 4, 2));
        return panel;
    }

    Control Ruler(float every)
    {
        var panel = Strip(Colors.Transparent);
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        var row = new HBoxContainer { CustomMinimumSize = Ui.Px(0, RulerTall) };
        row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        var time = _s.EffectTime;
        var hold = new Button { Flat = true, CustomMinimumSize = Ui.Px(EyeWide, RulerTall), FocusMode = Control.FocusModeEnum.None, TooltipText = "Pause or play the effect" };
        var mark = new EffectHold { Playing = !time.Paused, MouseFilter = Control.MouseFilterEnum.Ignore };
        mark.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hold.AddChild(mark);
        hold.Pressed += () =>
        {
            time.Toggle();
            mark.Playing = !time.Paused;
            mark.QueueRedraw();
        };
        row.AddChild(hold);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        row.AddChild(new EffectRuler { Time = time, Every = every, CustomMinimumSize = Ui.Px(BarWide, RulerTall) });
        row.AddChild(new Control { CustomMinimumSize = Ui.Px(TypeWide, 0) });
        panel.AddChild(row);
        return panel;
    }

    Control Row(EffectLayerDef l, EffectLayerDef? carrier, float every, int layer, int child, Action<bool> show)
    {
        bool on = _pick.Is(layer, child), visible = !l.Hidden;
        var panel = Strip(new Color(1, 1, 1, on ? Picked : Resting));
        panel.MouseFilter = Control.MouseFilterEnum.Stop;
        var row = new HBoxContainer { CustomMinimumSize = Ui.Px(0, RowTall) };
        row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        panel.AddChild(row);
        if (carrier != null) row.AddChild(new Control { CustomMinimumSize = Ui.Px(Indent, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        var eye = new Button { Flat = true, CustomMinimumSize = Ui.Px(EyeWide, RowTall), FocusMode = Control.FocusModeEnum.None, TooltipText = visible ? "Shown: click to hide" : "Hidden: click to show" };
        eye.AddChild(new StudioIcon { Kind = visible ? "eye" : "eye-off", Color = visible ? Ui.Ink : Ui.Muted });
        eye.Pressed += () => show(!visible);
        row.AddChild(eye);
        var label = new Label
        {
            Text = Shown(l), ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (!visible) label.Modulate = Ui.Muted;
        row.AddChild(label);
        row.AddChild(new EffectBar
        {
            Bar = LayeredEffect.Bar(l, carrier, every), Every = every, Picked = on, CustomMinimumSize = Ui.Px(BarWide, RowTall), MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = visible ? Colors.White : Ui.Muted,
        });
        row.AddChild(new Label
        {
            Text = TypeName(l.Type), Modulate = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = Ui.Px(TypeWide, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        panel.GuiInput += ev =>
        {
            if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
            panel.AcceptEvent();
            if (on) return;
            (_pick.Layer, _pick.Child) = (layer, child);
            _s.RebuildInspector();
        };
        return panel;
    }

    Control Buttons(List<EffectLayerDef> layers, Size2 size)
    {
        var ops = new HBoxContainer();
        ops.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        Button Icon(string icon, string tip, Action press, bool enabled = true)
        {
            var b = new Button
            {
                CustomMinimumSize = Ui.Px(30, 28), TooltipText = tip, FocusMode = Control.FocusModeEnum.None, Disabled = !enabled, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            b.AddChild(new StudioIcon { Kind = icon, Color = enabled ? Ui.Ink : Ui.Faint });
            b.Pressed += press;
            ops.AddChild(b);
            return b;
        }
        bool any = _pick.Layer >= 0 && _pick.Layer < layers.Count, whole = any && _pick.Child < 0;
        int beside = whole ? layers.Count : any ? layers[_pick.Layer].Flight!.Layers.Count : 0, at = whole ? _pick.Layer : _pick.Child;
        Button add = null!;
        add = Icon("plus", "A new layer", () => Offer(add, layers, size));
        Icon("dup", "Duplicate", Duplicate, any);
        Icon("up", "Up one", () => Move(-1), any && at > 0);
        Icon("down", "Down one", () => Move(1), any && at < beside - 1);
        Icon("trash", "Delete the layer", Delete, any);
        return ops;
    }

    void Offer(Button from, List<EffectLayerDef> layers, Size2 size)
    {
        var pop = new PopupPanel();
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        pop.AddChild(box);
        CheckBox? inside = null;
        if (_pick.Layer >= 0 && _pick.Layer < layers.Count && layers[_pick.Layer].Flight != null)
        {
            inside = new CheckBox { Text = "Inside " + Shown(layers[_pick.Layer]), ButtonPressed = true, TooltipText = "Carried by the flight; a flight itself goes beside it" };
            box.AddChild(inside);
        }
        foreach (var (type, title) in Types)
        {
            var head = new Label { Text = title.ToUpperInvariant() };
            head.AddThemeFontSizeOverride("font_size", Ui.Px(11));
            head.AddThemeColorOverride("font_color", Ui.Muted);
            head.AddThemeFontOverride("font", Ui.SansStrong());
            box.AddChild(head);
            var grid = new GridContainer { Columns = TilesToARow };
            grid.AddThemeConstantOverride("h_separation", Ui.Px(Ui.Gap.Tight));
            grid.AddThemeConstantOverride("v_separation", Ui.Px(Ui.Gap.Tight));
            foreach (var start in EffectStarts.All.Where(s => s.Type == type))
                grid.AddChild(Tile(start, () =>
                {
                    bool within = inside is { ButtonPressed: true };
                    pop.Hide();
                    Add(start, size, within, layers);
                }));
            box.AddChild(grid);
        }
        pop.PopupHide += pop.QueueFree;
        from.AddChild(pop);
        pop.Popup(new Rect2I((Vector2I)(from.GlobalPosition + new Vector2(0, from.Size.Y)), Vector2I.Zero));
    }

    static Button Tile(EffectStart start, Action press)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = Ui.Px(TileWide, TileTall) };
        var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stack.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 3);
        stack.AddThemeConstantOverride("separation", Ui.Gap.None);
        stack.AddChild(new TextureRect
        {
            Texture = EffectFx.Icon(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() { start.Make() } }), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = Ui.Px(0, TilePicture), SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var name = new Label { Text = start.Name, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        name.AddThemeFontSizeOverride("font_size", Ui.Px(11));
        stack.AddChild(name);
        b.AddChild(stack);
        b.Pressed += press;
        return b;
    }

    static string Fresh(IEnumerable<EffectLayerDef> beside, string name)
    {
        var taken = beside.Select(l => l.Name).ToHashSet();
        if (!taken.Contains(name)) return name;
        for (int n = 2; ; n++) if (!taken.Contains(name + " " + n)) return name + " " + n;
    }

    void Add(EffectStart start, Size2 size, bool inside, List<EffectLayerDef> layers)
    {
        int layer = _pick.Layer, child = _pick.Child;
        var carrier = inside && start.Type != EffectLayerDef.FlightType ? Carried(layers, layer) : null;
        int at = carrier != null ? Math.Min(child < 0 ? carrier.Count : child + 1, carrier.Count) : Math.Min(layer < 0 ? layers.Count : layer + 1, layers.Count);
        (_pick.Layer, _pick.Child) = carrier != null ? (layer, at) : (at, -1);
        Edit(x =>
        {
            var made = EffectStarts.Made(start, x.MadeAt ?? size);
            var beside = carrier != null ? x.Layers![layer].Flight!.Layers : x.Layers!;
            if (carrier != null && made.Particles != null) made.Shown ??= EffectLayerDef.Behind;
            if (carrier != null && made.Surface != null) made.Shown ??= EffectLayerDef.WhereItLands;
            if (carrier != null && made.Line != null) (made.Shown, made.Lasts) = (EffectLayerDef.Behind, made.Lasts > 0 ? made.Lasts : 1);
            made.Name = Fresh(beside, made.Name);
            beside.Insert(Math.Min(at, beside.Count), made);
        }, rebuild: true);
    }

    void Duplicate()
    {
        int layer = _pick.Layer, child = _pick.Child;
        if (child < 0) _pick.Layer = layer + 1;
        else _pick.Child = child + 1;
        Edit(x =>
        {
            var beside = child < 0 ? x.Layers! : x.Layers![layer].Flight!.Layers;
            int at = child < 0 ? layer : child;
            var copy = beside[at].Clone();
            copy.Name = Fresh(beside, beside[at].Name);
            beside.Insert(at + 1, copy);
        }, rebuild: true);
    }

    void Move(int by)
    {
        int layer = _pick.Layer, child = _pick.Child;
        if (child < 0) _pick.Layer = layer + by;
        else _pick.Child = child + by;
        Edit(x =>
        {
            var beside = child < 0 ? x.Layers! : x.Layers![layer].Flight!.Layers;
            int at = child < 0 ? layer : child;
            (beside[at], beside[at + by]) = (beside[at + by], beside[at]);
        }, rebuild: true);
    }

    void Delete()
    {
        int layer = _pick.Layer, child = _pick.Child;
        if (child < 0) _pick.Layer = Math.Max(layer - 1, 0);
        else _pick.Child = -1;
        Edit(x =>
        {
            if (child < 0) x.Layers!.RemoveAt(layer);
            else x.Layers![layer].Flight!.Layers.RemoveAt(child);
        }, rebuild: true);
    }
}
