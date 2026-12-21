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

    static EffectLayerDef Smoke(Action<ParticlesDef>? set = null)
    {
        var p = new ParticlesDef { Amount = 20, Life = 2, At = new Vec3(1, 0.5, -1), Box = new Vec3(2, 0.1, 1), SpeedMin = 0.2, SpeedMax = 0.6, SizeMin = 0.3, SizeMax = 0.5 };
        set?.Invoke(p);
        return new EffectLayerDef { Name = "Smoke", Particles = p };
    }

    static EffectLayerDef Shots(Action<ShotsDef>? set = null)
    {
        var s = new ShotsDef { Count = 30, From = new Vec3(0, 3, 0), To = new Vec3(0, 0, 0), ToBox = new Vec3(1.5, 0, 0.8), Flight = 2 };
        set?.Invoke(s);
        return new EffectLayerDef { Name = "Shots", Shots = s };
    }

    [Fact]
    public void An_effect_of_layers_is_planned_from_them_and_a_kind_s_recipe_is_left_as_it_was()
    {
        var plan = Plan(Made(Smoke(), Shots(), new EffectLayerDef { Beam = new BeamDef() }, new EffectLayerDef { Shell = new ShellDef() }, new EffectLayerDef { Light = new GlowDef() }));
        Assert.Single(plan.Layers);
        Assert.Single(plan.Volleys);
        Assert.Single(plan.Beams);
        Assert.Single(plan.Shells);
        Assert.Single(plan.Lights);
        var recipe = Plan(new EffectDef { Kind = "smoke" });
        Assert.NotEmpty(recipe.Layers);
        Assert.Empty(recipe.Volleys);
        Assert.Empty(recipe.Beams);
        Assert.Empty(recipe.Shells);
        Assert.Empty(Plan(Made()).Layers);
        Assert.Empty(Plan(new EffectDef { Kind = EffectDef.LayersKind }).Layers);
    }

    [Fact]
    public void Layers_are_as_drawn_at_the_size_they_were_made_at_and_grow_with_the_placed_piece()
    {
        var e = Made(Smoke(), new EffectLayerDef { Beam = new BeamDef { From = new Vec3(0, 0.2, 1), To = new Vec3(0, 0.2, -1), Width = 0.4 } });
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
        Assert.Equal(0.8f, twice.Beams[0].Width, Close);
        Assert.Equal(-2, twice.Beams[0].To.Z, Close);
        var longer = Plan(e, w: 4, h: 8);
        Assert.Equal(1, longer.Layers[0].At.X, Close);
        Assert.Equal(-4, longer.Layers[0].At.Z, Close);
        Assert.Equal(0.6f, longer.Layers[0].SMin, Close);
    }

    [Fact]
    public void The_effect_s_own_sliders_act_on_every_layer()
    {
        var e = Made(Smoke(), Shots());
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
    public void A_burst_goes_off_once_a_round_and_is_gone_by_the_end_of_its_own_life()
    {
        var e = Made(Smoke(p =>
        {
            p.Burst = 1;
            p.Life = 0.5;
            p.Colours = new() { new(0, "#FFFFFFFF"), new(1, "#FFFFFF80") };
        }));
        var burst = Plan(e).Layers[0];
        Assert.Equal(5, burst.Life, Close);
        Assert.Equal(1, burst.Explosive, Close);
        Assert.True(burst.Start >= 0 && burst.Start <= 5, "it is set somewhere in the round");
        var shown = burst.Ramp.Where(r => r.c.A > 0).ToList();
        Assert.NotEmpty(shown);
        Assert.All(shown, r => Assert.True(r.at <= 0.1f + Close, $"seen only for its own half second of the five: {r.at}"));
        Assert.Equal(0, burst.Ramp[^1].c.A);
        var steady = Plan(Made(Smoke())).Layers[0];
        Assert.Equal(2, steady.Life, Close);
        Assert.True(steady.Start < 0, "a steady layer starts filled");
        var played = Plan(e, playing: true).Layers[0];
        Assert.Equal(0, played.Start, Close);
    }

    [Fact]
    public void A_layer_marked_played_only_shows_while_the_effect_is_played_once_and_a_hidden_one_never()
    {
        var hit = new EffectLayerDef { Name = "Hit", OnPlay = true, Shell = new ShellDef { Flash = 0.8 } };
        var gone = new EffectLayerDef { Name = "Gone", Hidden = true, Shell = new ShellDef() };
        var e = Made(new EffectLayerDef { Name = "Field", Shell = new ShellDef() }, hit, gone);
        Assert.Single(Plan(e).Shells);
        Assert.Equal(2, Plan(e, playing: true).Shells.Count);
    }

    [Fact]
    public void A_layer_that_takes_the_colour_is_tinted_by_the_effect_s_and_the_rest_keep_their_own()
    {
        var red = new Rgba(1, 0, 0);
        var e = Made(new EffectLayerDef { Beam = new BeamDef { Colour = "#8080FF", Tinted = true } }, new EffectLayerDef { Beam = new BeamDef { Colour = "#8080FF" } });
        var plan = Plan(e, colour: red);
        Assert.Equal(0, plan.Beams[0].Color.B, Close);
        Assert.True(plan.Beams[0].Color.R > 0.4f);
        Assert.Equal(1, plan.Beams[1].Color.B, Close);
        Assert.True(EffectKinds.HasTint(e));
        Assert.False(EffectKinds.HasTint(Made(new EffectLayerDef { Beam = new BeamDef() })));
    }

    [Fact]
    public void Lights_follow_the_effect_s_own_light_switch()
    {
        var e = Made(new EffectLayerDef { Light = new GlowDef() }, new EffectLayerDef { Beam = new BeamDef { Light = 4 } }, Shots(s => s.HeadLight = 6));
        var lit = Plan(e);
        Assert.Single(lit.Lights);
        Assert.True(lit.Beams[0].LightRange > 0 && lit.Volleys[0].LightRange > 0);
        e.Light = false;
        var dark = Plan(e);
        Assert.Empty(dark.Lights);
        Assert.Equal(0, dark.Beams[0].LightRange);
        Assert.Equal(0, dark.Volleys[0].LightRange);
        Assert.True(LayeredEffect.Lights(e));
    }

    [Fact]
    public void Shots_land_inside_their_box_the_same_on_every_screen()
    {
        var e = Made(Shots(s => { s.FlightVaries = 0.3; s.Stagger = 0.5; }));
        var a = Plan(e, phase: 0.4f).Volleys[0];
        var b = Plan(e, phase: 0.4f).Volleys[0];
        var other = Plan(e, phase: 0.7f).Volleys[0];
        Assert.Equal(30, a.Shots.Count);
        Assert.Equal(a.Shots, b.Shots);
        Assert.NotEqual(a.Shots, other.Shots);
        Assert.All(a.Shots, s =>
        {
            Assert.InRange(s.To.X, -1.5f - Close, 1.5f + Close);
            Assert.InRange(s.To.Z, -0.8f - Close, 0.8f + Close);
            Assert.Equal(0, s.To.Y, Close);
            Assert.InRange(s.Flight, 2 * 0.7f - Close, 2 * 1.3f + Close);
            Assert.InRange(s.Starts, 0, 5);
        });
    }

    [Fact]
    public void Tails_and_the_particles_of_a_shot_come_with_it()
    {
        var e = Made(Shots(s =>
        {
            s.Tails.Add(new TailDef { Seconds = 3, Width = 0.2, Glow = 0.25 });
            s.Trail.Add(new ParticlesDef { Amount = 5 });
            s.Landing.Add(new ParticlesDef { Amount = 7, Smoke = ParticlesDef.HotSmoke });
        }));
        var volley = Plan(e, w: 8, h: 4).Volleys[0];
        Assert.Equal(3, volley.Tails[0].Seconds, Close);
        Assert.Equal(0.4f, volley.Tails[0].Width, Close);
        Assert.Equal(0.25f, volley.Tails[0].Glow, Close);
        Assert.Equal(5, volley.Trail[0].Amount);
        Assert.Equal(SmokeHeat.Hot, volley.Landing[0].Heat);
    }

    [Fact]
    public void An_effect_of_layers_fires_when_any_layer_goes_off_by_rounds_and_plays_harder_by_shorter_rounds()
    {
        var steady = Made(Smoke());
        var firing = Made(Shots());
        Assert.False(EffectKinds.Fires(steady));
        Assert.True(EffectKinds.Fires(firing));
        Assert.True(EffectKinds.Fires(Made(Smoke(p => p.Burst = 1))));
        Assert.True(EffectKinds.Fires(Made(new EffectLayerDef { Beam = new BeamDef { On = 0.5 } })));
        Assert.True(EffectKinds.HasIntensity(steady));
        Assert.False(EffectKinds.HasSmokeSetting(steady));
        Assert.Equal(2.5, EffectKinds.WithIntensity(firing, 2).Every);
        Assert.Equal(2, EffectKinds.WithIntensity(steady, 2).Amount);
        Assert.Equal(LayeredEffect.DefaultEvery, EffectKinds.Interval(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() }));
    }

    [Fact]
    public void Layers_come_back_from_the_pack_file_as_they_went_in()
    {
        var e = Made(
            Smoke(p =>
            {
                (p.Sprite, p.Add, p.Lit, p.Tinted, p.Burst, p.Smoke, p.StretchLength) = ("flame", true, true, true, 0.5, ParticlesDef.ColdSmoke, 0.4);
                p.Grow = new() { new(0, 0.2), new(1, 3) };
            }),
            Shots(s =>
            {
                s.Tails.Add(new TailDef { Seconds = 4, Wavy = 0.2, Lit = true });
                s.Trail.Add(new ParticlesDef { Sprite = "spark" });
                s.Landing.Add(new ParticlesDef { Sprite = "flash" });
                s.Burns = 3;
            }),
            new EffectLayerDef { Name = "Beam", Beam = new BeamDef { Width = 0.7, On = 0.6, Tinted = true } },
            new EffectLayerDef { Name = "Hit", OnPlay = true, Hidden = true, Shell = new ShellDef { Shape = ShellDef.Ball, Flash = 0.9 } },
            new EffectLayerDef { Name = "Lamp", Light = new GlowDef { Mode = GlowDef.Pulses, Range = 9 } });
        var piece = new PieceDef { Id = "user.t.fx", Name = "Fx", Effect = e };
        var text = KTable.Core.Json.Serialize(piece);
        var back = KTable.Core.Json.Deserialize<PieceDef>(text);
        Assert.Equal(text, KTable.Core.Json.Serialize(back));
        var layers = back.Effect!.Layers!;
        Assert.Equal(new[] { "particles", "shots", "beam", "shell", "light" }, layers.Select(l => l.Type));
        Assert.Equal(new Size2(4, 2), back.Effect.MadeAt);
        Assert.True(layers[3].OnPlay && layers[3].Hidden);
        Assert.Equal(4, layers[1].Shots!.Tails[0].Seconds);
        Assert.Equal("flash", layers[1].Shots!.Landing[0].Sprite);
        var old = KTable.Core.Json.Deserialize<PieceDef>("""{"id":"user.t.old","name":"Old","effect":{"kind":"layers"}}""");
        Assert.NotNull(old.Effect!.Layers);
        Assert.Null(KTable.Core.Json.Deserialize<PieceDef>("""{"id":"user.t.smoke","name":"Smoke","effect":{"kind":"smoke"}}""").Effect!.Layers);
    }

    [Fact]
    public void A_copy_of_an_effect_has_layers_of_its_own()
    {
        var e = Made(Smoke(), Shots(s => s.Tails.Add(new TailDef())));
        var copy = e.Clone();
        copy.Layers![0].Particles!.Amount = 99;
        copy.Layers[0].Particles!.Colours.Clear();
        copy.Layers[1].Shots!.Tails.Clear();
        Assert.Equal(20, e.Layers![0].Particles!.Amount);
        Assert.NotEmpty(e.Layers[0].Particles!.Colours);
        Assert.Single(e.Layers[1].Shots!.Tails);
    }

    [Fact]
    public void A_layer_that_cannot_be_drawn_is_named_with_what_is_wrong()
    {
        Assert.Null(LayeredEffect.Problem(Made(Smoke(), Shots()).Layers!));
        Assert.Contains("sprite", LayeredEffect.Problem(new[] { Smoke(p => p.Sprite = "glitter") }));
        Assert.Contains("smoke", LayeredEffect.Problem(new[] { Smoke(p => p.Smoke = "warm") }));
        Assert.Contains("sprite", LayeredEffect.Problem(new[] { Shots(s => s.Landing.Add(new ParticlesDef { Sprite = "glitter" })) }));
        Assert.Contains("shape", LayeredEffect.Problem(new[] { new EffectLayerDef { Shell = new ShellDef { Shape = "cone" } } }));
        Assert.Contains("mode", LayeredEffect.Problem(new[] { new EffectLayerDef { Light = new GlowDef { Mode = "strobe" } } }));
        Assert.Contains("one of", LayeredEffect.Problem(new[] { new EffectLayerDef { Name = "Both", Beam = new BeamDef(), Shell = new ShellDef() } }));
        Assert.Contains("one of", LayeredEffect.Problem(new[] { new EffectLayerDef { Name = "Neither" } }));
        Assert.Contains("at most", LayeredEffect.Problem(Enumerable.Range(0, LayeredEffect.MostLayers + 1).Select(_ => Smoke()).ToList()));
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
