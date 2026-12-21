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

    public void Keys(string label, string tip, List<EffectKey> keys, Action<List<EffectKey>> put, Action rebuild)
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
            line.AddChild(Remove(now.Count > 1, () => { now.RemoveAt(at); Relist(); }));
            box.AddChild(line);
        }
        box.AddChild(More(() => { now.Add(now.Count > 0 ? now[^1] with { At = 1 } : new EffectKey(1, 1)); Relist(); }));
        _form.AddChild(box);
    }

    public void Stops(string label, string tip, List<EffectStop> stops, Action<List<EffectStop>> put, Action rebuild)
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
        if (now.Count > 0) Paint();
        box.AddChild(strip);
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
            line.AddChild(Field(now[at].At, When, v => { now[at] = now[at] with { At = v }; Repaint(); }, 0, 1));
            var colour = Ui.ColourField(Coords.ParseColor(now[at].Colour, Colors.White), "Its colour then; see-through counts", alpha: true);
            colour.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Ui.WhenPicked(colour, c => { now[at] = now[at] with { Colour = "#" + c.ToHtml(true).ToUpperInvariant() }; Repaint(); });
            line.AddChild(colour);
            line.AddChild(Remove(now.Count > 1, () => { now.RemoveAt(at); Relist(); }));
            box.AddChild(line);
        }
        box.AddChild(More(() => { now.Add(now.Count > 0 ? now[^1] with { At = 1 } : new EffectStop(1, "#FFFFFFFF")); Relist(); }));
        _form.AddChild(box);
    }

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

internal static class EffectLayerForms
{
    const string Units = "map units at the piece's size";

    static readonly (string Id, string Name)[] Sprites =
    {
        ("puff", "Puff"), ("mist", "Mist"), ("dust", "Dust"), ("flame", "Flame"), ("flash", "Flash"), ("spark", "Spark"), ("streak", "Streak"), ("drop", "Drop"), (ParticlesDef.OwnPicture, "Its own picture"),
    };
    static readonly (string Id, string Name)[] Smokes = { ("", "No"), (ParticlesDef.ColdSmoke, "Cold, rides the wind"), (ParticlesDef.HotSmoke, "Hot, rises") };
    static readonly (string Id, string Name)[] Shapes = { (ShellDef.Dome, "Dome"), (ShellDef.Ball, "Ball"), (ShellDef.Block, "Box") };
    static readonly (string Id, string Name)[] Modes = { (GlowDef.Steady, "Steady"), (GlowDef.Flickers, "Flickers"), (GlowDef.Pulses, "Pulses each round") };

    public static void Particles(Inspector i, VBoxContainer page, ParticlesDef p, Action<Action<ParticlesDef>> edit, bool fed = false)
    {
        var rebuild = i.Rebuild;
        var r = new EffectRows(i.Section(page, "Emission"));
        r.Choice("Picture", "What each particle is drawn as", Sprites, p.Sprite, v => edit(x => x.Sprite = v));
        r.Number("Count", fed ? "How many each shot gives off at a time" : "How many there are at a time", p.Amount, v => edit(x => x.Amount = (int)Math.Round(v)), 1, 900);
        r.Number("Lasts", "Seconds each one lasts", p.Life, v => edit(x => x.Life = v), 0.05, 120);
        if (!fed)
        {
            r.Slide("At once", "0 gives them off steadily, 1 all together at the start of each round", p.Burst, 0, 1, v => edit(x => x.Burst = v));
            r.Slide("Starts", "How far into the round a burst goes off", p.Offset, 0, 1, v => edit(x => x.Offset = v));
        }
        r.Tick("Adds light", "Drawn as light over what is behind it: fire, sparks, flashes", p.Add, v => edit(x => x.Add = v));
        r.Tick("Lit in the dark", "Not darkened by the table's light", p.Lit, v => edit(x => x.Lit = v));
        r.Tick("Takes the colour", "Multiplied by the effect's colour, and by a placed piece's tint", p.Tinted, v => edit(x => x.Tinted = v));
        r.Done();

        r = new EffectRows(i.Section(page, "Place"));
        r.Point("At", fed ? "Moved by this from each shot, in " + Units : "The middle of where they appear, in " + Units, p.At, v => edit(x => x.At = v));
        if (!fed) r.Point("Box", "Half the size of the box they appear in", p.Box, v => edit(x => x.Box = v));
        r.Point("Heading", "The way they set off", p.Dir, v => edit(x => x.Dir = v));
        r.Slide("Cone", "Degrees they stray from the heading: 180 is every way", p.Spread, 0, 180, v => edit(x => x.Spread = v));
        r.Tick("Flat", "The cone is flattened to a fan", p.Flat, v => edit(x => x.Flat = v));
        r.Done();

        r = new EffectRows(i.Section(page, "Motion"));
        r.Pair("Speed", "Slowest and fastest at the start, in units a second", p.SpeedMin, p.SpeedMax, (a, b) => edit(x => (x.SpeedMin, x.SpeedMax) = (a, b)), 0);
        r.Number("Gravity", "Pull each second: above 0 lifts them, below 0 drops them", p.Gravity, v => edit(x => x.Gravity = v));
        r.Number("Drag", "How fast they lose their speed", p.Damp, v => edit(x => x.Damp = v), 0);
        r.Number("Spin", "Degrees a second they turn", p.Spin, v => edit(x => x.Spin = v), 0, 720);
        r.Slide("Swirl", "How much the air tumbles them", p.Turb, 0, 4, v => edit(x => x.Turb = v));
        r.Slide("Wind", "How much the scenario's wind carries them", p.Drift, 0, 3, v => edit(x => x.Drift = v));
        r.Choice("Smoke", "Whether it behaves as smoke in the wind", Smokes, p.Smoke ?? "", v => edit(x => x.Smoke = v.Length == 0 ? null : v));
        r.Done();

        r = new EffectRows(i.Section(page, "Look"));
        r.Pair("Size", "Smallest and largest, in " + Units, p.SizeMin, p.SizeMax, (a, b) => edit(x => (x.SizeMin, x.SizeMax) = (a, b)), 0);
        r.Keys("Grows", "Its size over its life", p.Grow, v => edit(x => x.Grow = v), rebuild);
        r.Stops("Colours", "Its colour over its life", p.Colours, v => edit(x => x.Colours = v), rebuild);
        r.Pair("Streak", "Width and length of a streak lying along its flight; 0 leaves it a picture facing the eye", p.StretchWidth, p.StretchLength, (a, b) => edit(x => (x.StretchWidth, x.StretchLength) = (a, b)), 0);
        r.Tick("Soft edge", "Fades where it meets the ground and the pieces", p.Soft, v => edit(x => x.Soft = v));
        r.Tick("Lying", "Lies flat on the ground", p.Lying, v => edit(x => x.Lying = v));
        r.Done();
    }

    public static void Shots(Inspector i, VBoxContainer page, ShotsDef s, Action<Action<ShotsDef>> edit)
    {
        var r = new EffectRows(i.Section(page, "Shots"));
        r.Number("Count", "How many fly each round", s.Count, v => edit(x => x.Count = (int)Math.Round(v)), 1, 240);
        r.Point("From", "Where they start, in " + Units, s.From, v => edit(x => x.From = v));
        r.Point("From box", "Half the size of the box they start in", s.FromBox, v => edit(x => x.FromBox = v));
        r.Point("To", "The middle of where they land", s.To, v => edit(x => x.To = v));
        r.Point("To box", "Half the size of the box they land in", s.ToBox, v => edit(x => x.ToBox = v));
        r.Number("Flight", "Seconds from start to landing", s.Flight, v => edit(x => x.Flight = v), 0.1, 60);
        r.Slide("Varies", "How unequal the flights are", s.FlightVaries, 0, 0.9, v => edit(x => x.FlightVaries = v));
        r.Slide("Stagger", "0 starts them together, 1 spreads the starts over the round", s.Stagger, 0, 1, v => edit(x => x.Stagger = v));
        r.Number("Arc", "Height added at mid flight", s.Arc, v => edit(x => x.Arc = v));
        r.Slide("Drop", "1 comes down at a steady rate, 2 as a thing falls", s.Drop, 0.2, 4, v => edit(x => x.Drop = v));
        r.Slide("Slows", "1 keeps its speed, more starts fast and slows in the air", s.Ease, 0.2, 4, v => edit(x => x.Ease = v));
        r.Number("Wobble", "How far they weave from side to side", s.Wobble, v => edit(x => x.Wobble = v), 0);
        r.Done();

        r = new EffectRows(i.Section(page, "Head"));
        r.Number("Size", "The glowing head of each shot; 0 for none", s.HeadSize, v => edit(x => x.HeadSize = v), 0);
        r.Colour("Colour", "The head's colour", s.HeadColour, v => edit(x => x.HeadColour = v));
        r.Number("Light", "How far the shots light the table; 0 for none", s.HeadLight, v => edit(x => x.HeadLight = v), 0);
        r.Number("Flash", "Size of the flash where each lands; 0 for none", s.Flash, v => edit(x => x.Flash = v), 0);
        r.Colour("Flash colour", "The landing flash's colour", s.FlashColour, v => edit(x => x.FlashColour = v));
        r.Number("Burns", "Seconds the landing particles keep going where each landed", s.Burns, v => edit(x => x.Burns = v), 0, 60);
        r.Done();
    }

    public static void Tail(Inspector i, VBoxContainer page, TailDef t, Action<Action<TailDef>> edit)
    {
        var r = new EffectRows(i.Section(page, "Tail"));
        r.Number("Lasts", "Seconds the line stays behind each shot", t.Seconds, v => edit(x => x.Seconds = v), 0.05, 120);
        r.Number("Width", "How wide it starts, in " + Units, t.Width, v => edit(x => x.Width = v), 0);
        r.Number("Widens", "How many times wider it is by its end", t.Widens, v => edit(x => x.Widens = v), 0, 40);
        r.Colour("Colour", "Its colour; see-through counts", t.Colour, v => edit(x => x.Colour = v));
        r.Slide("Glow", "0 is smoke that covers what is behind it, 1 is light", t.Glow, 0, 1, v => edit(x => x.Glow = v));
        r.Slide("Ragged", "How torn it is as it ages", t.Ragged, 0, 1, v => edit(x => x.Ragged = v));
        r.Number("Wavy", "How far it strays from the flight as it ages", t.Wavy, v => edit(x => x.Wavy = v), 0);
        r.Number("Rise", "Units a second it climbs, or sinks below 0", t.Rise, v => edit(x => x.Rise = v));
        r.Slide("Wind", "How much the scenario's wind carries it", t.Drift, 0, 3, v => edit(x => x.Drift = v));
        r.Tick("Lit in the dark", "Not darkened by the table's light", t.Lit, v => edit(x => x.Lit = v));
        r.Done();
    }

    public static void Beam(Inspector i, VBoxContainer page, BeamDef b, Action<Action<BeamDef>> edit)
    {
        var r = new EffectRows(i.Section(page, "Beam"));
        r.Point("From", "Where it starts, in " + Units, b.From, v => edit(x => x.From = v));
        r.Point("To", "Where it ends", b.To, v => edit(x => x.To = v));
        r.Number("Width", "How wide its glow is", b.Width, v => edit(x => x.Width = v), 0.001);
        r.Number("Widens", "How many times wider it is at its end; below 0 narrows it", b.Widen, v => edit(x => x.Widen = v), -0.95, 8);
        r.Colour("Colour", "The glow round it", b.Colour, v => edit(x => x.Colour = v));
        r.Colour("Core colour", "The bright line down its middle", b.CoreColour, v => edit(x => x.CoreColour = v));
        r.Slide("Core", "How much of the width the bright line takes", b.Core, 0.02, 1, v => edit(x => x.Core = v));
        r.Slide("Glow", "How much light it adds", b.Glow, 0, 4, v => edit(x => x.Glow = v));
        r.Slide("Body", "How solid its colour stays over a bright ground", b.Body, 0, 1, v => edit(x => x.Body = v));
        r.Slide("Flicker", "How unsteady it is", b.Flicker, 0, 1, v => edit(x => x.Flicker = v));
        r.Slide("Haze", "Streaks running along it", b.Haze, 0, 1, v => edit(x => x.Haze = v));
        r.Number("Run", "How fast the streaks run; below 0 runs them back", b.Run, v => edit(x => x.Run = v), -20, 20);
        r.Slide("Fade in", "How much of its length it takes to appear", b.FadeIn, 0, 1, v => edit(x => x.FadeIn = v));
        r.Slide("Fade out", "How much of its length it takes to end", b.FadeOut, 0, 1, v => edit(x => x.FadeOut = v));
        r.Number("Lit for", "Seconds it shines each round; 0 keeps it shining", b.On, v => edit(x => x.On = v), 0, 120);
        r.Number("Light", "How far it lights the table; 0 for none", b.Light, v => edit(x => x.Light = v), 0);
        r.Tick("Takes the colour", "Multiplied by the effect's colour, and by a placed piece's tint", b.Tinted, v => edit(x => x.Tinted = v));
        r.Done();
    }

    public static void Shell(Inspector i, VBoxContainer page, ShellDef s, Action<Action<ShellDef>> edit)
    {
        var r = new EffectRows(i.Section(page, "Shell"));
        r.Choice("Shape", "The surface it is drawn on", Shapes, s.Shape, v => edit(x => x.Shape = v));
        r.Point("At", "The middle of its foot, in " + Units, s.At, v => edit(x => x.At = v));
        r.Point("Size", "Across, high and deep", s.Size, v => edit(x => x.Size = v));
        r.Colour("Colour", "Its colour", s.Colour, v => edit(x => x.Colour = v));
        r.Slide("Fill", "How much of it shows over the whole surface", s.Fill, 0, 1, v => edit(x => x.Fill = v));
        r.Slide("Rim", "How bright its edge is, seen side on", s.Rim, 0, 4, v => edit(x => x.Rim = v));
        r.Slide("Rim width", "How far in the edge reaches", s.RimWidth, 0.02, 1, v => edit(x => x.RimWidth = v));
        r.Slide("Ripple", "Threads of light crawling over it", s.Ripple, 0, 1, v => edit(x => x.Ripple = v));
        r.Number("Ripple size", "How large the threads are", s.RippleSize, v => edit(x => x.RippleSize = v), 0.05, 20);
        r.Number("Ripple speed", "How fast they crawl", s.RippleSpeed, v => edit(x => x.RippleSpeed = v), -20, 20);
        r.Slide("Glow", "How much light it adds", s.Glow, 0, 4, v => edit(x => x.Glow = v));
        r.Number("Flash", "Seconds a flash takes to fade, each round; 0 keeps it shown", s.Flash, v => edit(x => x.Flash = v), 0, 120);
        r.Number("Light", "How far it lights the table; 0 for none", s.Light, v => edit(x => x.Light = v), 0);
        r.Tick("Takes the colour", "Multiplied by the effect's colour, and by a placed piece's tint", s.Tinted, v => edit(x => x.Tinted = v));
        r.Done();
    }

    public static void Light(Inspector i, VBoxContainer page, GlowDef g, Action<Action<GlowDef>> edit)
    {
        var r = new EffectRows(i.Section(page, "Light"));
        r.Point("At", "Where it hangs, in " + Units, g.At, v => edit(x => x.At = v));
        r.Colour("Colour", "Its colour", g.Colour, v => edit(x => x.Colour = v));
        r.Number("Range", "How far it reaches", g.Range, v => edit(x => x.Range = v), 0.1);
        r.Slide("Energy", "How bright it is", g.Energy, 0, 16, v => edit(x => x.Energy = v));
        r.Choice("Mode", "How it shines", Modes, g.Mode, v => edit(x => x.Mode = v));
        r.Done();
    }
}
