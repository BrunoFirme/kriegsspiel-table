using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

internal sealed class EffectRows
{
    const int ValueWide = 34, FieldTall = 24, StripTall = 14;
    const double CoarseOver = 20, Fine = 0.01;
    const string When = "When, from 0 at its start to 1 at its end";
    static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    readonly GridContainer _form = Ui.Form(Ui.PanelLabels);

    public EffectRows(VBoxContainer into) => into.AddChild(_form);

    public void Done() => Ui.AlignForm(_form);

    void Head(string label, string tip, bool tall = false) => _form.AddChild(new Label
    {
        Text = label, TooltipText = tip, MouseFilter = Control.MouseFilterEnum.Pass, SizeFlagsVertical = tall ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ShrinkCenter,
    });

    static LineEdit Field(double value, string tip, Action<double> put, double least, double most)
    {
        string Shown(double v) => v.ToString("0.###", Plain);
        var box = new LineEdit
        {
            Text = Shown(value), Alignment = HorizontalAlignment.Right, SelectAllOnFocus = true, ContextMenuEnabled = false, TooltipText = tip,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = Ui.Px(0, FieldTall),
        };
        double last = value;
        void Take()
        {
            if (!double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, Plain, out double v) || double.IsNaN(v) || double.IsInfinity(v)) { box.Text = Shown(last); return; }
            v = Math.Clamp(v, least, most);
            box.Text = Shown(v);
            if (v == last) return;
            last = v;
            put(v);
        }
        box.TextSubmitted += _ => Take();
        box.FocusExited += Take;
        return box;
    }

    static HBoxContainer Line()
    {
        var line = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        line.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        return line;
    }

    public void Words(string label, string value, Action<string> put)
    {
        Head(label, "");
        var box = new LineEdit { Text = value, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SelectAllOnFocus = true };
        string last = value;
        void Take()
        {
            if (box.Text == last) return;
            last = box.Text;
            put(last);
        }
        box.TextSubmitted += _ => Take();
        box.FocusExited += Take;
        _form.AddChild(box);
    }

    public void Number(string label, string tip, double value, Action<double> put, double least = -100000, double most = 100000)
    {
        Head(label, tip);
        _form.AddChild(Field(value, tip, put, least, most));
    }

    public void Pair(string label, string tip, double a, double b, Action<double, double> put, double least = -100000, double most = 100000)
    {
        Head(label, tip);
        var line = Line();
        double first = a, second = b;
        line.AddChild(Field(a, tip, v => { first = v; put(first, second); }, least, most));
        line.AddChild(Field(b, tip, v => { second = v; put(first, second); }, least, most));
        _form.AddChild(line);
    }

    public void Point(string label, string tip, Vec3 at, Action<Vec3> put)
    {
        Head(label, tip);
        var line = Line();
        var now = at;
        line.AddChild(Field(at.X, "X, across", v => put(now = now with { X = v }), -100000, 100000));
        line.AddChild(Field(at.Y, "Y, up", v => put(now = now with { Y = v }), -100000, 100000));
        line.AddChild(Field(at.Z, "Z, from the back to the front", v => put(now = now with { Z = v }), -100000, 100000));
        _form.AddChild(line);
    }

    public void Slide(string label, string tip, double value, double min, double max, Action<double> put)
    {
        Head(label, tip);
        var line = Line();
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = max - min > CoarseOver ? 1 : Fine, Value = value, TooltipText = tip,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        var shown = Ui.ValueBox(slider, v => v.ToString("0.##", Plain), ValueWide);
        slider.ValueChanged += v => put(v);
        line.AddChild(slider);
        line.AddChild(shown);
        _form.AddChild(line);
    }

    public void Colour(string label, string tip, string hex, Action<string> put)
    {
        Head(label, tip);
        var field = Ui.ColourField(Coords.ParseColor(hex, Colors.White), tip, alpha: true);
        Ui.WhenPicked(field, c => put("#" + c.ToHtml(true).ToUpperInvariant()));
        _form.AddChild(field);
    }

    public void Choice(string label, string tip, (string Id, string Name)[] items, string now, Action<string> put)
    {
        Head(label, tip);
        var pick = new OptionButton { FitToLongestItem = false, TooltipText = tip };
        foreach (var (id, name) in items)
        {
            pick.AddItem(name);
            if (id == now) pick.Selected = pick.ItemCount - 1;
        }
        pick.ItemSelected += i => put(items[(int)i].Id);
        _form.AddChild(pick);
    }

    public void Tick(string text, string tip, bool on, Action<bool> put)
    {
        _form.AddChild(new Label { Text = "" });
        var box = new CheckBox { Text = text, ButtonPressed = on, TooltipText = tip };
        box.Toggled += v => put(v);
        _form.AddChild(box);
    }

    public void Keys(string label, string tip, IReadOnlyList<EffectKey> keys, Action<List<EffectKey>> put, Action rebuild, bool mayBeNone)
    {
        Head(label, tip, tall: true);
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Hair));
        var now = keys.ToList();
        void Relist()
        {
            put(now.ToList());
            rebuild();
        }
        for (int n = 0; n < now.Count; n++)
        {
            int at = n;
            var line = Line();
            line.AddChild(Field(now[at].At, When, v => { now[at] = now[at] with { At = v }; put(now.ToList()); }, 0, 1));
            line.AddChild(Field(now[at].Size, "Its size then, against its own", v => { now[at] = now[at] with { Size = v }; put(now.ToList()); }, 0, 100));
            line.AddChild(Remove(now.Count > 1 || mayBeNone, () => { now.RemoveAt(at); Relist(); }));
            box.AddChild(line);
        }
        box.AddChild(More(() => { now.Add(now.Count > 0 ? now[^1] with { At = 1 } : new EffectKey(0, 1)); Relist(); }));
        _form.AddChild(box);
    }

    public void Stops(string label, string tip, string where, IReadOnlyList<EffectStop> stops, Action<List<EffectStop>> put, Action rebuild, bool mayBeNone)
    {
        Head(label, tip, tall: true);
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Hair));
        var now = stops.ToList();
        var strip = new TextureRect
        {
            CustomMinimumSize = Ui.Px(0, StripTall), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        void Paint()
        {
            var ordered = now.OrderBy(s => s.At).ToList();
            strip.Texture = new GradientTexture1D
            {
                Gradient = new Gradient { Offsets = ordered.Select(s => (float)Math.Clamp(s.At, 0, 1)).ToArray(), Colors = ordered.Select(s => Coords.ParseColor(s.Colour, Colors.White)).ToArray() },
            };
        }
        if (now.Count > 0)
        {
            Paint();
            box.AddChild(strip);
        }
        void Repaint()
        {
            Paint();
            put(now.ToList());
        }
        void Relist()
        {
            put(now.ToList());
            rebuild();
        }
        for (int n = 0; n < now.Count; n++)
        {
            int at = n;
            var line = Line();
            line.AddChild(Field(now[at].At, where, v => { now[at] = now[at] with { At = v }; Repaint(); }, 0, 1));
            var colour = Ui.ColourField(Coords.ParseColor(now[at].Colour, Colors.White), "Its colour there; see-through counts", alpha: true);
            colour.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Ui.WhenPicked(colour, c => { now[at] = now[at] with { Colour = "#" + c.ToHtml(true).ToUpperInvariant() }; Repaint(); });
            line.AddChild(colour);
            line.AddChild(Remove(now.Count > 1 || mayBeNone, () => { now.RemoveAt(at); Relist(); }));
            box.AddChild(line);
        }
        box.AddChild(More(() => { now.Add(now.Count > 0 ? now[^1] with { At = 1 } : new EffectStop(0, "#FFFFFFFF")); Relist(); }));
        _form.AddChild(box);
    }

    public const string OverTime = When;

    static Button Remove(bool enabled, Action press)
    {
        var b = new Button { Flat = true, CustomMinimumSize = Ui.Px(FieldTall, FieldTall), FocusMode = Control.FocusModeEnum.None, Disabled = !enabled, TooltipText = "Remove it" };
        b.AddChild(new StudioIcon { Kind = "trash", Color = enabled ? Ui.Ink : Ui.Faint });
        b.Pressed += press;
        return b;
    }

    static Button More(Action press)
    {
        var b = new Button
        {
            Flat = true, CustomMinimumSize = Ui.Px(FieldTall, FieldTall), FocusMode = Control.FocusModeEnum.None, TooltipText = "One more", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
        };
        b.AddChild(new StudioIcon { Kind = "plus" });
        b.Pressed += press;
        return b;
    }
}

internal sealed class EffectLayerForms
{
    const string Units = "map units at the piece's size";
    const string TakesTip = "Multiplied by the effect's colour, and by a placed piece's tint";
    const string Across = "Where across it, from 0 at its middle to 1 at its edge";

    static readonly (string Id, string Name)[] Sprites =
    {
        ("puff", "Puff"), ("mist", "Mist"), ("dust", "Dust"), ("flame", "Flame"), ("flash", "Flash"), ("spark", "Spark"), ("streak", "Streak"), ("drop", "Drop"), (ParticlesDef.OwnPicture, "Its own picture"),
    };
    static readonly (string Id, string Name)[] Smokes = { ("", "No"), (ParticlesDef.ColdSmoke, "Cold, rides the wind"), (ParticlesDef.HotSmoke, "Hot, rises") };
    static readonly (string Id, string Name)[] Shapes =
    {
        (SurfaceDef.Dome, "Dome"), (SurfaceDef.Ball, "Ball"), (SurfaceDef.Block, "Box"), (SurfaceDef.Disc, "Disc"), (SurfaceDef.Column, "Column"), (SurfaceDef.Cone, "Cone"), (SurfaceDef.Wall, "Wall"),
    };
    static readonly (string Id, string Name)[] Alongs = { ("", "Plain"), (EffectLineDef.Streaks, "Streaks"), (EffectLineDef.Torn, "Torn"), (EffectLineDef.Dashes, "Dashes") };
    static readonly (string Id, string Name)[] Paths = { ("", "Straight"), (EffectLineDef.Bowed, "Bowed"), (EffectLineDef.Jagged, "Jagged"), (EffectLineDef.Waving, "Wavy") };
    static readonly (string Id, string Name)[] Patterns =
    {
        ("", "Plain"), (SurfaceDef.Threads, "Threads"), (SurfaceDef.Bands, "Bands"), (SurfaceDef.Cells, "Cells"), (SurfaceDef.Clouds, "Clouds"),
    };
    static readonly (string Id, string Name)[] Sources = { ("", "Box"), (ParticlesDef.Ball, "Ball"), (ParticlesDef.Ring, "Ring") };
    static readonly (string Id, string Name)[] Places =
    {
        (EffectLayerDef.AtHead, "At the head"), (EffectLayerDef.Behind, "Behind it"), (EffectLayerDef.WhereItLands, "Where it lands"), (EffectLayerDef.WhereItStarts, "Where it starts"),
    };

    readonly Inspector _i;
    readonly VBoxContainer _page;
    readonly EffectLayerDef _l;
    readonly bool _carried;
    readonly Action<Action<EffectLayerDef>, bool> _edit;

    EffectLayerForms(Inspector i, VBoxContainer page, EffectLayerDef l, bool carried, Action<Action<EffectLayerDef>, bool> edit) => (_i, _page, _l, _carried, _edit) = (i, page, l, carried, edit);

    public static void Build(Inspector i, VBoxContainer page, EffectLayerDef l, bool carried, Action<Action<EffectLayerDef>, bool> edit)
    {
        var forms = new EffectLayerForms(i, page, l, carried, edit);
        forms.Layer();
        if (l.Particles is { } p) forms.Particles(p);
        else if (l.Line is { } line) forms.Line(line);
        else if (l.Surface is { } surface) forms.Surface(surface);
        else if (l.Light is { } light) forms.Light(light);
        else if (l.Flight is { } flight) forms.Flight(flight);
    }

    EffectRows Rows(string section) => new(_i.Section(_page, section));

    void Set(Action<EffectLayerDef> change) => _edit(change, false);
    void Reset(Action<EffectLayerDef> change) => _edit(change, true);
    void Rebuild() => _i.Rebuild();

    string Where => _l.Shown ?? EffectLayerDef.Behind;

    void Layer()
    {
        var r = Rows("Layer");
        r.Words("Name", _l.Name, v => Reset(x => x.Name = v));
        if (_carried && _l.Particles != null) r.Choice("Shown", "Where on each one that flies", Places, Where, v => Reset(x => x.Shown = v));
        if (_carried && _l.Surface != null)
        {
            string now = _l.Shown is null or EffectLayerDef.Behind ? EffectLayerDef.WhereItLands : _l.Shown;
            r.Choice("Shown", "Where on each one that flies", Places.Where(p => p.Id != EffectLayerDef.Behind).ToArray(), now, v => Reset(x => x.Shown = v));
        }
        r.Tick("Played only", "Shown only while the effect is played once, as Play on its right-click menu does", _l.OnPlay, v => Set(x => x.OnPlay = v));
        r.Done();
    }

    void Shown(string lasts)
    {
        var r = Rows("Time");
        r.Number("Starts", "Seconds into the round it comes", _l.Starts, v => Reset(x => x.Starts = v), 0, 120);
        r.Number("Lasts", lasts, _l.Lasts, v => Reset(x => x.Lasts = v), 0, 120);
        r.Number("Fade in", "Seconds it takes to come", _l.FadeIn, v => Set(x => x.FadeIn = v), 0, 120);
        r.Number("Fade out", "Seconds it takes to go", _l.FadeOut, v => Set(x => x.FadeOut = v), 0, 120);
        r.Done();
    }

    void Change(string colours, string grows, string? turns)
    {
        var r = Rows("Change");
        bool particles = _l.Particles != null;
        IReadOnlyList<EffectStop> stops = (IReadOnlyList<EffectStop>?)_l.Colours ?? (particles ? ParticlesDef.UsualColours : Array.Empty<EffectStop>());
        IReadOnlyList<EffectKey> keys = (IReadOnlyList<EffectKey>?)_l.Grows ?? (particles ? ParticlesDef.UsualGrows : Array.Empty<EffectKey>());
        r.Stops("Colours", colours, EffectRows.OverTime, stops, v => Set(x => x.Colours = v.Count > 0 ? v : null), Rebuild, mayBeNone: !particles);
        if (grows.Length > 0) r.Keys("Grows", grows, keys, v => Set(x => x.Grows = v.Count > 0 ? v : null), Rebuild, mayBeNone: !particles);
        if (turns != null) r.Number("Turns", turns, _l.Turns, v => Set(x => x.Turns = v), -720, 720);
        r.Tick("Takes the colour", TakesTip, _l.Tinted, v => Set(x => x.Tinted = v));
        r.Done();
    }

    void Particles(ParticlesDef p)
    {
        void Put(Action<ParticlesDef> change) => Set(x => change(x.Particles!));
        bool rides = _carried && Where == EffectLayerDef.AtHead, fed = _carried && !rides, after = _carried && Where is EffectLayerDef.WhereItLands or EffectLayerDef.WhereItStarts;
        var r = Rows("Place");
        r.Point("At", _carried ? "Moved by this from each one, in " + Units : "The middle of where they appear, in " + Units, p.At, v => Put(x => x.At = v));
        if (!_carried)
        {
            r.Choice("From", "What they are given off from", Sources, p.Shape ?? "", v => Put(x => x.Shape = v.Length == 0 ? null : v));
            r.Point("Box", "Half its size: a ball takes the largest, a ring its width across and its height", p.Box, v => Put(x => x.Box = v));
        }
        if (!rides)
        {
            r.Point("Heading", "The way they set off", p.Dir, v => Put(x => x.Dir = v));
            r.Slide("Cone", "Degrees they stray from the heading: 180 is every way", p.Spread, 0, 180, v => Put(x => x.Spread = v));
            r.Tick("Flat", "The cone is flattened to a fan", p.Flat, v => Put(x => x.Flat = v));
        }
        r.Done();

        if (!_carried || after)
        {
            r = Rows("Time");
            r.Number("Starts", after ? "Seconds after that it begins" : "Seconds into the round it begins giving them off", _l.Starts, v => Reset(x => x.Starts = v), 0, 120);
            r.Number("Lasts", after ? "Seconds each keeps giving them off" : "Seconds it keeps giving them off; 0 for the whole round", _l.Lasts, v => Reset(x => x.Lasts = v), 0, 120);
            r.Done();
        }

        Change(rides ? "Its colour over the flight" : "Its colour over each one's life", rides ? "Its size over the flight" : "Its size over each one's life", rides ? null : "Degrees a second each one turns");

        r = Rows("Emission");
        r.Choice("Picture", "What each one is drawn as", Sprites, p.Sprite, v => Put(x => x.Sprite = v));
        if (!rides)
        {
            r.Number("Count", fed ? "How many each one gives off at a time, or in all when it gives them off in less time than they last" : "How many there are at a time", p.Amount,
                v => Put(x => x.Amount = (int)Math.Round(v)), 1, 900);
            r.Number("Each lasts", "Seconds each one lasts", p.Life, v => Reset(x => x.Particles!.Life = v), 0.05, 120);
        }
        r.Pair("Size", "Smallest and largest, in " + Units, p.SizeMin, p.SizeMax, (a, b) => Put(x => (x.SizeMin, x.SizeMax) = (a, b)), 0);
        r.Tick("Adds light", "Drawn as light over what is behind it: fire, sparks, flashes", p.Add, v => Put(x => x.Add = v));
        if (!rides) r.Tick("Lit in the dark", "Not darkened by the table's light", p.Lit, v => Put(x => x.Lit = v));
        r.Done();
        if (rides) return;

        r = Rows("Motion");
        r.Pair("Speed", "Slowest and fastest at the start, in units a second", p.SpeedMin, p.SpeedMax, (a, b) => Put(x => (x.SpeedMin, x.SpeedMax) = (a, b)), 0);
        r.Number("Gravity", "Pull each second: above 0 lifts them, below 0 drops them", p.Gravity, v => Put(x => x.Gravity = v));
        r.Number("Drag", "How fast they lose their speed", p.Damp, v => Put(x => x.Damp = v), 0);
        r.Slide("Swirl", "How much the air tumbles them", p.Turb, 0, 4, v => Put(x => x.Turb = v));
        r.Slide("Wind", "How much the scenario's wind carries them", p.Drift, 0, 3, v => Put(x => x.Drift = v));
        r.Choice("Smoke", "Whether it behaves as smoke in the wind", Smokes, p.Smoke ?? "", v => Put(x => x.Smoke = v.Length == 0 ? null : v));
        r.Done();

        r = Rows("Look");
        r.Pair("Streak", "Width and length of a streak lying along its flight; 0 leaves it a picture facing the eye", p.StretchWidth, p.StretchLength, (a, b) => Put(x => (x.StretchWidth, x.StretchLength) = (a, b)), 0);
        r.Tick("Soft edge", "Fades where it meets the ground and the pieces", p.Soft, v => Put(x => x.Soft = v));
        r.Tick("Lying", "Lies flat on the ground", p.Lying, v => Put(x => x.Lying = v));
        r.Done();
    }

    void Line(EffectLineDef d)
    {
        void Put(Action<EffectLineDef> change) => Set(x => change(x.Line!));
        EffectRows r;
        if (!_carried)
        {
            r = Rows("Place");
            r.Point("From", "Where it starts, in " + Units, d.From, v => Put(x => x.From = v));
            r.Point("To", "Where it ends", d.To, v => Put(x => x.To = v));
            r.Choice("Path", "The way it runs between them", Paths, d.Path ?? "", v => Reset(x => x.Line!.Path = v.Length == 0 ? null : v));
            if (d.Path != null) r.Number("Bend", "How far it strays from the straight way; a bowed line rises by it", d.Bend, v => Put(x => x.Bend = v));
            if (d.Path is EffectLineDef.Jagged or EffectLineDef.Waving) r.Number("Bends", "How many jags or waves it has", d.Bends, v => Put(x => x.Bends = (int)Math.Round(v)), 1, 30);
            if (d.Path == EffectLineDef.Jagged) r.Number("Strikes", "Times a second it strikes anew; 0 keeps it still", d.Strikes, v => Put(x => x.Strikes = v), 0, 60);
            r.Done();
            Shown("Seconds it shows each round; 0 for the whole round");
            Change("Its colour over the time it shows", "Its width over the time it shows", "Degrees a second it turns about its middle");
        }
        else
        {
            r = Rows("Time");
            r.Number("Lasts", "Seconds the line stays behind each one", _l.Lasts, v => Reset(x => x.Lasts = v), 0.05, 120);
            r.Done();
        }

        r = Rows("Line");
        r.Number("Width", "How wide it is at its start, in " + Units, d.Width, v => Put(x => x.Width = v), 0.001);
        r.Number("Widens", "How many times wider it is by its end; below 0 narrows it", d.Widens, v => Put(x => x.Widens = v), -0.95, 40);
        r.Stops("Across", "Its colours from its middle to its edge", Across, d.Across, v => Put(x => x.Across = v), Rebuild, mayBeNone: false);
        r.Choice("Along", "The marks running along it", Alongs, d.Along ?? "", v => Put(x => x.Along = v.Length == 0 ? null : v));
        r.Slide("Strength", "How strong the marks are", d.Strength, 0, 1, v => Put(x => x.Strength = v));
        r.Number("Mark size", "How long one mark is, in " + Units, d.PatternSize, v => Put(x => x.PatternSize = v), 0.01, 100);
        r.Number("Run", "How fast the marks run, and a wavy line its waves; below 0 runs them back", d.Run, v => Put(x => x.Run = v), -20, 20);
        r.Slide("Glow", "How much light it adds", d.Glow, 0, 4, v => Put(x => x.Glow = v));
        r.Slide("Body", "How much it covers what is behind it", d.Body, 0, 1, v => Put(x => x.Body = v));
        r.Tick("Lit in the dark", "Not darkened by the table's light", d.Lit, v => Put(x => x.Lit = v));
        if (_carried)
        {
            r.Number("Wavy", "How far it strays from the flight as it ages", d.Wavy, v => Put(x => x.Wavy = v), 0);
            r.Number("Rise", "Units a second it climbs, or sinks below 0", d.Rise, v => Put(x => x.Rise = v));
            r.Slide("Wind", "How much the scenario's wind carries it", d.Drift, 0, 3, v => Put(x => x.Drift = v));
            r.Tick("Takes the colour", TakesTip, _l.Tinted, v => Set(x => x.Tinted = v));
        }
        else
        {
            r.Slide("Flicker", "How unsteady it is", d.Flicker, 0, 1, v => Put(x => x.Flicker = v));
            r.Slide("Soft start", "How much of its length it takes to appear", d.SoftStart, 0, 1, v => Put(x => x.SoftStart = v));
            r.Slide("Soft end", "How much of its length it takes to end", d.SoftEnd, 0, 1, v => Put(x => x.SoftEnd = v));
            r.Number("Lights", "How far it lights the table; 0 for none", d.Light, v => Put(x => x.Light = v), 0);
        }
        r.Done();
    }

    void Surface(SurfaceDef d)
    {
        void Put(Action<SurfaceDef> change) => Set(x => change(x.Surface!));
        var r = Rows("Place");
        r.Point("At", _carried ? "Moved by this from each one, in " + Units : "The middle of its foot, in " + Units, d.At, v => Put(x => x.At = v));
        r.Point("Size", "Across, high and deep", d.Size, v => Put(x => x.Size = v));
        r.Number("Facing", "Degrees it is turned about its upright", d.Facing, v => Put(x => x.Facing = v), -360, 360);
        r.Number("Lean", "Degrees it leans from upright", d.Lean, v => Put(x => x.Lean = v), -180, 180);
        r.Done();
        Shown(_carried ? "Seconds each one shows" : "Seconds it shows each round; 0 for the whole round");
        Change("Its colour over the time it shows", "Its size over the time it shows", "Degrees a second it turns");

        r = Rows("Surface");
        r.Choice("Shape", "The surface it is drawn on", Shapes, d.Shape, v => Put(x => x.Shape = v));
        r.Colour("Colour", "Its colour", d.Colour, v => Put(x => x.Colour = v));
        r.Slide("Fill", "How much of it shows over the whole surface", d.Fill, 0, 1, v => Put(x => x.Fill = v));
        r.Slide("Rim", "How bright its edge is, seen side on", d.Rim, 0, 4, v => Put(x => x.Rim = v));
        r.Slide("Rim width", "How far in the edge reaches", d.RimWidth, 0.02, 1, v => Put(x => x.RimWidth = v));
        r.Slide("Fades", "How much it thins towards its top", d.Fade, 0, 1, v => Put(x => x.Fade = v));
        r.Choice("Pattern", "The marks moving over it", Patterns, d.Pattern ?? "", v => Put(x => x.Pattern = v.Length == 0 ? null : v));
        r.Slide("Strength", "How strong the marks are", d.Strength, 0, 1, v => Put(x => x.Strength = v));
        r.Number("Mark size", "How large the marks are", d.PatternSize, v => Put(x => x.PatternSize = v), 0.05, 20);
        r.Number("Mark speed", "How fast they move", d.PatternSpeed, v => Put(x => x.PatternSpeed = v), -20, 20);
        r.Slide("Glow", "How much light it adds", d.Glow, 0, 4, v => Put(x => x.Glow = v));
        r.Number("Lights", "How far it lights the table; 0 for none", d.Light, v => Put(x => x.Light = v), 0);
        r.Done();
    }

    void Light(GlowDef d)
    {
        void Put(Action<GlowDef> change) => Set(x => change(x.Light!));
        EffectRows r;
        if (!_carried)
        {
            r = Rows("Place");
            r.Point("At", "Where it hangs, in " + Units, d.At, v => Put(x => x.At = v));
            r.Done();
            Shown("Seconds it shines each round; 0 for the whole round");
            Change("Its colour and strength over the time it shines", "", null);
        }
        r = Rows("Light");
        r.Colour("Colour", "Its colour", d.Colour, v => Put(x => x.Colour = v));
        r.Number("Range", "How far it reaches", d.Range, v => Put(x => x.Range = v), 0.1);
        if (!_carried)
        {
            r.Slide("Energy", "How bright it is", d.Energy, 0, 16, v => Put(x => x.Energy = v));
            r.Slide("Flicker", "How unsteady it is", d.Flicker, 0, 1, v => Put(x => x.Flicker = v));
        }
        else r.Tick("Takes the colour", TakesTip, _l.Tinted, v => Set(x => x.Tinted = v));
        r.Done();
    }

    void Flight(FlightDef d)
    {
        void Put(Action<FlightDef> change) => Set(x => change(x.Flight!));
        var r = Rows("Place");
        r.Point("From", "Where they start, in " + Units, d.From, v => Put(x => x.From = v));
        r.Point("From box", "Half the size of the box they start in", d.FromBox, v => Put(x => x.FromBox = v));
        r.Point("To", "The middle of where they land", d.To, v => Put(x => x.To = v));
        r.Point("To box", "Half the size of the box they land in", d.ToBox, v => Put(x => x.ToBox = v));
        r.Done();

        r = Rows("Time");
        r.Number("Starts", "Seconds into the round they set off", _l.Starts, v => Reset(x => x.Starts = v), 0, 120);
        r.Number("Lasts", "Seconds from start to landing", _l.Lasts, v => Reset(x => x.Lasts = v), 0.1, 60);
        r.Slide("Varies", "How unequal the flights are", d.Varies, 0, 0.9, v => Put(x => x.Varies = v));
        r.Slide("Stagger", "0 starts them together, 1 spreads the starts over the round", d.Stagger, 0, 1, v => Put(x => x.Stagger = v));
        r.Done();

        r = Rows("Flight");
        r.Number("Count", "How many fly each round", d.Count, v => Put(x => x.Count = (int)Math.Round(v)), 1, 240);
        r.Number("Arc", "Height added at mid flight", d.Arc, v => Put(x => x.Arc = v));
        r.Slide("Drop", "1 comes down at a steady rate, 2 as a thing falls", d.Drop, 0.2, 4, v => Put(x => x.Drop = v));
        r.Slide("Slows", "1 keeps its speed, more starts fast and slows in the air", d.Ease, 0.2, 4, v => Put(x => x.Ease = v));
        r.Number("Weaves", "How far they weave from side to side", d.Wobble, v => Put(x => x.Wobble = v), 0);
        r.Done();
    }
}
