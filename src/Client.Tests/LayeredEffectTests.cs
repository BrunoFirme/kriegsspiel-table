using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.Client.Tests;

public class LayeredEffectTests
{
    static readonly Rgba White = Rgba.White;
    const float Close = 0.0001f;

    static EffectDef Made(params EffectLayerDef[] layers) => new() { Kind = EffectDef.LayersKind, Layers = layers.ToList(), MadeAt = new Size2(4, 2), Every = 5 };

    static EffectPlan Plan(EffectDef e, float w = 4, float h = 2, float phase = 0.3f, Rgba? colour = null, bool playing = false) =>
        EffectRecipe.Plan(e, w, h, phase, colour ?? White, false, null, playing);

    static EffectLayerDef Smoke(Action<EffectLayerDef>? set = null)
    {
        var l = new EffectLayerDef
        {
            Name = "Smoke", Particles = new ParticlesDef { Amount = 20, Life = 2, At = new Vec3(1, 0.5, -1), Box = new Vec3(2, 0.1, 1), SpeedMin = 0.2, SpeedMax = 0.6, SizeMin = 0.3, SizeMax = 0.5 },
        };
        set?.Invoke(l);
        return l;
    }

    static EffectLayerDef Flight(Action<EffectLayerDef>? set = null)
    {
        var l = new EffectLayerDef { Name = "Shots", Lasts = 2, Flight = new FlightDef { Count = 30, From = new Vec3(0, 3, 0), To = new Vec3(0, 0, 0), ToBox = new Vec3(1.5, 0, 0.8) } };
        set?.Invoke(l);
        return l;
    }

    static EffectLayerDef Line(Action<EffectLayerDef>? set = null)
    {
        var l = new EffectLayerDef { Name = "Line", Line = new EffectLineDef { From = new Vec3(0, 0.2, 1), To = new Vec3(0, 0.2, -1), Width = 0.4 } };
        set?.Invoke(l);
        return l;
    }

    static EffectLayerDef Surface(Action<EffectLayerDef>? set = null)
    {
        var l = new EffectLayerDef { Name = "Field", Surface = new SurfaceDef() };
        set?.Invoke(l);
        return l;
    }

    static EffectLayerDef Carried(string shown, Action<EffectLayerDef>? set = null)
    {
        var l = new EffectLayerDef { Name = shown, Shown = shown, Particles = new ParticlesDef { Amount = 5, Life = 0.5, SpeedMax = 1 } };
        set?.Invoke(l);
        return l;
    }

    [Fact]
    public void An_effect_of_layers_is_planned_from_them_and_a_kind_s_recipe_is_left_as_it_was()
    {
        var plan = Plan(Made(Smoke(), Flight(), Line(), Surface(), new EffectLayerDef { Light = new GlowDef() }));
        Assert.Single(plan.Layers);
        Assert.Single(plan.Volleys);
        Assert.Single(plan.Lines);
        Assert.Single(plan.Surfaces);
        Assert.Single(plan.Lights);
        var recipe = Plan(new EffectDef { Kind = "smoke" });
        Assert.NotEmpty(recipe.Layers);
        Assert.Empty(recipe.Volleys);
        Assert.Empty(recipe.Lines);
        Assert.Empty(recipe.Surfaces);
        Assert.Empty(Plan(Made()).Layers);
        Assert.Empty(Plan(new EffectDef { Kind = EffectDef.LayersKind }).Layers);
    }

    [Fact]
    public void Layers_are_as_drawn_at_the_size_they_were_made_at_and_grow_with_the_placed_piece()
    {
        var e = Made(Smoke(), Line());
        var made = Plan(e);
        var smoke = made.Layers[0];
        Assert.Equal(new System.Numerics.Vector3(1, 0.5f, -1), smoke.At);
        Assert.Equal(new System.Numerics.Vector3(2, 0.1f, 1), smoke.Box);
        Assert.Equal(0.3f, smoke.SMin, Close);
        Assert.Equal(0.6f, smoke.VMax, Close);
        Assert.Equal(20, smoke.Amount);
        var twice = Plan(e, w: 8, h: 4);
        Assert.Equal(new System.Numerics.Vector3(2, 1, -2), twice.Layers[0].At);
        Assert.Equal(0.6f, twice.Layers[0].SMin, Close);
        Assert.Equal(1.2f, twice.Layers[0].VMax, Close);
        Assert.Equal(20, twice.Layers[0].Amount);
        Assert.Equal(0.8f, twice.Lines[0].Width, Close);
        Assert.Equal(-2, twice.Lines[0].To.Z, Close);
        var longer = Plan(e, w: 4, h: 8);
        Assert.Equal(1, longer.Layers[0].At.X, Close);
        Assert.Equal(-4, longer.Layers[0].At.Z, Close);
        Assert.Equal(0.6f, longer.Layers[0].SMin, Close);
    }

    [Fact]
    public void The_effect_s_own_sliders_act_on_every_layer()
    {
        var e = Made(Smoke(), Flight());
        var plain = Plan(e);
        e.Amount = 2;
        e.Puff = 3;
        e.Height = 2;
        e.Speed = 1.5;
        var turned = Plan(e);
        Assert.Equal(plain.Layers[0].Amount * 2, turned.Layers[0].Amount);
        Assert.Equal(plain.Volleys[0].Shots.Count * 2, turned.Volleys[0].Shots.Count);
        Assert.Equal(plain.Layers[0].SMax * 3, turned.Layers[0].SMax, Close);
        Assert.Equal(plain.Layers[0].At.Y * 2, turned.Layers[0].At.Y, Close);
        Assert.Equal(plain.Volleys[0].Shots.Max(s => s.From.Y) * 2, turned.Volleys[0].Shots.Max(s => s.From.Y), 0.01f);
        Assert.Equal(1.5, turned.Speed);
    }

    [Fact]
    public void Particles_given_a_time_go_off_then_each_round_and_are_gone_by_the_end_of_their_own_life()
    {
        var e = Made(Smoke(l =>
        {
            (l.Starts, l.Lasts) = (1, 0.05);
            l.Particles!.Life = 0.5;
            l.Colours = new() { new(0, "#FFFFFFFF"), new(1, "#FFFFFF80") };
        }));
        var burst = Plan(e).Layers[0];
        Assert.Equal(5, burst.Life, Close);
        Assert.Equal(0.99f, burst.Explosive, Close);
        Assert.Equal((0.3f - 0.2f) * 5, burst.Start, 0.001f);
        var shown = burst.Ramp.Where(r => r.c.A > 0).ToList();
        Assert.NotEmpty(shown);
        Assert.All(shown, r => Assert.True(r.at <= 0.1f + Close, $"seen only for its own half second of the five: {r.at}"));
        Assert.Equal(0, burst.Ramp[^1].c.A);
        var slow = Plan(Made(Smoke(l => l.Lasts = 2))).Layers[0];
        Assert.Equal(0.6f, slow.Explosive, Close);
        var steady = Plan(Made(Smoke())).Layers[0];
        Assert.Equal(2, steady.Life, Close);
        Assert.Equal(0, steady.Explosive);
        Assert.True(steady.Start < 0, "a steady layer starts filled");
        var played = Plan(e, playing: true).Layers[0];
        Assert.Equal(4, played.Start, Close);
    }

    [Fact]
    public void A_layer_shows_from_its_start_for_as_long_as_it_lasts_and_fades_at_both_ends()
    {
        var span = new LayerSpan(1, 2, 0.5f, 1, 10);
        Assert.Equal(0, span.Shown(0.9f));
        Assert.Equal(0.5f, span.Shown(1.25f), Close);
        Assert.Equal(1, span.Shown(1.75f), Close);
        Assert.Equal(0.5f, span.Shown(2.5f), Close);
        Assert.Equal(0, span.Shown(3.01f));
        Assert.Equal(0.5f, span.Age(2), Close);
        var whole = new LayerSpan(0, 0, 0, 0, 10);
        Assert.True(whole.Always);
        Assert.Equal(1, whole.Shown(7));
        var late = new LayerSpan(4, 0, 0, 0, 10);
        Assert.Equal(6, late.Length, Close);
        Assert.Equal(0, late.Shown(3));
        Assert.Equal(1, late.Shown(9.9f));
    }

    [Fact]
    public void A_line_a_surface_and_a_light_change_colour_size_and_turn_over_the_time_they_show()
    {
        var e = Made(Surface(l =>
        {
            (l.Starts, l.Lasts, l.FadeOut, l.Turns) = (1, 2, 1, 90);
            l.Colours = new() { new(0, "#FF0000"), new(1, "#0000FF80") };
            l.Grows = new() { new(0, 0.5), new(1, 2) };
        }), Line(), new EffectLayerDef { Lasts = 1, Light = new GlowDef { Flicker = 0.5 } });
        var plan = Plan(e, phase: 0);
        var life = plan.Surfaces[0].Life;
        Assert.False(life.Still);
        Assert.Equal(0, life.At(0.5).Shown);
        var mid = life.At(2);
        Assert.Equal(0.75f, mid.Shown, 0.01f);
        Assert.Equal(0.5f, mid.Tint.R, 0.01f);
        Assert.Equal(0.5f, mid.Tint.B, 0.01f);
        Assert.Equal(1.25f, mid.Size, 0.01f);
        Assert.Equal(180, mid.Turned, 0.01f);
        Assert.Equal(0, life.At(3.5).Shown);
        Assert.True(plan.Lines[0].Life.Still, "a line with no time, change or turn has nothing to drive");
        Assert.Equal(1, plan.Lines[0].Life.At(3).Shown);
        Assert.Equal(0.5f, plan.Lights[0].Flicker);
        Assert.Equal(0, plan.Lights[0].Life!.At(2).Shown);
        Assert.Equal(1, plan.Lights[0].Life!.At(0.5).Shown);
    }

    [Fact]
    public void A_layer_marked_played_only_shows_while_the_effect_is_played_once_and_a_hidden_one_never()
    {
        var hit = Surface(l => (l.Name, l.OnPlay, l.Lasts) = ("Hit", true, 0.8));
        var gone = Surface(l => (l.Name, l.Hidden) = ("Gone", true));
        var e = Made(Surface(), hit, gone, Flight(l => l.Flight!.Layers.Add(Carried(EffectLayerDef.AtHead, c => c.OnPlay = true))));
        Assert.Single(Plan(e).Surfaces);
        Assert.Empty(Plan(e).Volleys[0].Riders);
        Assert.Equal(2, Plan(e, playing: true).Surfaces.Count);
        Assert.Single(Plan(e, playing: true).Volleys[0].Riders);
    }

    [Fact]
    public void A_layer_that_takes_the_colour_is_tinted_by_the_effect_s_and_the_rest_keep_their_own()
    {
        var red = new Rgba(1, 0, 0);
        static void Blue(EffectLayerDef l) => l.Line!.Across = new() { new(0, "#8080FF"), new(1, "#8080FF00") };
        var lamp = new EffectLayerDef { Tinted = true, Light = new GlowDef { Colour = "#8080FF" } };
        var e = Made(Line(l => { Blue(l); l.Tinted = true; }), Line(Blue), Surface(l => (l.Surface!.Colour, l.Tinted) = ("#8080FF", true)), lamp);
        var plan = Plan(e, colour: red);
        Assert.Equal(0, plan.Lines[0].Across[0].c.B, Close);
        Assert.True(plan.Lines[0].Across[0].c.R > 0.4f);
        Assert.Equal(1, plan.Lines[1].Across[0].c.B, Close);
        Assert.Equal(0, plan.Surfaces[0].Color.B, Close);
        Assert.Equal(0, plan.Lights[0].Color.B, Close);
        Assert.True(EffectKinds.HasTint(e));
        Assert.False(EffectKinds.HasTint(Made(Line())));
        Assert.True(EffectKinds.HasTint(Made(Flight(l => l.Flight!.Layers.Add(Carried(EffectLayerDef.Behind, c => c.Tinted = true))))));
    }

    [Fact]
    public void Lights_follow_the_effect_s_own_light_switch()
    {
        var e = Made(new EffectLayerDef { Light = new GlowDef() }, Line(l => l.Line!.Light = 4), Surface(l => l.Surface!.Light = 3),
            Flight(l => l.Flight!.Layers.Add(new EffectLayerDef { Light = new GlowDef { Range = 6 } })));
        var lit = Plan(e);
        Assert.Single(lit.Lights);
        Assert.True(lit.Lines[0].LightRange > 0 && lit.Surfaces[0].LightRange > 0 && lit.Volleys[0].LightRange > 0);
        e.Light = false;
        var dark = Plan(e);
        Assert.Empty(dark.Lights);
        Assert.Equal(0, dark.Lines[0].LightRange);
        Assert.Equal(0, dark.Surfaces[0].LightRange);
        Assert.Equal(0, dark.Volleys[0].LightRange);
        Assert.True(LayeredEffect.Lights(e));
        Assert.False(LayeredEffect.Lights(Made(Smoke(), Line())));
    }

    [Fact]
    public void Things_in_flight_land_inside_their_box_the_same_on_every_screen()
    {
        var e = Made(Flight(l => (l.Flight!.Varies, l.Flight.Stagger, l.Starts) = (0.3, 0.5, 1)));
        var a = Plan(e, phase: 0.4f).Volleys[0];
        var b = Plan(e, phase: 0.4f).Volleys[0];
        var other = Plan(e, phase: 0.7f).Volleys[0];
        Assert.Equal(30, a.Shots.Count);
        Assert.Equal(a.Shots, b.Shots);
        Assert.NotEqual(a.Shots, other.Shots);
        Assert.Equal(1, a.Starts);
        Assert.All(a.Shots, s =>
        {
            Assert.InRange(s.To.X, -1.5f - Close, 1.5f + Close);
            Assert.InRange(s.To.Z, -0.8f - Close, 0.8f + Close);
            Assert.Equal(0, s.To.Y, Close);
            Assert.InRange(s.Flight, 2 * 0.7f - Close, 2 * 1.3f + Close);
            Assert.InRange(s.Starts, 0, 5);
        });
        Assert.Equal((float)FlightDef.UsualSeconds, Plan(Made(Flight(l => l.Lasts = 0))).Volleys[0].Shots[0].Flight, Close);
    }

    [Fact]
    public void A_flight_carries_the_layers_put_inside_it_each_where_it_is_shown()
    {
        var e = Made(Flight(l =>
        {
            var inside = l.Flight!.Layers;
            inside.Add(Carried(EffectLayerDef.AtHead, c => (c.Particles!.Sprite, c.Particles.SizeMin, c.Particles.SizeMax, c.Colours) = ("flame", 0.2, 0.2, new() { new(0, "#FF0000"), new(1, "#00FF00") })));
            inside.Add(new EffectLayerDef { Name = "Tail", Lasts = 3, Line = new EffectLineDef { Width = 0.2, Glow = 0.25, Body = 0.75, Along = EffectLineDef.Torn, Strength = 0.5 } });
            inside.Add(Carried(EffectLayerDef.Behind));
            inside.Add(new EffectLayerDef { Name = "Unsaid", Particles = new ParticlesDef { Amount = 3, SpeedMax = 1 } });
            inside.Add(Carried(EffectLayerDef.WhereItLands, c => (c.Starts, c.Lasts, c.Particles!.Smoke) = (0.5, 3, ParticlesDef.HotSmoke)));
            var flashAt = new Vec3(0, 0.4, 0);
            inside.Add(Carried(EffectLayerDef.WhereItLands, c => (c.Name, c.Starts, c.Particles!.Amount, c.Particles.SpeedMax, c.Particles.Life, c.Particles.At) = ("Flash", 0.2, 1, 0, 0.28, flashAt)));
            inside.Add(Carried(EffectLayerDef.WhereItStarts));
            inside.Add(new EffectLayerDef { Name = "Glow", Light = new GlowDef { Range = 6, Colour = "#FF8000" } });
            inside.Add(Carried(EffectLayerDef.Behind, c => c.Hidden = true));
        }));
        var volley = Plan(e, w: 8, h: 4).Volleys[0];
        Assert.Equal(2, volley.Riders.Count);
        var head = volley.Riders[0];
        Assert.Equal((EffectLayerDef.AtHead, "flame", 0.4f), (head.When, head.Sprite, head.Size));
        Assert.Equal(1, head.Ramp[0].c.R);
        Assert.Equal(1, head.Ramp[^1].c.G);
        var flash = volley.Riders[1];
        Assert.Equal((EffectLayerDef.WhereItLands, 0.28f, 0.2f), (flash.When, flash.Seconds, flash.Delay));
        Assert.Equal(0, head.Delay);
        Assert.Equal(0.8f, flash.At.Y, Close);
        var tail = Assert.Single(volley.Tails);
        Assert.Equal((3f, 0.4f, 0.25f, 0.75f, EffectLineDef.Torn), (tail.Seconds, tail.Width, tail.Glow, tail.Body, tail.Along));
        Assert.Equal(2, volley.Trail.Count);
        Assert.Equal(2, volley.Feeds.Count);
        var landing = volley.Feeds[0];
        Assert.Equal((EffectLayerDef.WhereItLands, 0.5f, 3f), (landing.When, landing.Delay, landing.Seconds));
        Assert.Equal(SmokeHeat.Hot, landing.Layer.Heat);
        Assert.Equal(EffectLayerDef.WhereItStarts, volley.Feeds[1].When);
        Assert.True(volley.Feeds[1].Seconds > 0.1f, "a layer given no time still gives off for a moment");
        Assert.Equal(12, volley.LightRange, Close);
        Assert.True(volley.LightColor.R > volley.LightColor.B);
    }

    [Fact]
    public void An_effect_of_layers_fires_when_any_layer_goes_by_the_round_and_plays_harder_by_shorter_rounds()
    {
        var steady = Made(Smoke());
        var firing = Made(Flight());
        Assert.False(EffectKinds.Fires(steady));
        Assert.True(EffectKinds.Fires(firing));
        Assert.True(EffectKinds.Fires(Made(Smoke(l => l.Lasts = 0.05))));
        Assert.True(EffectKinds.Fires(Made(Line(l => l.Starts = 0.5))));
        Assert.False(EffectKinds.Fires(Made(Line(l => (l.Lasts, l.Hidden) = (0.5, true)))));
        Assert.True(EffectKinds.HasIntensity(steady));
        Assert.False(EffectKinds.HasSmokeSetting(steady));
        Assert.Equal(2.5, EffectKinds.WithIntensity(firing, 2).Every);
        Assert.Equal(2, EffectKinds.WithIntensity(steady, 2).Amount);
        Assert.Equal(LayeredEffect.DefaultEvery, EffectKinds.Interval(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() }));
    }

    [Fact]
    public void A_row_s_bar_is_the_time_its_layer_shows_within_the_round()
    {
        Assert.Equal(new LayerBar(0, 10, 10), LayeredEffect.Bar(Smoke(), null, 10));
        Assert.Equal(new LayerBar(1, 1.5f, 3.5f), LayeredEffect.Bar(Smoke(l => (l.Starts, l.Lasts) = (1, 0.5)), null, 10));
        Assert.Equal(new LayerBar(2, 5, 5), LayeredEffect.Bar(Line(l => (l.Starts, l.Lasts) = (2, 3)), null, 10));
        Assert.Equal(new LayerBar(8, 10, 10), LayeredEffect.Bar(Line(l => (l.Starts, l.Lasts) = (8, 5)), null, 10));
        var flight = Flight(l => l.Starts = 1);
        Assert.Equal(new LayerBar(1, 3, 3), LayeredEffect.Bar(flight, null, 10));
        Assert.Equal(new LayerBar(1, 3, 3), LayeredEffect.Bar(Carried(EffectLayerDef.AtHead), flight, 10));
        Assert.Equal(new LayerBar(1, 3, 3.5f), LayeredEffect.Bar(Carried(EffectLayerDef.Behind), flight, 10));
        Assert.Equal(new LayerBar(1, 3, 7), LayeredEffect.Bar(new EffectLayerDef { Lasts = 4, Line = new EffectLineDef() }, flight, 10));
        Assert.Equal(new LayerBar(3.5f, 5.5f, 6), LayeredEffect.Bar(Carried(EffectLayerDef.WhereItLands, c => (c.Starts, c.Lasts) = (0.5, 2)), flight, 10));
        Assert.Equal(new LayerBar(1, 2, 2.5f), LayeredEffect.Bar(Carried(EffectLayerDef.WhereItStarts, c => c.Lasts = 1), flight, 10));
    }

    [Fact]
    public void Layers_come_back_from_the_pack_file_as_they_went_in()
    {
        var e = Made(
            Smoke(l =>
            {
                (l.Particles!.Sprite, l.Particles.Add, l.Particles.Lit, l.Tinted, l.Starts, l.Lasts, l.Turns) = ("flame", true, true, true, 1, 0.5, 30);
                (l.Particles.Smoke, l.Particles.StretchLength) = (ParticlesDef.ColdSmoke, 0.4);
                l.Grows = new() { new(0, 0.2), new(1, 3) };
                l.Colours = new() { new(0, "#FF0000"), new(1, "#00000000") };
            }),
            Flight(l =>
            {
                l.Flight!.Layers.Add(new EffectLayerDef { Name = "Tail", Shown = EffectLayerDef.Behind, Lasts = 4, Line = new EffectLineDef { Wavy = 0.2, Lit = false } });
                l.Flight.Layers.Add(Carried(EffectLayerDef.WhereItLands, c => c.Particles!.Sprite = "flash"));
            }),
            Line(l => (l.Line!.Width, l.Lasts, l.FadeIn, l.Tinted, l.Line.Along) = (0.7, 0.6, 0.1, true, EffectLineDef.Streaks)),
            Surface(l => (l.Name, l.OnPlay, l.Hidden, l.Surface!.Shape, l.Surface.Pattern) = ("Hit", true, true, SurfaceDef.Ball, SurfaceDef.Threads)),
            new EffectLayerDef { Name = "Lamp", Light = new GlowDef { Flicker = 1, Range = 9 } });
        var piece = new PieceDef { Id = "user.t.fx", Name = "Fx", Effect = e };
        var text = KTable.Core.Json.Serialize(piece);
        var back = KTable.Core.Json.Deserialize<PieceDef>(text);
        Assert.Equal(text, KTable.Core.Json.Serialize(back));
        Assert.DoesNotContain("\"beam\"", text);
        Assert.DoesNotContain("\"shots\"", text);
        Assert.DoesNotContain("\"spin\"", text);
        var layers = back.Effect!.Layers!;
        Assert.Equal(new[] { "particles", "flight", "line", "surface", "light" }, layers.Select(l => l.Type));
        Assert.Equal(new Size2(4, 2), back.Effect.MadeAt);
        Assert.True(layers[3].OnPlay && layers[3].Hidden);
        Assert.Equal((1.0, 0.5, 30.0, true), (layers[0].Starts, layers[0].Lasts, layers[0].Turns, layers[0].Tinted));
        Assert.Equal(4, layers[1].Flight!.Layers[0].Lasts);
        Assert.Equal("flash", layers[1].Flight!.Layers[1].Particles!.Sprite);
        Assert.Equal(EffectLayerDef.WhereItLands, layers[1].Flight!.Layers[1].Shown);
        var old = KTable.Core.Json.Deserialize<PieceDef>("""{"id":"user.t.old","name":"Old","effect":{"kind":"layers"}}""");
        Assert.NotNull(old.Effect!.Layers);
        Assert.Null(KTable.Core.Json.Deserialize<PieceDef>("""{"id":"user.t.smoke","name":"Smoke","effect":{"kind":"smoke"}}""").Effect!.Layers);
    }

    [Fact]
    public void A_layer_of_no_block_as_a_build_that_cannot_read_it_leaves_one_is_left_out_when_the_effect_is_read()
    {
        const string Fire = "{\"name\":\"Fire\",\"particles\":{}}", Spark = "{\"name\":\"Spark\",\"particles\":{}}";
        var volley = "{\"name\":\"Volley\",\"flight\":{\"layers\":[{\"name\":\"Tail\"}," + Spark + "]}}";
        var read = KTable.Core.Json.Deserialize<EffectDef>("{\"kind\":\"layers\",\"layers\":[{\"name\":\"Glow\"}," + Fire + "," + volley + "]}");
        Assert.Equal(new[] { "Fire", "Volley" }, read.Layers!.Select(l => l.Name));
        Assert.Equal(new[] { "Spark" }, read.Layers![1].Flight!.Layers.Select(l => l.Name));
        Assert.Equal("Glow", read.Unread);
        Assert.Null(LayeredEffect.Problem(read.Layers!));
        Assert.Null(KTable.Core.Json.Deserialize<EffectDef>("{\"kind\":\"layers\",\"layers\":[" + Fire + "]}").Unread);
        var hollow = KTable.Core.Json.Deserialize<EffectDef>("{\"kind\":\"layers\",\"layers\":[{\"name\":\"Core\"},{\"name\":\"Halo\",\"onPlay\":true}]}");
        Assert.Empty(hollow.Layers!);
        var plan = Plan(hollow, playing: true);
        Assert.Equal(0, plan.Lines.Count + plan.Surfaces.Count + plan.Volleys.Count + plan.Layers.Count + plan.Lights.Count);
        Assert.Contains("Glow: a layer is one of", LayeredEffect.Unread("Glow"));
    }

    static List<EffectLayerDef> Read(string layers, double every = 10) =>
        KTable.Core.Json.Deserialize<EffectDef>("{\"kind\":\"layers\",\"every\":" + every.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"layers\":[" + layers + "]}").Layers!;

    [Fact]
    public void A_beam_saved_before_lines_opens_as_a_line_with_the_same_look()
    {
        var l = Read("""{"name":"Halo","beam":{"from":{"x":0,"y":0.3,"z":6},"to":{"x":0,"y":0.3,"z":-6},"width":0.8,"core":0.02,"colour":"#4C6EFF","coreColour":"#3A66FF00","glow":0.7,"body":0.6,"flicker":0.1,"haze":0.5,"run":1.2,"fadeIn":0.02,"fadeOut":0.05,"widen":0.2,"on":0.6,"light":4.5,"tinted":true}}""")[0];
        var line = l.Line!;
        Assert.Equal("line", l.Type);
        Assert.Equal((new Vec3(0, 0.3, 6), new Vec3(0, 0.3, -6), 0.8, 0.2), (line.From, line.To, line.Width, line.Widens));
        Assert.Equal((EffectLineDef.Streaks, 0.5, 1.2, 0.1, 0.7, 0.6), (line.Along, line.Strength, line.Run, line.Flicker, line.Glow, line.Body));
        Assert.Equal((0.02, 0.05, 4.5), (line.SoftStart, line.SoftEnd, line.Light));
        Assert.True(l.Tinted);
        Assert.Equal((0.6, 0.04, 0.12), (l.Lasts, l.FadeIn, l.FadeOut));
        Assert.Equal("#4C6EFFFF", line.Across[0].Colour);
        Assert.Equal(0, line.Across[^1].At + Rgba.Hex(line.Across[^1].Colour).A - 1, 3);
        Assert.All(line.Across, s => Assert.Equal("#4C6EFF", s.Colour[..7]));
        Assert.InRange(Rgba.Hex(line.Across.First(s => s.At == 0.5).Colour).A, 0.24f, 0.26f);

        var cored = Read("""{"name":"Core","beam":{"width":0.3,"core":0.7,"colour":"#BCCBFF","coreColour":"#FFFFFF"}}""")[0].Line!;
        Assert.Equal("#DEE5FFFF", cored.Across[0].Colour);
        Assert.True(cored.Across.Count > 5, "a beam with a bright middle keeps it as stops of its own");
        Assert.Equal(0, Read("""{"beam":{"on":0}}""")[0].Lasts);
        Assert.Null(Read("""{"beam":{}}""")[0].Line!.Along);
    }

    [Fact]
    public void A_shell_and_a_light_saved_before_surfaces_open_with_their_flash_and_pulse_as_time_and_change()
    {
        var layers = Read("""{"name":"Hit","onPlay":true,"shell":{"shape":"ball","size":{"x":2,"y":1,"z":2},"colour":"#FF3B52","ripple":0.8,"rippleSize":0.4,"rippleSpeed":2.5,"glow":0.8,"flash":0.9,"light":4,"tinted":true}},"""
            + """{"name":"Field","shell":{}},{"name":"Lamp","light":{"mode":"pulse","range":16,"energy":3}},{"name":"Fire","light":{"mode":"flicker"}},{"name":"Still","light":{"mode":"steady"}}""");
        var hit = layers[0];
        var struck = hit.Surface!;
        Assert.Equal((SurfaceDef.Ball, "#FF3B52", SurfaceDef.Threads, 0.8), (struck.Shape, struck.Colour, struck.Pattern, struck.Strength));
        Assert.Equal((0.4, 2.5, 0.8, 4.0), (struck.PatternSize, struck.PatternSpeed, struck.Glow, struck.Light));
        Assert.True(hit.Tinted && hit.OnPlay);
        Assert.Equal(0.9, hit.Lasts);
        Assert.Equal("#FFFFFFFF", hit.Colours![0].Colour);
        Assert.Equal("#FFFFFF40", hit.Colours.First(s => s.At == 0.5).Colour);
        Assert.Equal("#FFFFFF00", hit.Colours[^1].Colour);
        Assert.Null(layers[1].Surface!.Pattern);
        Assert.Null(layers[1].Colours);
        Assert.Equal((0.8, 16.0, 3.0), (layers[2].Lasts, layers[2].Light!.Range, layers[2].Light!.Energy));
        Assert.Equal(1, Rgba.Hex(layers[2].Colours![0].Colour).A);
        Assert.True(Rgba.Hex(layers[2].Colours![1].Colour).A < 0.2f, "a pulse dies down fast");
        Assert.Equal(1, layers[3].Light!.Flicker);
        Assert.Equal((0.0, 0.0), (layers[4].Light!.Flicker, layers[4].Lasts));
        Assert.DoesNotContain("mode", KTable.Core.Json.Serialize(new PieceDef { Id = "user.t.fx", Effect = new EffectDef { Kind = EffectDef.LayersKind, Layers = layers } }));
    }

    [Fact]
    public void Particles_saved_before_layers_had_a_time_keep_their_burst_their_spin_and_their_colours()
    {
        var layers = Read("""{"name":"Burst","particles":{"sprite":"flash","tinted":true,"burst":1,"offset":0.25,"spin":0,"grow":[{"at":0,"size":0.4},{"at":1,"size":1.3}],"colours":[{"at":0,"colour":"#FFFFF0FF"},{"at":1,"colour":"#FF902000"}]}},"""
            + """{"name":"Smoke","particles":{"burst":0.9,"spin":20,"grow":[{"at":0,"size":1},{"at":1,"size":1}],"colours":[{"at":0,"colour":"#FFFFFF00"}]}},{"name":"Steady","particles":{"spin":35,"grow":[{"at":0,"size":1}],"colours":[{"at":0,"colour":"#FFFFFFFF"}]}},{"name":"New","turns":7,"particles":{}}""");
        var burst = layers[0];
        Assert.Equal((2.5, 0.01, 0.0, true), (burst.Starts, burst.Lasts, burst.Turns, burst.Tinted));
        Assert.Equal((0.4, 1.3), (burst.Grows![0].Size, burst.Grows[1].Size));
        Assert.Equal("#FF902000", burst.Colours![1].Colour);
        Assert.Equal((0.0, 1.0, 20.0), (layers[1].Starts, Math.Round(layers[1].Lasts, 6), layers[1].Turns));
        Assert.Equal((0.0, 0.0, 35.0), (layers[2].Starts, layers[2].Lasts, layers[2].Turns));
        Assert.Equal((7.0, null, null), (layers[3].Turns, layers[3].Colours, layers[3].Grows));
        var plan = Plan(new EffectDef { Kind = EffectDef.LayersKind, Every = 10, Layers = layers, MadeAt = new Size2(4, 2) });
        Assert.Equal(1 - 0.01f / 10, plan.Layers[0].Explosive, Close);
        Assert.Equal(0.9f, plan.Layers[1].Explosive, Close);
        Assert.Equal(0, plan.Layers[2].Explosive);
    }

    [Fact]
    public void Shots_saved_before_flights_open_as_a_flight_carrying_their_head_tails_and_particles()
    {
        var l = Read("""
            {"name":"Fragments","shots":{"count":90,"from":{"x":0,"y":6,"z":0},"fromBox":{"x":0.25,"y":0.2,"z":0.25},"toBox":{"x":3.8,"y":0,"z":3.8},"flight":2.4,"flightVaries":0.25,"arc":0.5,"drop":2,"ease":1.5,"stagger":0.02,"wobble":0.14,
            "headSize":0.3,"headColour":"#FFF0C8","headLight":12,"flash":2.4,"flashColour":"#FFD79A","burns":3,
            "tails":[{"seconds":7,"width":0.09,"widens":5,"colour":"#FFF3DCB0","glow":0.2,"lit":true,"wavy":0.14,"ragged":0.6,"rise":-0.02,"drift":0.2}],
            "trail":[{"sprite":"spark","add":true,"amount":10,"life":0.7,"spin":0,"tinted":true,"colours":[{"at":0,"colour":"#FFF2C8FF"}]}],
            "landing":[{"sprite":"flame","amount":4,"life":0.8,"burst":1,"spin":20,"grow":[{"at":0,"size":0.5}],"colours":[{"at":0,"colour":"#FFFFE0FF"}]}]}}
            """)[0];
        var f = l.Flight!;
        Assert.Equal("flight", l.Type);
        Assert.Equal(2.4, l.Lasts);
        Assert.Equal((90, new Vec3(0, 6, 0), new Vec3(3.8, 0, 3.8), 0.25, 0.5, 2.0, 1.5, 0.02, 0.14), (f.Count, f.From, f.ToBox, f.Varies, f.Arc, f.Drop, f.Ease, f.Stagger, f.Wobble));
        Assert.Equal(new[] { "Head", "Tail 1", "Trail 1", "Flash", "Landing 1", "Light" }, f.Layers.Select(c => c.Name));
        var head = f.Layers[0];
        Assert.Equal((EffectLayerDef.AtHead, "spark", 0.3, "#FFF0C8"), (head.Shown, head.Particles!.Sprite, head.Particles.SizeMax, head.Colours![0].Colour));
        var tail = f.Layers[1];
        var left = tail.Line!;
        Assert.Equal((EffectLayerDef.Behind, 7.0, 0.09, 5.0, 0.2, 0.8, true), (tail.Shown, tail.Lasts, left.Width, left.Widens, left.Glow, left.Body, left.Lit));
        Assert.Equal((0.14, EffectLineDef.Torn, 0.6, -0.02, 0.2), (left.Wavy, left.Along, left.Strength, left.Rise, left.Drift));
        Assert.Equal("#FFF3DCB0", left.Across[0].Colour);
        Assert.Equal(0, Rgba.Hex(left.Across[^1].Colour).A);
        var trail = f.Layers[2];
        Assert.Equal((EffectLayerDef.Behind, 0.0, true, 0.0), (trail.Shown, trail.Turns, trail.Tinted, trail.Lasts));
        var flash = f.Layers[3];
        var lit = flash.Particles!;
        Assert.Equal((EffectLayerDef.WhereItLands, "flash", 1, 0.28, 2.4, 0.6), (flash.Shown, lit.Sprite, lit.Amount, lit.Life, lit.SizeMax, lit.At.Y));
        var landing = f.Layers[4];
        Assert.Equal((EffectLayerDef.WhereItLands, 3.0, 0.0, 20.0), (landing.Shown, landing.Lasts, landing.Starts, landing.Turns));
        Assert.Equal((12.0, "#FFF0C8"), (f.Layers[5].Light!.Range, f.Layers[5].Light!.Colour));
        Assert.Null(LayeredEffect.Problem(new[] { l }));
        var volley = Plan(new EffectDef { Kind = EffectDef.LayersKind, Every = 10, Layers = new() { l }, MadeAt = new Size2(4, 2) }).Volleys[0];
        Assert.Equal((2, 1, 1, 1), (volley.Riders.Count, volley.Tails.Count, volley.Trail.Count, volley.Feeds.Count));
        Assert.Equal(3, volley.Feeds[0].Seconds);
    }

    [Fact]
    public void A_copy_of_an_effect_has_layers_of_its_own()
    {
        var e = Made(Smoke(l => l.Colours = new() { new(0, "#FFFFFF") }), Flight(l => l.Flight!.Layers.Add(Carried(EffectLayerDef.Behind))), Line());
        var copy = e.Clone();
        copy.Layers![0].Particles!.Amount = 99;
        copy.Layers[0].Colours!.Clear();
        copy.Layers[1].Flight!.Layers.Clear();
        copy.Layers[2].Line!.Across.Clear();
        Assert.Equal(20, e.Layers![0].Particles!.Amount);
        Assert.NotEmpty(e.Layers[0].Colours!);
        Assert.Single(e.Layers[1].Flight!.Layers);
        Assert.NotEmpty(e.Layers[2].Line!.Across);
    }

    [Fact]
    public void A_layer_that_cannot_be_drawn_is_named_with_what_is_wrong()
    {
        Assert.Null(LayeredEffect.Problem(Made(Smoke(), Flight(l => l.Flight!.Layers.Add(Carried(EffectLayerDef.AtHead))), Line(), Surface()).Layers!));
        Assert.Contains("sprite", LayeredEffect.Problem(new[] { Smoke(l => l.Particles!.Sprite = "glitter") }));
        Assert.Contains("smoke", LayeredEffect.Problem(new[] { Smoke(l => l.Particles!.Smoke = "warm") }));
        Assert.Contains("sprite", LayeredEffect.Problem(new[] { Flight(l => l.Flight!.Layers.Add(Carried(EffectLayerDef.WhereItLands, c => c.Particles!.Sprite = "glitter"))) }));
        Assert.Contains("shape", LayeredEffect.Problem(new[] { Surface(l => l.Surface!.Shape = "pyramid") }));
        Assert.All(SurfaceDef.Shapes, shape => Assert.Null(LayeredEffect.Problem(new[] { Surface(l => l.Surface!.Shape = shape) })));
        Assert.All(SurfaceDef.Patterns, pattern => Assert.Null(LayeredEffect.Problem(new[] { Surface(l => l.Surface!.Pattern = pattern) })));
        Assert.Contains("path", LayeredEffect.Problem(new[] { Line(l => l.Line!.Path = "looped") }));
        Assert.Contains("particles shape", LayeredEffect.Problem(new[] { Smoke(l => l.Particles!.Shape = "cube") }));
        Assert.Contains("pattern", LayeredEffect.Problem(new[] { Surface(l => l.Surface!.Pattern = "tartan") }));
        Assert.Contains("along", LayeredEffect.Problem(new[] { Line(l => l.Line!.Along = "dots") }));
        Assert.Contains("shown is one of", LayeredEffect.Problem(new[] { Flight(l => l.Flight!.Layers.Add(Carried("above"))) }));
        Assert.Contains("inside a flight", LayeredEffect.Problem(new[] { Smoke(l => l.Shown = EffectLayerDef.Behind) }));
        Assert.Null(LayeredEffect.Problem(new[] { Flight(l => l.Flight!.Layers.Add(Surface(c => c.Shown = EffectLayerDef.WhereItLands))) }));
        Assert.Contains("carries particles", LayeredEffect.Problem(new[] { Flight(l => l.Flight!.Layers.Add(Flight())) }));
        Assert.Contains("carries at most", LayeredEffect.Problem(new[] { Flight(l => l.Flight!.Layers.AddRange(Enumerable.Range(0, LayeredEffect.MostCarried + 1).Select(_ => Carried(EffectLayerDef.Behind)))) }));
        Assert.Contains("one of", LayeredEffect.Problem(new[] { new EffectLayerDef { Name = "Both", Line = new EffectLineDef(), Surface = new SurfaceDef() } }));
        Assert.Contains("one of", LayeredEffect.Problem(new[] { new EffectLayerDef { Name = "Neither" } }));
        Assert.Contains("at most", LayeredEffect.Problem(Enumerable.Range(0, LayeredEffect.MostLayers + 1).Select(_ => Smoke()).ToList()));
    }

    [Fact]
    public void Every_starting_point_is_a_layer_that_can_be_drawn_and_fits_the_piece_it_is_put_on()
    {
        Assert.Equal(EffectStarts.All.Length, EffectStarts.All.Select(s => s.Id).Distinct().Count());
        foreach (var start in EffectStarts.All)
        {
            var made = EffectStarts.Made(start, null);
            Assert.Equal(start.Type, made.Type);
            Assert.True(made.Name.Length > 0, start.Id);
            Assert.Null(LayeredEffect.Problem(new[] { made }));
            Assert.NotSame(made, EffectStarts.Made(start, null));
            var plan = Plan(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() { made }, MadeAt = new Size2(EffectStarts.MadeFor, EffectStarts.MadeFor) }, w: 4, h: 4);
            Assert.True(plan.Layers.Count + plan.Lines.Count + plan.Surfaces.Count + plan.Lights.Count + plan.Volleys.Count == 1, start.Id);
        }
        Assert.Same(EffectStarts.All[0], EffectStarts.Find(EffectStarts.All[0].Id));
        Assert.Null(EffectStarts.Find("no such start"));
        var beam = EffectStarts.Made(EffectStarts.Find("beam")!, new Size2(2, 12)).Line!;
        Assert.Equal((6.0, -6.0, 0.25), (beam.From.Z, beam.To.Z, beam.Width));
        var falling = EffectStarts.Made(EffectStarts.Find("falling")!, new Size2(8, 8));
        Assert.Equal((10.0, 3.6, 0.5), (falling.Flight!.From.Y, falling.Flight.ToBox.X, falling.Flight.Layers[0].Particles!.SizeMax));
        var smoke = EffectStarts.Made(EffectStarts.Find("smoke")!, new Size2(8, 8)).Particles!;
        Assert.Equal((0.8, 1.2, 1.8), (smoke.Box.X, smoke.SpeedMax, smoke.SizeMin));
        var dome = EffectStarts.Made(EffectStarts.Find("dome")!, new Size2(8, 2)).Surface!;
        Assert.Equal(new Vec3(8, 0.8, 2), dome.Size);
        Assert.Equal(16, EffectStarts.Made(EffectStarts.Find("lamp")!, new Size2(8, 8)).Light!.Range);
    }

    [Fact]
    public void A_line_runs_straight_bowed_jagged_or_wavy_between_its_ends()
    {
        static LineSpec Spec(string? path, float bend, Action<LineSpec>? set = null)
        {
            var l = new LineSpec { From = new System.Numerics.Vector3(0, 1, 4), To = new System.Numerics.Vector3(0, 1, -4), Path = path, Bend = bend, Bends = 5, Run = 1 };
            set?.Invoke(l);
            return l;
        }
        Assert.Equal(2, LinePath.Points(Spec(null, 2), 0, 0.3f).Length);
        Assert.Equal(2, LinePath.Points(Spec(EffectLineDef.Jagged, 0), 0, 0.3f).Length);
        var bowed = LinePath.Points(Spec(EffectLineDef.Bowed, 2), 0, 0.3f);
        Assert.Equal((new System.Numerics.Vector3(0, 1, 4), new System.Numerics.Vector3(0, 1, -4)), (bowed[0], bowed[^1]));
        Assert.Equal(3, bowed[bowed.Length / 2].Y, Close);
        Assert.False(LinePath.Moves(Spec(EffectLineDef.Bowed, 2)));
        var struck = Spec(EffectLineDef.Jagged, 0.5f, l => l.Strikes = 10);
        var jagged = LinePath.Points(struck, 0.01, 0.3f);
        Assert.Equal(7, jagged.Length);
        Assert.Equal((struck.From, struck.To), (jagged[0], jagged[^1]));
        Assert.All(jagged, q => Assert.True(MathF.Abs(q.X) <= 0.5f + Close && MathF.Abs(q.Y - 1) <= 0.5f + Close, $"a jag strays no further than the bend: {q}"));
        Assert.Contains(jagged, q => MathF.Abs(q.X) > 0.01f);
        Assert.Equal(jagged, LinePath.Points(struck, 0.09, 0.3f));
        Assert.NotEqual(jagged, LinePath.Points(struck, 0.11, 0.3f));
        Assert.NotEqual(jagged, LinePath.Points(struck, 0.01, 0.7f));
        Assert.True(LinePath.Moves(struck));
        Assert.False(LinePath.Moves(Spec(EffectLineDef.Jagged, 0.5f)));
        var wavy = Spec(EffectLineDef.Waving, 0.5f);
        Assert.NotEqual(LinePath.Points(wavy, 0, 0), LinePath.Points(wavy, 0.2, 0));
        Assert.All(LinePath.Points(wavy, 0.2, 0), q => Assert.InRange(q.X, -0.5f - Close, 0.5f + Close));
        Assert.True(LinePath.Moves(wavy));
        Assert.Equal(new System.Numerics.Vector3(0, 1, 0), LinePath.At(LinePath.Points(Spec(null, 0), 0, 0), 0.5f));
        Assert.Equal(-4, LinePath.At(bowed, 1).Z, Close);
        Assert.True(LinePath.Points(Spec(EffectLineDef.Jagged, 1, l => l.Bends = 99), 0, 0).Length <= LinePath.Most);

        var bent = Line(l => (l.Line!.Path, l.Line.Bend, l.Line.Bends, l.Line.Strikes, l.Line.PatternSize, l.Line.Along) = (EffectLineDef.Jagged, 0.5, 99, 12, 0.5, EffectLineDef.Dashes));
        var drawn = Plan(Made(bent), w: 8, h: 4).Lines[0];
        Assert.Equal((EffectLineDef.Jagged, 1f, 30, 12f, 1f, EffectLineDef.Dashes), (drawn.Path, drawn.Bend, drawn.Bends, drawn.Strikes, drawn.PatternSize, drawn.Along));
    }

    [Fact]
    public void A_surface_takes_its_shape_its_facing_and_its_marks_and_particles_the_shape_they_come_from()
    {
        var plan = Plan(Made(
            Surface(l => (l.Surface!.Shape, l.Surface.Facing, l.Surface.Lean, l.Surface.Fade, l.Surface.Pattern, l.Surface.Strength) = (SurfaceDef.Cone, 40, 25, 0.8, SurfaceDef.Bands, 0.6)),
            Surface(l => (l.Surface!.Shape, l.Surface.Pattern, l.Surface.Strength) = (SurfaceDef.Disc, null, 0.6)),
            Smoke(l => l.Particles!.Shape = ParticlesDef.Ring), Smoke()));
        var cone = plan.Surfaces[0];
        Assert.Equal((SurfaceDef.Cone, 40f, 25f, 0.8f, SurfaceDef.Bands, 0.6f), (cone.Shape, cone.Facing, cone.Lean, cone.Fade, cone.Pattern, cone.Strength));
        Assert.Equal((SurfaceDef.Disc, 0f), (plan.Surfaces[1].Shape, plan.Surfaces[1].Strength));
        Assert.Equal(new[] { ParticlesDef.Ring, null }, plan.Layers.Select(l => l.Shape));
    }

    [Fact]
    public void A_flight_carries_surfaces_too_and_a_short_burst_gives_off_its_whole_count()
    {
        var e = Made(Flight(l =>
        {
            var inside = l.Flight!.Layers;
            inside.Add(Surface(c => (c.Name, c.Shown, c.Starts, c.Lasts, c.FadeOut, c.Grows) = ("Ring", EffectLayerDef.WhereItLands, 0.1, 0.8, 0.4, new() { new(0, 0.2), new(1, 1) })));
            inside.Add(Surface(c => c.Name = "Unsaid"));
            inside.Add(Surface(c => (c.Name, c.Shown, c.Starts) = ("Bubble", EffectLayerDef.AtHead, 3)));
            inside.Add(Carried(EffectLayerDef.WhereItLands, c => (c.Lasts, c.Particles!.Amount, c.Particles.Life) = (0.1, 30, 2)));
            inside.Add(Carried(EffectLayerDef.WhereItLands, c => (c.Lasts, c.Particles!.Amount, c.Particles.Life) = (3, 6, 2)));
        }));
        var volley = Plan(e).Volleys[0];
        Assert.Equal(3, volley.Surfaces.Count);
        var ring = volley.Surfaces[0];
        Assert.Equal((EffectLayerDef.WhereItLands, 0.1f, 0.8f), (ring.When, ring.Delay, ring.Seconds));
        Assert.Equal(new LayerSpan(0, 0.8f, 0, 0.4f, 0.8f), ring.Surface.Life.Span);
        Assert.Equal(0.6f, ring.Surface.Life.At(0.4).Size, 0.01f);
        Assert.Equal(0.5f, ring.Surface.Life.At(0.6).Shown, 0.01f);
        Assert.Equal((EffectLayerDef.WhereItLands, 0.5f), (volley.Surfaces[1].When, volley.Surfaces[1].Seconds));
        Assert.Equal((EffectLayerDef.AtHead, 0f), (volley.Surfaces[2].When, volley.Surfaces[2].Delay));
        Assert.Equal(500, volley.Feeds[0].Layer.Amount);
        Assert.Equal(6, volley.Feeds[1].Layer.Amount);
        var flight = Flight(l => l.Starts = 1);
        Assert.Equal(new LayerBar(3.2f, 4, 4), LayeredEffect.Bar(Surface(c => (c.Shown, c.Starts, c.Lasts) = (EffectLayerDef.WhereItLands, 0.2, 0.8)), flight, 10));
        var old = Read("""{"shots":{"burns":1,"landing":[{"amount":8,"life":4,"spin":0},{"amount":8,"life":0.5,"spin":0}]}}""")[0].Flight!.Layers;
        Assert.Equal(new[] { 2, 8 }, old.Where(c => c.Name.StartsWith("Landing")).Select(c => c.Particles!.Amount));
    }

    [Fact]
    public void Lengths_in_a_layer_are_turned_into_the_piece_s_own_by_its_size()
    {
        var e = Made();
        Assert.Equal(new System.Numerics.Vector3(1, 1, 1), LayeredEffect.Sizes(e, 4, 2));
        Assert.Equal(new System.Numerics.Vector3(2, 2, 2), LayeredEffect.Sizes(e, 8, 4));
        e.Height = 2;
        var long_ = LayeredEffect.Sizes(e, 4, 8);
        Assert.Equal((1f, 4f), (long_.X, long_.Z));
        Assert.Equal(4, long_.Y, 0.001f);
    }

    [Fact]
    public void A_colour_or_a_size_is_read_between_its_stops()
    {
        var ramp = new[] { (0.2f, new Rgba(1, 0, 0, 1)), (0.6f, new Rgba(0, 0, 1, 0)) };
        Assert.Equal(new Rgba(1, 0, 0, 1), Sampled.Colour(ramp, 0));
        Assert.Equal(0.5f, Sampled.Colour(ramp, 0.4f).B, Close);
        Assert.Equal(0.5f, Sampled.Colour(ramp, 0.4f).A, Close);
        Assert.Equal(new Rgba(0, 0, 1, 0), Sampled.Colour(ramp, 0.9f));
        Assert.Equal(Rgba.White, Sampled.Colour(Array.Empty<(float, Rgba)>(), 0.5f));
        var curve = new[] { (0f, 1f), (0.5f, 3f) };
        Assert.Equal(2, Sampled.Size(curve, 0.25f), Close);
        Assert.Equal(3, Sampled.Size(curve, 0.8f), Close);
        Assert.Equal(1, Sampled.Size(Array.Empty<(float, float)>(), 0.5f));
    }

    [Fact]
    public void A_colour_is_read_from_its_hex_with_or_without_how_clear_it_is()
    {
        Assert.Equal(new Rgba(1, 0, 0, 1), Rgba.Hex("#FF0000"));
        Assert.Equal(0.5f, Rgba.Hex("#FF000080").A, 0.01f);
        Assert.Equal(new Rgba(1, 1, 1, 1), Rgba.Hex("#fff"));
        Assert.Equal(Rgba.White, Rgba.Hex("no colour"));
        Assert.Equal(Rgba.White, Rgba.Hex(null));
    }
}
