using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

internal sealed class EffectPick
{
    public const string Tail = "tail", Trail = "trail", Landing = "landing";

    public string Def = "";
    public int Layer = -1;
    public string Part = "";
    public int At = -1;

    public bool Is(int layer, string part, int at) => Layer == layer && Part == part && At == at;
}

internal sealed class EffectLayersPanel
{
    const int RowTall = 24, EyeWide = 24, Indent = 16;
    const float Picked = 0.13f, Resting = 0.03f;
    internal const string TopLine = "Layers draw in the order listed · lengths are map units at the piece's size: X across, Y up, Z from the back to the front · Play shows the layers marked Played only";

    static readonly (string Type, string Name)[] Types =
    {
        (EffectLayerDef.ParticlesType, "Particles"), (EffectLayerDef.ShotsType, "Shots"), (EffectLayerDef.BeamType, "Beam"), (EffectLayerDef.ShellType, "Shell"), (EffectLayerDef.LightType, "Light"),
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

    void Edit(Action<EffectDef> change, bool rebuild = false) => _s.Apply(x => { if (x.Effect is { } fx) change(fx); }, list: rebuild, inspector: rebuild, what: "the effect's layers");

    public void Build(VBoxContainer page, PieceDef d, EffectDef e)
    {
        var layers = e.Layers ?? new List<EffectLayerDef>();
        if (_pick.Def != d.Id) (_pick.Def, _pick.Layer, _pick.Part, _pick.At) = (d.Id, layers.Count > 0 ? 0 : -1, "", -1);
        if (_pick.Layer >= layers.Count || _pick.Layer < 0 && layers.Count > 0) (_pick.Layer, _pick.Part, _pick.At) = (Math.Min(Math.Max(_pick.Layer, 0), layers.Count - 1), "", -1);
        if (_pick.Layer >= 0 && _pick.Part != "" && (layers[_pick.Layer].Shots is not { } held || _pick.At < 0 || _pick.At >= Parts(held, _pick.Part))) (_pick.Part, _pick.At) = ("", -1);
        var p = _i.Section(page, "Layers", count: layers.Count > 0 ? layers.Count.ToString(CultureInfo.InvariantCulture) : null);
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Hair));
        for (int n = 0; n < layers.Count; n++)
        {
            var l = layers[n];
            int at = n;
            list.AddChild(Row(l.Name.Length > 0 ? l.Name : TypeName(l.Type), TypeName(l.Type), 0, at, "", -1, !l.Hidden, on => Edit(x => x.Layers![at].Hidden = !on, rebuild: true)));
            if (l.Shots is not { } shots) continue;
            for (int k = 0; k < shots.Tails.Count; k++) list.AddChild(Row("Tail " + (k + 1), "Tail", 1, at, EffectPick.Tail, k, null, null));
            for (int k = 0; k < shots.Trail.Count; k++) list.AddChild(Row("Trail " + (k + 1), "Particles", 1, at, EffectPick.Trail, k, null, null));
            for (int k = 0; k < shots.Landing.Count; k++) list.AddChild(Row("Landing " + (k + 1), "Particles", 1, at, EffectPick.Landing, k, null, null));
        }
        if (layers.Count == 0) list.AddChild(Ui.Hint("No layers"));
        p.AddChild(list);
        p.AddChild(Buttons(layers));
        if (_pick.Layer < 0 || _pick.Layer >= layers.Count) return;
        var picked = layers[_pick.Layer];
        if (_pick.Part == "") Layer(page, picked);
        else if (picked.Shots is { } s) Part(page, s);
    }

    Control Row(string name, string kind, int depth, int layer, string part, int at, bool? shown, Action<bool>? show)
    {
        bool on = _pick.Is(layer, part, at);
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", Ui.Box(new Color(1, 1, 1, on ? Picked : Resting), 3, 4, 2));
        var row = new HBoxContainer { CustomMinimumSize = Ui.Px(0, RowTall) };
        row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        panel.AddChild(row);
        if (depth > 0) row.AddChild(new Control { CustomMinimumSize = Ui.Px(Indent * depth, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        if (shown is { } visible && show != null)
        {
            var eye = new Button { Flat = true, CustomMinimumSize = Ui.Px(EyeWide, RowTall), FocusMode = Control.FocusModeEnum.None, TooltipText = visible ? "Shown: click to hide" : "Hidden: click to show" };
            eye.AddChild(new StudioIcon { Kind = visible ? "eye" : "eye-off", Color = visible ? Ui.Ink : Ui.Muted });
            eye.Pressed += () => show(!visible);
            row.AddChild(eye);
        }
        var label = new Label
        {
            Text = name, ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (shown == false) label.Modulate = Ui.Muted;
        row.AddChild(label);
        row.AddChild(new Label { Text = kind, Modulate = Ui.Muted, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore });
        panel.GuiInput += ev =>
        {
            if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
            panel.AcceptEvent();
            if (on) return;
            (_pick.Layer, _pick.Part, _pick.At) = (layer, part, at);
            _s.RebuildInspector();
        };
        return panel;
    }

    Control Buttons(List<EffectLayerDef> layers)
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
        bool any = _pick.Layer >= 0 && _pick.Layer < layers.Count, whole = any && _pick.Part == "";
        var shots = any ? layers[_pick.Layer].Shots : null;
        var menu = new PopupMenu();
        foreach (var (type, name) in Types) menu.AddItem(name);
        if (shots != null)
        {
            menu.AddSeparator();
            menu.AddItem("Tail of the shots");
            menu.AddItem("Particles along the flight");
            menu.AddItem("Particles where they land");
        }
        menu.IndexPressed += index => Add(layers, (int)index);
        var add = Icon("plus", "A new layer", () => { });
        add.AddChild(menu);
        add.Pressed += () => menu.Popup(new Rect2I((Vector2I)(add.GlobalPosition + new Vector2(0, add.Size.Y)), Vector2I.Zero));
        Icon("dup", "Duplicate", Duplicate, any);
        Icon("up", "Up one", () => Move(-1), any && (whole ? _pick.Layer > 0 : _pick.At > 0));
        Icon("down", "Down one", () => Move(1), any && (whole ? _pick.Layer < layers.Count - 1 : _pick.At < Parts(shots!, _pick.Part) - 1));
        Icon("trash", "Delete the layer", Delete, any);
        return ops;
    }

    static int Parts(ShotsDef s, string part) => part switch { EffectPick.Tail => s.Tails.Count, EffectPick.Trail => s.Trail.Count, EffectPick.Landing => s.Landing.Count, _ => 0 };

    void Add(List<EffectLayerDef> layers, int index)
    {
        int layer = _pick.Layer;
        if (index < Types.Length)
        {
            var (type, name) = Types[index];
            int at = layer < 0 ? layers.Count : layer + 1;
            string fresh = Fresh(layers, name);
            (_pick.Layer, _pick.Part, _pick.At) = (at, "", -1);
            Edit(x => x.Layers!.Insert(Math.Min(at, x.Layers.Count), Fitted(EffectLayerDef.Of(type, fresh), x.MadeAt)), rebuild: true);
            return;
        }
        string part = (index - Types.Length - 1) switch { 0 => EffectPick.Tail, 1 => EffectPick.Trail, _ => EffectPick.Landing };
        int count = Parts(layers[layer].Shots!, part);
        (_pick.Part, _pick.At) = (part, count);
        Edit(x =>
        {
            var s = x.Layers![layer].Shots!;
            if (part == EffectPick.Tail) s.Tails.Add(new TailDef());
            else (part == EffectPick.Trail ? s.Trail : s.Landing).Add(new ParticlesDef { Amount = 8, Life = 1 });
        }, rebuild: true);
    }

    static string Fresh(List<EffectLayerDef> layers, string name)
    {
        if (layers.All(l => l.Name != name)) return name;
        for (int n = 2; ; n++) if (layers.All(l => l.Name != name + " " + n)) return name + " " + n;
    }

    static EffectLayerDef Fitted(EffectLayerDef l, Size2? size)
    {
        if (size is not { W: > 0, H: > 0 } s) return l;
        double half = s.H / 2, small = Math.Min(s.W, s.H);
        if (l.Beam is { } b) (b.From, b.To, b.Width) = (new Vec3(0, b.From.Y, half), new Vec3(0, b.To.Y, -half), Math.Max(small * 0.5, 0.05));
        if (l.Shell is { } shell) shell.Size = new Vec3(s.W, small * 0.5, s.H);
        if (l.Shots is { } shots) (shots.From, shots.ToBox) = (new Vec3(0, small * 0.75, 0), new Vec3(s.W / 2, 0, s.H / 2));
        if (l.Particles is { } p) (p.Box, p.SizeMin, p.SizeMax, p.SpeedMax) = (new Vec3(s.W / 2, 0, s.H / 2), small * 0.15, small * 0.3, small * 0.2);
        if (l.Light is { } light) (light.At, light.Range) = (new Vec3(0, small * 0.5, 0), small * 2);
        return l;
    }

    void Duplicate()
    {
        int layer = _pick.Layer, at = _pick.At;
        string part = _pick.Part;
        if (part == "") _pick.Layer = layer + 1;
        else _pick.At = at + 1;
        Edit(x =>
        {
            var layers = x.Layers!;
            if (part == "")
            {
                var copy = layers[layer].Clone();
                copy.Name = Fresh(layers, layers[layer].Name);
                layers.Insert(layer + 1, copy);
                return;
            }
            var s = layers[layer].Shots!;
            if (part == EffectPick.Tail) s.Tails.Insert(at + 1, s.Tails[at].Clone());
            else { var them = part == EffectPick.Trail ? s.Trail : s.Landing; them.Insert(at + 1, them[at].Clone()); }
        }, rebuild: true);
    }

    void Move(int by)
    {
        int layer = _pick.Layer, at = _pick.At;
        string part = _pick.Part;
        if (part == "") _pick.Layer = layer + by;
        else _pick.At = at + by;
        static void Swap<T>(List<T> list, int a, int b) => (list[a], list[b]) = (list[b], list[a]);
        Edit(x =>
        {
            var layers = x.Layers!;
            if (part == "") { Swap(layers, layer, layer + by); return; }
            var s = layers[layer].Shots!;
            if (part == EffectPick.Tail) Swap(s.Tails, at, at + by);
            else Swap(part == EffectPick.Trail ? s.Trail : s.Landing, at, at + by);
        }, rebuild: true);
    }

    void Delete()
    {
        int layer = _pick.Layer, at = _pick.At;
        string part = _pick.Part;
        if (part == "") _pick.Layer = Math.Max(layer - 1, 0);
        else (_pick.Part, _pick.At) = ("", -1);
        Edit(x =>
        {
            var layers = x.Layers!;
            if (part == "") { layers.RemoveAt(layer); return; }
            var s = layers[layer].Shots!;
            if (part == EffectPick.Tail) s.Tails.RemoveAt(at);
            else (part == EffectPick.Trail ? s.Trail : s.Landing).RemoveAt(at);
        }, rebuild: true);
    }

    EffectLayerDef Now(EffectDef x) => x.Layers![_pick.Layer];

    void Layer(VBoxContainer page, EffectLayerDef l)
    {
        var rows = new EffectRows(_i.Section(page, "Layer"));
        rows.Words("Name", l.Name, v => Edit(x => Now(x).Name = v, rebuild: true));
        rows.Tick("Played only", "Shown only while the effect is played once, as Play on its right-click menu does", l.OnPlay, v => Edit(x => Now(x).OnPlay = v));
        rows.Done();
        if (l.Particles is { } p) EffectLayerForms.Particles(_i, page, p, change => Edit(x => change(Now(x).Particles!)));
        else if (l.Shots is { } s) EffectLayerForms.Shots(_i, page, s, change => Edit(x => change(Now(x).Shots!)));
        else if (l.Beam is { } b) EffectLayerForms.Beam(_i, page, b, change => Edit(x => change(Now(x).Beam!)));
        else if (l.Shell is { } shell) EffectLayerForms.Shell(_i, page, shell, change => Edit(x => change(Now(x).Shell!)));
        else if (l.Light is { } light) EffectLayerForms.Light(_i, page, light, change => Edit(x => change(Now(x).Light!)));
    }

    void Part(VBoxContainer page, ShotsDef s)
    {
        int at = _pick.At;
        string part = _pick.Part;
        if (at < 0 || at >= Parts(s, part)) return;
        static List<ParticlesDef> Fed(ShotsDef shots, string which) => which == EffectPick.Trail ? shots.Trail : shots.Landing;
        if (part == EffectPick.Tail) EffectLayerForms.Tail(_i, page, s.Tails[at], change => Edit(x => change(Now(x).Shots!.Tails[at])));
        else EffectLayerForms.Particles(_i, page, Fed(s, part)[at], change => Edit(x => change(Fed(Now(x).Shots!, part)[at])), fed: true);
    }
}
