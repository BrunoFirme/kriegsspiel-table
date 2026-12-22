using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Prefs;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class EffectLayersTests
{
    const string U = Layers.Umpire;
    const double Round = 0.6, PulseOn = 0.2;
    const int Settle = 4, BrightTable = 200;
    const double BesideCore = 0.1, OffGrid = 0.3;
    const int ChurnRounds = 160, MostKept = 200;

    static IEnumerable<Node> Within(Node n) => n.GetChildren().SelectMany(c => Within(c).Prepend(c));

    static PieceDef Kind(string id, double every, params EffectLayerDef[] layers) => new()
    {
        Id = id, Name = id, Size = new Size2(2, 6), Tags = new List<string> { "effect", EffectDef.LayersKind },
        Effect = new EffectDef { Kind = EffectDef.LayersKind, Every = every, MadeAt = new Size2(2, 6), Layers = layers.ToList() },
    };

    static EffectLayerDef Beam(double lasts = 0, double light = 3) => new()
    {
        Name = "Beam", Lasts = lasts,
        Line = new EffectLineDef
        {
            From = new Vec3(0, 0.3, 3), To = new Vec3(0, 0.3, -3), Width = 0.8, Body = 0.9, Glow = 0.4, Light = light,
            Across = new() { new(0, "#FFFFFF"), new(0.08, "#8090FF"), new(0.5, "#2040FFA0"), new(1, "#2040FF00") },
        },
    };

    static EffectLayerDef Carried(string name, string shown, ParticlesDef p) => new() { Name = name, Shown = shown, Particles = p };

    static EffectLayerDef Flight(int count, double seconds) => new()
    {
        Name = "Shots", Lasts = seconds,
        Flight = new FlightDef
        {
            Count = count,
            Layers =
            {
                Carried("Head", EffectLayerDef.AtHead, new ParticlesDef { Sprite = "spark", Add = true, Amount = 1, SizeMin = 0.2, SizeMax = 0.2 }),
                new EffectLayerDef { Name = "Tail", Shown = EffectLayerDef.Behind, Lasts = 0.4, Line = new EffectLineDef() },
                Carried("Trail", EffectLayerDef.Behind, new ParticlesDef { Amount = 4, Life = 0.3, SpeedMax = 0.4 }),
                Carried("Flash", EffectLayerDef.WhereItLands, new ParticlesDef { Sprite = "flash", Add = true, Amount = 1, Life = 0.28, SizeMin = 0.5, SizeMax = 0.5 }),
                Carried("Landing", EffectLayerDef.WhereItLands, new ParticlesDef { Sprite = "flame", Add = true, Amount = 3, Life = 0.3, SpeedMax = 0.4 }),
                new EffectLayerDef { Name = "Glow", Light = new GlowDef { Range = 4 } },
            },
        },
    };

    const string Halo = """{"name":"Halo","tinted":true,"line":{"from":{"x":0,"y":0.3,"z":4},"to":{"x":0,"y":0.3,"z":-4},"width":0.9,"across":[{"at":0,"colour":"#3A66FF"},{"at":1,"colour":"#3A66FF00"}]}}""";
    const string Sparks = """{"name":"Sparks","particles":{"sprite":"spark","add":true,"amount":12}}""";
    const string Odd = """{"name":"Odd","particles":{"sprite":"glitter"}}""";
    const string Holed = """{"name":"Holed","colours":null,"particles":{}}""";
    const string Blaze = """{"start":"fire","name":"Blaze","particles":{"amount":30}}""";
    const string Rain = """{"start":"falling","name":"Rain","flight":{"count":7,"layers":[{"start":"sparks","shown":"lands"}]}}""";
    const string Former = """{"name":"Old","beam":{"width":0.7,"colour":"#FF0000","on":0.5}}""";

    static string With(string id, string rest) => "{\"id\":\"" + id + "\"," + rest + "}";

    static async Task Wait(TestRunner r, double seconds)
    {
        ulong until = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (Time.GetTicksMsec() < until) await r.Frame();
    }

    [NodeTest]
    static async Task A_piece_made_of_layers_draws_each_of_them_and_shows_its_played_only_layer_for_one_round(TestRunner r)
    {
        var def = Kind("fx.all", Round, Beam(), new EffectLayerDef { Name = "Field", Surface = new SurfaceDef { Pattern = SurfaceDef.Threads, Strength = 0.5 } },
            new EffectLayerDef { Name = "Hit", OnPlay = true, Lasts = 0.3, FadeOut = 0.3, Surface = new SurfaceDef { Colour = "#FF2030" } },
            Flight(12, 0.3), new EffectLayerDef { Name = "Smoke", Particles = new ParticlesDef() }, new EffectLayerDef { Name = "Lamp", Light = new GlowDef { Flicker = 1 } });
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        await r.Frame();
        t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "all", Pos = new Vec2(0, 0) });
        await r.Frames(Settle);
        var node = t.Node("all");
        Check.Equal(1, Within(node).OfType<EffectLine>().Count(), "the line layer is drawn");
        var lamps = Within(node).OfType<EffectLine>().Single().GetChildren().OfType<OmniLight3D>().OrderBy(l => l.Position.Z).ToList();
        Check.That(lamps.Count > 3, $"the line lights the table along its length, not from one spot: {lamps.Count} lights");
        Check.That(lamps[0].Position.Z < -2 && lamps[^1].Position.Z > 2, $"from one end to the other: {lamps[0].Position.Z:0.#} to {lamps[^1].Position.Z:0.#}");
        Check.That(lamps.All(l => l.LightColor.B > l.LightColor.R * 1.5f), "in the line's own colour");
        Check.Equal(1, Within(node).OfType<EffectSurface>().Count(), "the surface layer is drawn, the played-only one is not");
        var volley = Within(node).OfType<EffectVolley>().Single();
        Check.Equal(1, volley.GetChildren().OfType<MeshInstance3D>().Count(), "the flight carries its line");
        Check.Equal(2, volley.GetChildren().OfType<MultiMeshInstance3D>().Count(), "and the picture at each head and the one where each lands");
        Check.Equal(2, volley.GetChildren().OfType<GpuParticles3D>().Count(), "and the particles left behind and those given off where they land");
        Check.Equal(1, volley.GetChildren().OfType<OmniLight3D>().Count(), "and its light");
        Check.Equal(3, Within(node).OfType<GpuParticles3D>().Count(), "with the particles layer beside them");
        Check.That(Within(node).OfType<EffectLight>().Any(), "the light layer is lit");
        await Wait(r, Round * 2);
        Check.That(Within(t.Node("all")).OfType<EffectLine>().Single().Visible, "a line with no time set keeps shining");
        Check.That(Within(t.Node("all")).OfType<EffectSurface>().Single().Visible, "and a surface with none stays shown");

        t.S.Do(new PlayEffect { Layer = U, Id = "all" });
        await r.Frames(Settle);
        Check.Equal(2, Within(t.Node("all")).OfType<EffectSurface>().Count(), "played once, the played-only layer shows");
        await Wait(r, Round * 2);
        Check.Equal(1, Within(t.Node("all")).OfType<EffectSurface>().Count(), "and is gone after the round");
        Check.Equal(0, t.Errors.Count, "nothing was refused: " + string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_layer_given_a_time_shows_for_it_each_round_and_is_gone_for_the_rest(TestRunner r)
    {
        var grows = new EffectLayerDef
        {
            Name = "Ring", Starts = 0.3, Lasts = PulseOn, Turns = 90, Grows = new() { new(0, 0.5), new(1, 2) }, Colours = new() { new(0, "#FFFFFF"), new(1, "#FF000080") },
            Surface = new SurfaceDef { Size = new Vec3(2, 1, 2) },
        };
        var def = Kind("fx.pulse", Round, Beam(PulseOn), grows, new EffectLayerDef { Name = "Lamp", Lasts = PulseOn, Light = new GlowDef() });
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        await r.Frame();
        t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "pulse", Pos = new Vec2(0, 0) });
        await r.Frames(Settle);
        int lit = 0, dark = 0, both = 0, lamp = 0;
        float least = float.MaxValue, most = 0;
        ulong until = Time.GetTicksMsec() + (ulong)(Round * 3 * 1000);
        while (Time.GetTicksMsec() < until)
        {
            var line = Within(t.Node("pulse")).OfType<EffectLine>().Single();
            var surface = Within(t.Node("pulse")).OfType<EffectSurface>().Single();
            if (line.Visible) lit++;
            else dark++;
            if (line.Visible && surface.Visible) both++;
            if (Within(t.Node("pulse")).OfType<EffectLight>().Single().Visible) lamp++;
            if (surface.Visible) (least, most) = (Mathf.Min(least, surface.Scale.X), Mathf.Max(most, surface.Scale.X));
            await r.Frame();
        }
        Check.That(lit > 0 && dark > lit, $"over three rounds the line is lit for the smaller part of the time: lit {lit} frames, dark {dark}");
        Check.Equal(0, both, "the surface starts after the line has gone");
        Check.That(lamp > 0 && lamp < lit + dark, $"the light shines for its own time: {lamp} of {lit + dark} frames");
        Check.That(most > least * 1.5f && least >= 0.99f && most <= 4.01f, $"while it shows the surface grows from half its size to twice: {least:0.##} to {most:0.##}");
    }

    [NodeTest]
    static async Task A_line_bends_a_surface_takes_other_shapes_and_a_flight_carries_surfaces(TestRunner r)
    {
        var bolt = new EffectLayerDef
        {
            Name = "Bolt",
            Line = new EffectLineDef
            {
                From = new Vec3(0, 4, 0), To = new Vec3(0, 0, 0), Path = EffectLineDef.Jagged, Bend = 0.5, Bends = 8, Strikes = 20, Along = EffectLineDef.Dashes, Strength = 1, Light = 2,
            },
        };
        var shapes = SurfaceDef.Shapes.Select((shape, n) => new EffectLayerDef
        {
            Name = shape, Surface = new SurfaceDef { Shape = shape, Pattern = SurfaceDef.Patterns[n % SurfaceDef.Patterns.Length], Strength = 0.5, Facing = 30, Lean = 10, Fade = 0.5 },
        }).ToList();
        var flight = Flight(6, 0.3);
        var ring = new SurfaceDef { Shape = SurfaceDef.Disc };
        flight.Flight!.Layers.Add(new EffectLayerDef { Name = "Ring", Shown = EffectLayerDef.WhereItLands, Lasts = 0.3, Grows = new() { new(0, 0.2), new(1, 1) }, Surface = ring });
        var motes = new EffectLayerDef { Name = "Motes", Particles = new ParticlesDef { Shape = ParticlesDef.Ring, Box = new Vec3(1, 0.1, 1), Amount = 6, Life = 0.5 } };
        var cloud = new EffectLayerDef { Name = "Cloud", Particles = new ParticlesDef { Shape = ParticlesDef.Ball, Box = new Vec3(1, 1, 1), Amount = 6, Life = 0.5 } };
        var def = Kind("fx.reach", Round, shapes.Prepend(bolt).Append(flight).Append(motes).Append(cloud).ToArray());
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        await r.Frame();
        t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "reach", Pos = new Vec2(0, 0) });
        await r.Frames(Settle);
        var node = t.Node("reach");
        var line = Within(node).OfType<EffectLine>().Single();
        Vector3[] Path() => ((ShaderMaterial)line.MaterialOverride).GetShaderParameter("points").AsVector3Array();
        int Count() => ((ShaderMaterial)line.MaterialOverride).GetShaderParameter("count").AsInt32();
        Check.Equal(10, Count(), "a jagged line runs through its bends");
        var first = Path().Take(10).ToArray();
        Check.That(first[0].IsEqualApprox(new Vector3(0, 4, 0)) && first[9].IsEqualApprox(Vector3.Zero), $"from its start to its end: {first[0]} to {first[9]}");
        Check.That(first.Skip(1).Take(8).Any(q => Mathf.Abs(q.X) > 0.01f || Mathf.Abs(q.Z) > 0.01f), "straying on the way");
        await Wait(r, 0.2);
        Check.That(!Path().Take(10).SequenceEqual(first), "and strikes anew as its time goes");
        Check.That(line.GetChildren().OfType<OmniLight3D>().Any(), "its lights follow it");
        var surfaces = Within(node).OfType<EffectSurface>().ToList();
        Check.Equal(SurfaceDef.Shapes.Length, surfaces.Count, "every shape of surface is drawn");
        Check.Equal("SphereMesh,SphereMesh,BoxMesh,PlaneMesh,CylinderMesh,CylinderMesh,QuadMesh", string.Join(",", surfaces.Select(s => s.Mesh.GetType().Name)), "each on its own form");
        Check.That(surfaces.All(s => s.Visible), "and shown");
        var volley = Within(node).OfType<EffectVolley>().Single();
        Check.Equal(3, volley.GetChildren().OfType<MultiMeshInstance3D>().Count(), "the flight carries its surface beside the pictures at its head and where it lands");
        var given = Within(node).OfType<GpuParticles3D>().Where(g => g.GetParent() == node).Select(g => ((ParticleProcessMaterial)g.ProcessMaterial).EmissionShape).ToList();
        Check.That(given.Contains(ParticleProcessMaterial.EmissionShapeEnum.Ring) && given.Contains(ParticleProcessMaterial.EmissionShapeEnum.Sphere), "particles are given off from a ring and from a ball");
        await Wait(r, Round);
        Check.Equal(0, t.Errors.Count, "nothing was refused: " + string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task The_piece_list_draws_an_effect_of_layers_from_its_layers(TestRunner r)
    {
        var blue = Kind("fx.blue", 5, Beam());
        var surface = Kind("fx.surface", 5, new EffectLayerDef { Surface = new SurfaceDef { Colour = "#FF2030" } });
        var a = EffectFx.Icon(blue.Effect!).GetImage();
        var b = EffectFx.Icon(surface.Effect!).GetImage();
        float Blue(Image i) => Enumerable.Range(0, i.GetWidth()).Sum(x => Enumerable.Range(0, i.GetHeight()).Sum(y => i.GetPixel(x, y).B * i.GetPixel(x, y).A));
        float Red(Image i) => Enumerable.Range(0, i.GetWidth()).Sum(x => Enumerable.Range(0, i.GetHeight()).Sum(y => i.GetPixel(x, y).R * i.GetPixel(x, y).A));
        Check.That(Blue(a) > Red(a) && Blue(a) > 1, $"a blue line's picture is blue: blue {Blue(a):0}, red {Red(a):0}");
        Check.That(Red(b) > Blue(b) && Red(b) > 1, $"a red surface's picture is red: red {Red(b):0}, blue {Blue(b):0}");
        Check.That(EffectFx.Icon(blue.Effect!) == EffectFx.Icon(blue.Effect!.Clone()), "the same layers share one picture");
        foreach (var start in KTable.Client.Effects.EffectStarts.All)
        {
            var picture = EffectFx.Icon(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() { start.Make() } }).GetImage();
            Check.That(Enumerable.Range(0, picture.GetWidth()).Any(x => Enumerable.Range(0, picture.GetHeight()).Any(y => picture.GetPixel(x, y).A > 0.2f)), $"the starting point {start.Id} has a picture");
        }
        var hollow = KTable.Core.Json.Deserialize<PieceDef>("{\"id\":\"fx.hollow\",\"name\":\"Hollow\",\"effect\":{\"kind\":\"layers\",\"layers\":[{\"name\":\"Core\"},{\"name\":\"Halo\"}]}}");
        Check.That(hollow.Effect!.Layers!.Count == 0 && EffectFx.Icon(hollow.Effect) != null, "an effect whose layers an older build left unreadable still has its picture for the list");
        await r.Frame();
    }

    [ScreenTest]
    static async Task A_line_keeps_its_colour_over_a_bright_table_and_from_straight_above(TestRunner r)
    {
        var def = Kind("fx.beam", 5, Beam(light: 0));
        var h = await HudTests.Host(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        h.Hud.Visible = false;
        h.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "beam", Pos = new Vec2(0, 0) });
        var rig = h.Table.Rig;
        foreach (bool topDown in new[] { true, false })
        {
            if (rig.TopDown != topDown) rig.ToggleTopDown();
            rig.Frame(Coords.ToWorld(new Vec2(0, 0)), 8);
            await r.Frames(40);
            var shot = r.GetViewport().GetTexture().GetImage();
            Color At(Vec2 map)
            {
                var p = rig.Screen(Coords.ToWorld(map) + Vector3.Up * 0.3f);
                return shot.GetPixel(Mathf.Clamp((int)p.X, 0, shot.GetWidth() - 1), Mathf.Clamp((int)p.Y, 0, shot.GetHeight() - 1));
            }
            Color beside = At(new Vec2(BesideCore, 0)), away = At(new Vec2(OffGrid + 3, OffGrid)), past = At(new Vec2(OffGrid, OffGrid + 4));
            string where = topDown ? "from straight above" : "tilted";
            Check.That(away.R8 > BrightTable && away.G8 > BrightTable - 40, $"the table is bright ({where}): {away.ToHtml(false)}");
            Check.That(beside.B > beside.R + 0.2f && beside.B > beside.G + 0.1f, $"beside its middle the line is blue, not washed white ({where}): {beside.ToHtml(false)}");
            Check.That(Mathf.Abs(past.R - away.R) < 0.05f && Mathf.Abs(past.B - away.B) < 0.05f, $"past its end there is only table ({where}): {past.ToHtml(false)} against {away.ToHtml(false)}");
        }
    }

    [ScreenTest]
    static async Task An_effect_built_and_taken_down_in_one_frame_survives_the_collector_running_beside_it(TestRunner r)
    {
        var smoke = new ParticlesDef { Amount = 8, Life = 1, Smoke = ParticlesDef.ColdSmoke };
        var layered = Kind("fx.churn", 1, new EffectLayerDef { Particles = smoke }, Flight(8, 0.5), Beam(0.4), new EffectLayerDef { Lasts = 0.5, Surface = new SurfaceDef() });
        var h = await HudTests.Host(r, pieces: 0, packs: new[] { "fx", FirmeEffects.PackId }, prepare: store =>
        {
            StandardPacks.Ensure(store);
            store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, layered);
        });
        h.Hud.Visible = false;
        string barrage = h.S.Store.Pack(FirmeEffects.PackId)!.Pieces.First(d => d.Effect is { Kind: "barrage" }).Id;
        bool collecting = true;
        var collector = Task.Run(() =>
        {
            while (collecting)
            {
                System.GC.Collect();
                System.Threading.Thread.Sleep(1);
            }
        });
        try
        {
            for (int i = 0; i < ChurnRounds; i++)
            {
                string id = "c" + i;
                h.S.Do(new SpawnPiece { Layer = U, Def = i % 2 == 0 ? layered.Id : barrage, Id = id, Pos = new Vec2(i % 5 * 3, 0) });
                h.S.Do(new SetPieceOption { Layer = U, Id = id, Name = PieceOptions.EffectOff, Value = true });
                await r.Frame();
                h.S.Do(new DeletePiece { Layer = U, Id = id });
            }
            await r.Frames(Settle);
        }
        finally
        {
            collecting = false;
            await collector;
        }
        Check.That(EffectFx.KeptNow < MostKept, $"what was held past its frame is let go again: {EffectFx.KeptNow} still held");
    }

    static async Task<(string Text, bool Failed)> Call(AgentEndpoint agent, string tool, string args)
    {
        var reply = await agent.Handle($$$"""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"{{{tool}}}","arguments":{{{args}}}}}""") ?? "";
        var result = JsonNode.Parse(reply)?["result"];
        return (result?["content"]?[0]?["text"]?.GetValue<string>() ?? "", result?["isError"]?.GetValue<bool>() != false);
    }

    static List<string> Heads(PieceStudio studio) => Within(studio).OfType<Button>().Where(b => b.IsVisibleInTree()).Select(b => b.Text).ToList();

    static Button Tipped(PieceStudio studio, string tip) => Within(studio).OfType<Button>().First(b => b.IsVisibleInTree() && b.TooltipText == tip);

    static async Task Starting_points_and_the_sheet(TestRunner r, StudioTests.Rig rig, AgentEndpoint agent, PieceDef d)
    {
        var started = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Blaze + "," + Rain + "," + Former + "]"));
        Check.That(!started.Failed, "layers begun from starting points are set: " + started.Text);
        var blaze = d.Effect!.Layers![0];
        Check.That(blaze is { Name: "Blaze", Particles: { Sprite: "flame", Amount: 30 }, Colours.Count: > 2 }, "a starting point gives the layer its look, and what was given is changed");
        var rain = d.Effect.Layers[1];
        Check.That(rain.Flight is { Count: 7, Layers.Count: 1 } && rain.Flight.Layers[0] is { Shown: EffectLayerDef.WhereItLands, Particles.Sprite: "spark" }, "also for a flight and what it carries");
        Check.That(d.Effect.Layers[2] is { Type: EffectLayerDef.LineType, Lasts: 0.5, Line.Width: 0.7 }, "a beam written the earlier way is taken as a line");

        (rig.Studio.EffectPick.Layer, rig.Studio.EffectPick.Child) = (1, 0);
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Check.That(Within(rig.Studio).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == "Shown"), "a layer inside a flight says where on each one it is shown");
        Check.Equal(4, Within(rig.Studio).OfType<EffectBar>().Count(b => b.IsVisibleInTree()), "and has a row and a bar of its own under its flight");
        Tipped(rig.Studio, "A new layer").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        var pop = Within(rig.Studio).OfType<PopupPanel>().First();
        Check.That(Within(pop).OfType<CheckBox>().Any(c => c.Text == "Inside Rain" && c.ButtonPressed), "with a flight's layer picked, a new layer is offered inside the flight");
        var tiles = Within(pop).OfType<Button>().Where(b => b is not CheckBox).ToList();
        Check.Equal(KTable.Client.Effects.EffectStarts.All.Length, tiles.Count, "every starting point is offered with its picture");
        Check.That(tiles.All(t => Within(t).OfType<TextureRect>().Single().Texture != null), "each with a picture");
        tiles.First(t => Within(t).OfType<Label>().Single().Text == "Smoke").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(rain.Flight!.Layers.Count == 2 && rain.Flight.Layers[1] is { Name: "Smoke", Shown: EffectLayerDef.Behind }, "picking one puts it inside the flight, after the picked layer");
        Tipped(rig.Studio, "A new layer").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        pop = Within(rig.Studio).OfType<PopupPanel>().First();
        Within(pop).OfType<Button>().First(b => b is not CheckBox && Within(b).OfType<Label>().Single().Text == "Ring").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(rain.Flight.Layers.Count == 3 && rain.Flight.Layers[2] is { Name: "Ring", Shown: EffectLayerDef.WhereItLands, Surface.Shape: SurfaceDef.Disc }, "a surface goes inside it too, shown where each one lands");
        Tipped(rig.Studio, "Delete the layer").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        (rig.Studio.EffectPick.Layer, rig.Studio.EffectPick.Child) = (1, 1);
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Tipped(rig.Studio, "Duplicate").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.Equal("Sparks,Smoke,Smoke 2", string.Join(",", rain.Flight.Layers.Select(l => l.Name)), "a copy goes under it with a name of its own");
        Tipped(rig.Studio, "Up one").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.Equal("Sparks,Smoke 2,Smoke", string.Join(",", rain.Flight.Layers.Select(l => l.Name)), "and moves up among the flight's layers");
        Tipped(rig.Studio, "Delete the layer").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(rain.Flight.Layers.Count == 2 && rig.Studio.EffectPick.Child == -1, "deleting it leaves the flight picked");
        Tipped(rig.Studio, "A new layer").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        pop = Within(rig.Studio).OfType<PopupPanel>().First();
        Within(pop).OfType<CheckBox>().Single().ButtonPressed = false;
        Within(pop).OfType<Button>().First(b => b is not CheckBox && Within(b).OfType<Label>().Single().Text == "Dome").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.Equal("Blaze,Rain,Dome,Old", string.Join(",", d.Effect.Layers.Select(l => l.Name)), "with Inside unticked the new layer goes after the flight");
        Check.That(d.Effect.Layers[2].Surface is { Size.X: 1 }, "sized to the piece the effect was made at");
        Tipped(rig.Studio, "Down one").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.Equal("Blaze,Rain,Old,Dome", string.Join(",", d.Effect.Layers.Select(l => l.Name)), "and moves down among the effect's layers");
        Check.That(new[] { "PLACE", "TIME", "CHANGE", "SURFACE" }.All(s => Heads(rig.Studio).Any(h => h.Contains(s))), "a surface shows the same place, time and change sections with its own");
    }

    [ScreenTest]
    static async Task An_agent_gives_an_effect_its_layers_and_the_studio_lists_and_changes_them(TestRunner r)
    {
        var rig = await StudioTests.Open(r);
        var agent = new AgentEndpoint(new Settings()) { Studio = rig.Studio };
        r.AddChild(agent);
        Check.That(!(await Call(agent, "studio_new_effect", """{"name":"Ray","kind":"layers","width":1,"height":8}""")).Failed, "an effect of layers is made");
        var d = rig.Studio.Pack.Pieces.First(p => p.Name == "Ray");
        Check.That(d.Effect is { Layered: true, Layers.Count: 0 } && d.Effect.MadeAt == new Size2(1, 8), "it starts with no layers, made at its own size");
        var set = await Call(agent, "studio_set_effect", With(d.Id, "\"every\":4,\"layers\":[" + Halo + "," + Sparks + "]"));
        Check.That(!set.Failed, "the layers are set: " + set.Text);
        Check.Equal("line,particles", string.Join(",", d.Effect!.Layers!.Select(l => l.Type)), "in the order given");
        Check.Equal(4.0, d.Effect.Every, "with the round's length");
        var bad = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Odd + "]"));
        Check.That(bad.Failed && bad.Text.Contains("sprite"), "a sprite there is not is refused by name: " + bad.Text);
        Check.Equal(2, d.Effect.Layers!.Count, "and the layers stay as they were");
        var holed = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Sparks + "," + Holed + "]"));
        Check.That(holed.Failed && holed.Text.Contains("layers[1].colours"), "a null where a list goes is refused by its place: " + holed.Text);
        Check.That(d.Effect.Layers!.Count == 2 && d.Effect.Layers[0].Line != null, "and nothing of it is taken");
        var lost = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[{\"start\":\"lava\"}]"));
        Check.That(lost.Failed && lost.Text.Contains("start is one of") && lost.Text.Contains("smoke"), "a starting point there is not is refused with the ones there are: " + lost.Text);
        var blank = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Sparks + ",{\"name\":\"Glow\"}]"));
        Check.That(blank.Failed && blank.Text.Contains("Glow: a layer is one of"), "a layer of no block is refused by its name: " + blank.Text);
        Check.That(d.Effect.Layers!.Count == 2, "and the layers stay as they were");
        Check.That(rig.Studio.FlushPack(), "the pack saves");
        var kept = rig.OnDisk().Pieces.First(p => p.Name == "Ray").Effect!;
        Check.That(kept.Layers is { Count: 2 } && kept.Layers[0] is { Tinted: true, Line.Width: 0.9 }, "the pack on disk holds the layers");

        await r.Frames(Settle);
        var texts = Within(rig.Studio).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text).ToList();
        Check.That(texts.Contains("Halo") && texts.Contains("Sparks"), "the studio lists both layers by name");
        Check.That(Heads(rig.Studio).Any(h => h.Contains("LAYERS") && h.Contains('2')), "under Layers, with their count: " + string.Join(" | ", Heads(rig.Studio).Where(h => h.Length > 0)));
        Check.That(new[] { "PLACE", "TIME", "CHANGE", "LINE" }.All(s => Heads(rig.Studio).Any(h => h.Contains(s))), "and shows the picked layer's place, time, change and its own settings");
        Check.Equal(2, Within(rig.Studio).OfType<EffectBar>().Count(b => b.IsVisibleInTree()), "each row carries the bar of when it shows");
        var width = Within(rig.Studio).OfType<Label>().First(l => l.IsVisibleInTree() && l.Text == "Width");
        var field = width.GetParent().GetChild<LineEdit>(width.GetIndex() + 1);
        field.Text = "1.5";
        field.EmitSignal(LineEdit.SignalName.TextSubmitted, "1.5");
        await r.Frames(Settle);
        Check.Equal(1.5, d.Effect.Layers![0].Line!.Width, "typing a width changes the layer");
        var lasts = Within(rig.Studio).OfType<Label>().First(l => l.IsVisibleInTree() && l.Text == "Lasts");
        var time = lasts.GetParent().GetChild<LineEdit>(lasts.GetIndex() + 1);
        time.Text = "1";
        time.EmitSignal(LineEdit.SignalName.TextSubmitted, "1");
        await r.Frames(Settle);
        var bar = Within(rig.Studio).OfType<EffectBar>().First(b => b.IsVisibleInTree());
        Check.That(d.Effect.Layers![0].Lasts == 1 && bar.Bar.To == 1 && bar.Every == 4, $"typing how long it lasts shortens its bar: to {bar.Bar.To} of {bar.Every}");
        rig.Studio.EffectPick.Layer = 1;
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Check.That(Heads(rig.Studio).Any(h => h.Contains("EMISSION")), "picking the particles layer shows its settings instead");
        (rig.Studio.EffectPick.Layer, rig.Studio.EffectPick.Child) = (0, 0);
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Check.That(rig.Studio.EffectPick.Child == -1 && Heads(rig.Studio).Any(h => h.Contains("LINE")), "a pick left on a carried layer no longer there falls back to its layer");

        await Starting_points_and_the_sheet(r, rig, agent, d);

        Check.That(!(await Call(agent, "studio_set_effect", With(d.Id, "\"kind\":\"smoke\""))).Failed, "it can go back to a kind");
        Check.That(d.Effect is { Kind: "smoke", Layers: null, MadeAt: null }, "which takes the layers away");
    }

    [ScreenTest]
    static async Task The_picked_layer_s_dots_are_dragged_in_the_view_and_the_effect_pauses_and_stops_at_a_moment(TestRunner r)
    {
        var rig = await StudioTests.Open(r);
        var agent = new AgentEndpoint(new Settings()) { Studio = rig.Studio };
        r.AddChild(agent);
        Check.That(!(await Call(agent, "studio_new_effect", """{"name":"Ray","kind":"layers","width":4,"height":4}""")).Failed, "an effect of layers is made");
        var d = rig.Studio.Pack.Pieces.First(p => p.Name == "Ray");
        string line = """{"name":"Ray","lasts":1,"line":{"from":{"x":0,"y":0.5,"z":1.5},"to":{"x":0,"y":0.5,"z":-1.5},"width":0.3}}""";
        string lit = """{"start":"dome"},{"start":"lamp"},{"start":"smoke"},{"start":"falling"}""";
        var set = await Call(agent, "studio_set_effect", With(d.Id, "\"every\":4,\"layers\":[" + line + "," + lit + "]"));
        Check.That(!set.Failed, "the layers are set: " + set.Text);
        var studio = rig.Studio;
        if (studio.View != "table") studio.SetView("table");
        (studio.EffectPick.Layer, studio.EffectPick.Child) = (0, -1);
        studio.RebuildInspector();
        await r.Frames(Settle * 3);
        var handles = studio.EffectHandles!;
        string Dots() => string.Join(",", handles.Shown.OrderBy(x => x));
        Check.Equal("from,to", Dots(), "a picked line has a dot at each end");
        var knob = handles.Knob("to")!;
        Check.That(knob.Visible && new Rect2(Vector2.Zero, r.GetViewport().GetVisibleRect().Size).HasPoint(knob.GlobalPosition), $"in the view: {knob.GlobalPosition}");
        var was = d.Effect!.Layers![0].Line!.To;
        knob.Dragged!(knob.GlobalPosition + knob.Size / 2 + new Vector2(60, 0), false);
        await r.Frames(2);
        Check.That(d.Effect.Layers[0].Line!.To == was, "while it is dragged the layer keeps its place");
        knob.Dropped!();
        await r.Frames(Settle);
        var moved = d.Effect.Layers[0].Line!.To;
        Check.That(moved.Y == was.Y && (Math.Abs(moved.X - was.X) > 0.05 || Math.Abs(moved.Z - was.Z) > 0.05), $"let go, the end is where it was dragged, at the same height: {was} to {moved}");
        knob = handles.Knob("to")!;
        knob.Dragged!(knob.GlobalPosition + knob.Size / 2 + new Vector2(0, -50), true);
        knob.Dropped!();
        await r.Frames(Settle);
        var lifted = d.Effect.Layers[0].Line!.To;
        Check.That(lifted.Y > moved.Y + 0.05 && Math.Abs(lifted.X - moved.X) < 0.02 && Math.Abs(lifted.Z - moved.Z) < 0.02, $"with Shift it is raised where it stands: {moved} to {lifted}");
        var shown = new[] { "at,size,top", "at", "at,box", "from,spread,to" };
        for (int n = 0; n < shown.Length; n++)
        {
            (studio.EffectPick.Layer, studio.EffectPick.Child) = (n + 1, -1);
            studio.RebuildInspector();
            await r.Frames(Settle);
            Check.Equal(shown[n], Dots(), $"the {d.Effect.Layers[n + 1].Type} layer has its own dots");
        }
        var spread = handles.Knob("spread")!;
        var box = d.Effect.Layers[4].Flight!.ToBox;
        spread.Dragged!(spread.GlobalPosition + spread.Size / 2 + new Vector2(40, 10), false);
        spread.Dropped!();
        await r.Frames(Settle);
        Check.That(d.Effect.Layers[4].Flight!.ToBox != box && d.Effect.Layers[4].Flight!.ToBox.Y == box.Y, "dragging a flight's spread changes the ground it lands on");
        (studio.EffectPick.Layer, studio.EffectPick.Child) = (4, 0);
        studio.RebuildInspector();
        await r.Frames(Settle);
        Check.Equal("", Dots(), "a layer inside a flight has no place of its own to drag");

        (studio.EffectPick.Layer, studio.EffectPick.Child) = (0, -1);
        studio.RebuildInspector();
        await r.Frames(Settle);
        var time = studio.EffectTime;
        EffectLine Drawn() => Within(studio.T).OfType<EffectLine>().Single();
        Check.Equal(d.Id, EffectFx.Previewed, "the effect in hand plays from the start of its round");
        await Wait(r, 0.3);
        Check.That(time.Clock > 0.1f && time.Clock < 1 && Drawn().Visible, $"its clock runs and the line, lasting a second, shows: {time.Clock:0.##}");
        Tipped(studio, "Pause or play the effect").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        float held = time.Clock;
        await Wait(r, 0.3);
        Check.That(time.Paused && EffectFx.Rate == 0 && Mathf.Abs(time.Clock - held) < 0.001f, $"paused, the clock stands: {held:0.###} then {time.Clock:0.###}");
        time.Seek(2);
        ulong until = Time.GetTicksMsec() + 4000;
        while (time.Seeking && Time.GetTicksMsec() < until) await r.Frame();
        await r.Frames(Settle);
        Check.That(time.Paused && Mathf.Abs(time.Clock - 2) < 0.05f && EffectFx.Rate == 0, $"asked for the second second, it runs there and stops: {time.Clock:0.###}");
        Check.That(!Drawn().Visible, "where the line has already gone");
        var ruler = Within(studio).OfType<EffectRuler>().First(x => x.IsVisibleInTree());
        ruler._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(ruler.Size.X * 0.125f, 4) });
        ruler._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(ruler.Size.X * 0.125f, 4) });
        until = Time.GetTicksMsec() + 4000;
        await r.Frames(2);
        while (time.Seeking && Time.GetTicksMsec() < until) await r.Frame();
        await r.Frames(Settle);
        Check.That(Mathf.Abs(time.Clock - 0.5f) < 0.05f && Drawn().Visible, $"a click on the ruler stops it at that moment, where the line shows: {time.Clock:0.###}");
        Tipped(studio, "Pause or play the effect").EmitSignal(BaseButton.SignalName.Pressed);
        await r.Frames(Settle);
        Check.That(!time.Paused && EffectFx.Rate == 1, "played again, it runs on");
        Check.That(!(await Call(agent, "studio_set_effect", With(d.Id, "\"kind\":\"smoke\""))).Failed, "the effect goes back to a kind");
        await r.Frames(Settle);
        Check.That(EffectFx.Previewed == null && EffectFx.Rate == 1 && Dots() == "", "and nothing of the layers' clock or dots is left on");
    }
}
