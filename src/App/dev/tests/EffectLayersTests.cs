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

    static EffectLayerDef Beam(double on = 0, double light = 3) => new()
    {
        Name = "Beam", Beam = new BeamDef { From = new Vec3(0, 0.3, 3), To = new Vec3(0, 0.3, -3), Width = 0.8, Colour = "#2040FF", Core = 0.1, Body = 0.9, Glow = 0.4, On = on, Light = light },
    };

    const string Halo = """{"name":"Halo","beam":{"from":{"x":0,"y":0.3,"z":4},"to":{"x":0,"y":0.3,"z":-4},"width":0.9,"colour":"#3A66FF","tinted":true}}""";
    const string Sparks = """{"name":"Sparks","particles":{"sprite":"spark","add":true,"amount":12}}""";
    const string Odd = """{"name":"Odd","particles":{"sprite":"glitter"}}""";
    const string Holed = """{"name":"Holed","particles":{"colours":null}}""";

    static string With(string id, string rest) => "{\"id\":\"" + id + "\"," + rest + "}";

    static async Task Wait(TestRunner r, double seconds)
    {
        ulong until = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (Time.GetTicksMsec() < until) await r.Frame();
    }

    [NodeTest]
    static async Task A_piece_made_of_layers_draws_each_of_them_and_shows_its_played_only_layer_for_one_round(TestRunner r)
    {
        var shots = new ShotsDef { Count = 12, Flight = 0.3, HeadSize = 0.2, Flash = 0.5 };
        shots.Tails.Add(new TailDef { Seconds = 0.4 });
        shots.Trail.Add(new ParticlesDef { Amount = 4, Life = 0.3 });
        shots.Landing.Add(new ParticlesDef { Amount = 3, Life = 0.3 });
        var def = Kind("fx.all", Round, Beam(), new EffectLayerDef { Name = "Field", Shell = new ShellDef() },
            new EffectLayerDef { Name = "Hit", OnPlay = true, Shell = new ShellDef { Flash = 0.3, Colour = "#FF2030" } },
            new EffectLayerDef { Name = "Shots", Shots = shots }, new EffectLayerDef { Name = "Smoke", Particles = new ParticlesDef() }, new EffectLayerDef { Name = "Lamp", Light = new GlowDef() });
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        await r.Frame();
        t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "all", Pos = new Vec2(0, 0) });
        await r.Frames(Settle);
        var node = t.Node("all");
        Check.Equal(1, Within(node).OfType<EffectBeam>().Count(), "the beam layer is drawn");
        var lamps = Within(node).OfType<EffectBeam>().Single().GetChildren().OfType<OmniLight3D>().OrderBy(l => l.Position.Z).ToList();
        Check.That(lamps.Count > 3, $"the beam lights the table along its length, not from one spot: {lamps.Count} lights");
        Check.That(lamps[0].Position.Z < -2 && lamps[^1].Position.Z > 2, $"from one end to the other: {lamps[0].Position.Z:0.#} to {lamps[^1].Position.Z:0.#}");
        Check.That(lamps.All(l => l.LightColor.B > l.LightColor.R * 2), "in the beam's own colour");
        Check.Equal(1, Within(node).OfType<EffectShell>().Count(), "the shell layer is drawn, the played-only one is not");
        var volley = Within(node).OfType<EffectVolley>().Single();
        Check.Equal(1, volley.GetChildren().OfType<MeshInstance3D>().Count(), "the shots carry their tail");
        Check.Equal(2, volley.GetChildren().OfType<MultiMeshInstance3D>().Count(), "and their heads and landing flashes");
        Check.Equal(2, volley.GetChildren().OfType<GpuParticles3D>().Count(), "and the particles along the flight and where they land");
        Check.Equal(3, Within(node).OfType<GpuParticles3D>().Count(), "with the particles layer beside them");
        Check.That(Within(node).OfType<EffectLight>().Any(), "the light layer is lit");
        await Wait(r, Round * 2);
        Check.That(Within(t.Node("all")).OfType<EffectBeam>().Single().Visible, "a beam with no time set keeps shining");
        Check.That(Within(t.Node("all")).OfType<EffectShell>().Single().Visible, "and a shell with no flash stays shown");

        t.S.Do(new PlayEffect { Layer = U, Id = "all" });
        await r.Frames(Settle);
        Check.Equal(2, Within(t.Node("all")).OfType<EffectShell>().Count(), "played once, the played-only layer shows");
        await Wait(r, Round * 2);
        Check.Equal(1, Within(t.Node("all")).OfType<EffectShell>().Count(), "and is gone after the round");
        Check.Equal(0, t.Errors.Count, "nothing was refused: " + string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_beam_given_a_time_shines_for_it_each_round_and_is_dark_for_the_rest(TestRunner r)
    {
        var def = Kind("fx.pulse", Round, Beam(PulseOn));
        var t = OfflineTable.Make(r, pieces: 0, packs: new[] { "fx" }, prepare: store => store.RegisterDef(new PackManifest { Id = "fx", Name = "Fx" }, def));
        await r.Frame();
        t.S.Do(new SpawnPiece { Layer = U, Def = def.Id, Id = "pulse", Pos = new Vec2(0, 0) });
        await r.Frames(Settle);
        int lit = 0, dark = 0;
        ulong until = Time.GetTicksMsec() + (ulong)(Round * 3 * 1000);
        while (Time.GetTicksMsec() < until)
        {
            var beam = Within(t.Node("pulse")).OfType<EffectBeam>().Single();
            if (beam.Visible) lit++;
            else dark++;
            await r.Frame();
        }
        Check.That(lit > 0 && dark > lit, $"over three rounds it is lit for the smaller part of the time: lit {lit} frames, dark {dark}");
    }

    [NodeTest]
    static async Task The_piece_list_draws_an_effect_of_layers_from_its_layers(TestRunner r)
    {
        var blue = Kind("fx.blue", 5, Beam());
        var shell = Kind("fx.shell", 5, new EffectLayerDef { Shell = new ShellDef { Colour = "#FF2030" } });
        var a = EffectFx.Icon(blue.Effect!).GetImage();
        var b = EffectFx.Icon(shell.Effect!).GetImage();
        float Blue(Image i) => Enumerable.Range(0, i.GetWidth()).Sum(x => Enumerable.Range(0, i.GetHeight()).Sum(y => i.GetPixel(x, y).B * i.GetPixel(x, y).A));
        float Red(Image i) => Enumerable.Range(0, i.GetWidth()).Sum(x => Enumerable.Range(0, i.GetHeight()).Sum(y => i.GetPixel(x, y).R * i.GetPixel(x, y).A));
        Check.That(Blue(a) > Red(a) && Blue(a) > 1, $"a blue beam's picture is blue: blue {Blue(a):0}, red {Red(a):0}");
        Check.That(Red(b) > Blue(b) && Red(b) > 1, $"a red shell's picture is red: red {Red(b):0}, blue {Blue(b):0}");
        Check.That(EffectFx.Icon(blue.Effect!) == EffectFx.Icon(blue.Effect!.Clone()), "the same layers share one picture");
        await r.Frame();
    }

    [ScreenTest]
    static async Task A_beam_keeps_its_colour_over_a_bright_table_and_from_straight_above(TestRunner r)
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
            Check.That(beside.B > beside.R + 0.2f && beside.B > beside.G + 0.1f, $"beside its core the beam is blue, not washed white ({where}): {beside.ToHtml(false)}");
            Check.That(Mathf.Abs(past.R - away.R) < 0.05f && Mathf.Abs(past.B - away.B) < 0.05f, $"past its end there is only table ({where}): {past.ToHtml(false)} against {away.ToHtml(false)}");
        }
    }

    [ScreenTest]
    static async Task An_effect_built_and_taken_down_in_one_frame_survives_the_collector_running_beside_it(TestRunner r)
    {
        var smoke = new ParticlesDef { Amount = 8, Life = 1, Smoke = ParticlesDef.ColdSmoke };
        var shots = new ShotsDef { Count = 8, Flight = 0.5, HeadSize = 0.2, Flash = 0.4 };
        shots.Trail.Add(new ParticlesDef { Amount = 3, Life = 0.4 });
        shots.Landing.Add(new ParticlesDef { Amount = 3, Life = 0.4, Sprite = "flame", Add = true });
        var layered = Kind("fx.churn", 1, new EffectLayerDef { Particles = smoke }, new EffectLayerDef { Shots = shots });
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
        Check.Equal("beam,particles", string.Join(",", d.Effect!.Layers!.Select(l => l.Type)), "in the order given");
        Check.Equal(4.0, d.Effect.Every, "with the round's length");
        var bad = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Odd + "]"));
        Check.That(bad.Failed && bad.Text.Contains("sprite"), "a sprite there is not is refused by name: " + bad.Text);
        Check.Equal(2, d.Effect.Layers!.Count, "and the layers stay as they were");
        var holed = await Call(agent, "studio_set_effect", With(d.Id, "\"layers\":[" + Sparks + "," + Holed + "]"));
        Check.That(holed.Failed && holed.Text.Contains("layers[1].particles.colours"), "a null where a list goes is refused by its place: " + holed.Text);
        Check.That(d.Effect.Layers!.Count == 2 && d.Effect.Layers[0].Beam != null, "and nothing of it is taken");
        Check.That(rig.Studio.FlushPack(), "the pack saves");
        var kept = rig.OnDisk().Pieces.First(p => p.Name == "Ray").Effect!;
        Check.That(kept.Layers is { Count: 2 } && kept.Layers[0].Beam is { Width: 0.9, Tinted: true }, "the pack on disk holds the layers");

        await r.Frames(Settle);
        var texts = Within(rig.Studio).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text).ToList();
        var heads = Within(rig.Studio).OfType<Button>().Where(b => b.IsVisibleInTree()).Select(b => b.Text).ToList();
        Check.That(texts.Contains("Halo") && texts.Contains("Sparks"), "the studio lists both layers by name");
        Check.That(heads.Any(h => h.Contains("LAYERS") && h.Contains('2')), "under Layers, with their count: " + string.Join(" | ", heads.Where(h => h.Length > 0)));
        Check.That(heads.Any(h => h.Contains("BEAM")), "and shows the picked layer's own settings");
        var width = Within(rig.Studio).OfType<Label>().First(l => l.IsVisibleInTree() && l.Text == "Width");
        var field = width.GetParent().GetChild<LineEdit>(width.GetIndex() + 1);
        field.Text = "1.5";
        field.EmitSignal(LineEdit.SignalName.TextSubmitted, "1.5");
        await r.Frames(Settle);
        Check.Equal(1.5, d.Effect.Layers![0].Beam!.Width, "typing a width changes the layer");
        rig.Studio.EffectPick.Layer = 1;
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Check.That(Within(rig.Studio).OfType<Button>().Any(b => b.IsVisibleInTree() && b.Text.Contains("EMISSION")), "picking the particles layer shows its settings instead");
        (rig.Studio.EffectPick.Layer, rig.Studio.EffectPick.Part, rig.Studio.EffectPick.At) = (0, EffectPick.Tail, 0);
        rig.Studio.RebuildInspector();
        await r.Frames(Settle);
        Check.That(rig.Studio.EffectPick.Part == "" && Within(rig.Studio).OfType<Button>().Any(b => b.IsVisibleInTree() && b.Text.Contains("BEAM")), "a pick left on a part no longer there falls back to its layer");

        Check.That(!(await Call(agent, "studio_set_effect", With(d.Id, "\"kind\":\"smoke\""))).Failed, "it can go back to a kind");
        Check.That(d.Effect is { Kind: "smoke", Layers: null, MadeAt: null }, "which takes the layers away");
    }
}
