using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using KTable.Client.Agent;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

static class StudioAgentEffects
{
    const string LayersHelp = "layers gives the effect its own layers in place of a kind's recipe (the kind becomes layers): how_to with topic effects lists the blocks, their fields and the starting points.";

    static readonly string KindList = string.Join(", ", EffectKinds.Kinds.Select(k => k.Id));

    internal static EffectDef Fresh(string kind, double w, double h) =>
        kind == EffectDef.LayersKind ? new EffectDef { Kind = kind, Layers = new(), MadeAt = new Size2(w, h) } : new EffectDef { Kind = kind };

    internal static AgentTool Tool(StudioAgentParts.Change change) => new("studio_set_effect",
        "Changes an effect kind's settings: kind, amount, height, puff, speed, wind, every (seconds), colour, light, smoke, density, volley (together or rolling). " + LayersHelp,
        Args.Schema(new Arg("id", "string", "the kind's id", true), new Arg("kind", "string", KindList),
            new Arg("amount", "number", "how much"), new Arg("height", "number", "how high"), new Arg("puff", "number", "puff size"), new Arg("speed", "number", "speed"),
            new Arg("wind", "number", "how much the wind carries it"), new Arg("every", "number", "seconds between shots"), new Arg("colour", "string", "#rrggbb"),
            new Arg("light", "boolean", "flashes light"), new Arg("smoke", "boolean", "makes smoke"),
            new Arg("density", "number", "how thick the smoke is, " + SmokeDensity.Range + "; dense hangs and trails downwind, at most as far as real powder smoke on the map's scale"),
            new Arg("volley", "string", "together or rolling"), new Arg("layers", Args.Objects, "the effect's own layers, replacing the list (the kind becomes layers)")),
        a => change(a, "set the effect", (s, d) => Task.FromResult(Set(s, d, a))));

    static readonly string StartList = string.Join(", ", EffectStarts.All.Select(s => s.Id));

    static JsonNode? Started(JsonNode? given, Size2 size, ref string? problem)
    {
        if (given is not JsonObject layer) return given?.DeepClone();
        var asked = (JsonObject)layer.DeepClone();
        if (asked["flight"] is JsonObject flight && flight["layers"] is JsonArray carried)
        {
            var inside = new JsonArray();
            foreach (var c in carried) inside.Add(Started(c, size, ref problem));
            flight["layers"] = inside;
        }
        if (asked["start"] is not { } named) return asked;
        asked.Remove("start");
        if (named.GetValueKind() != JsonValueKind.String || EffectStarts.Find(named.GetValue<string>()) is not { } start)
        {
            problem ??= "start is one of " + StartList + ".";
            return asked;
        }
        var whole = JsonNode.Parse(KTable.Core.Json.Serialize(new EffectDef { Kind = EffectDef.LayersKind, Layers = new() { EffectStarts.Made(start, size) } }))!;
        var made = (JsonObject)whole["layers"]![0]!.DeepClone();
        Over(made, asked);
        return made;
    }

    static void Over(JsonObject onto, JsonObject given)
    {
        foreach (var (name, value) in given.ToList())
            if (value is JsonObject inner && onto[name] is JsonObject held) Over(held, inner);
            else onto[name] = value?.DeepClone();
    }

    static List<EffectLayerDef>? Layers(JsonElement a, Size2 size, out string? problem)
    {
        problem = null;
        if (!a.TryGetProperty("layers", out var given) || given.ValueKind != JsonValueKind.Array) return null;
        if (NullAt(given, "layers") is { } where)
        {
            problem = where + " is null: leave a field out to keep its usual value.";
            return null;
        }
        try
        {
            string? unknown = null;
            var asked = new JsonArray();
            foreach (var l in JsonNode.Parse(given.GetRawText())!.AsArray()) asked.Add(Started(l, size, ref unknown));
            if (unknown != null)
            {
                problem = unknown;
                return null;
            }
            var read = KTable.Core.Json.Deserialize<EffectDef>("{\"layers\":" + asked.ToJsonString() + "}");
            var layers = read.Layers ?? new();
            problem = read.Unread is { } name ? LayeredEffect.Unread(name) : LayeredEffect.Problem(layers);
            return layers;
        }
        catch (JsonException e)
        {
            problem = "layers: " + e.Message;
            return null;
        }
    }

    static string? NullAt(JsonElement e, string at) => e.ValueKind switch
    {
        JsonValueKind.Null => at,
        JsonValueKind.Object => e.EnumerateObject().Select(p => NullAt(p.Value, at + "." + p.Name)).FirstOrDefault(found => found != null),
        JsonValueKind.Array => e.EnumerateArray().Select((item, n) => NullAt(item, $"{at}[{n}]")).FirstOrDefault(found => found != null),
        _ => null,
    };

    static ToolResult Set(PieceStudio s, PieceDef d, JsonElement a)
    {
        var layers = Layers(a, d.Effect?.MadeAt ?? d.Size, out var problem);
        if (problem != null) return ToolResult.Fail(problem);
        var kind = layers != null ? EffectDef.LayersKind : a.Str("kind");
        if (kind != null && !EffectKinds.Kinds.Any(k => k.Id == kind)) return ToolResult.Fail("kind is one of " + KindList);
        if (d.Effect == null && kind == null) return ToolResult.Fail($"{d.Name} is not an effect: give a kind to make it one, or use studio_new_effect.");
        var colour = a.Str("colour");
        if (colour != null && colour.Length > 0 && !StudioTools.IsColour(colour)) return ToolResult.Fail("colour is #rrggbb.");
        var volley = a.Str("volley");
        StudioTools.Edit(s, d, x =>
        {
            var fx = x.Effect?.Clone() ?? new EffectDef();
            if (kind != null) fx.Kind = kind;
            if (a.Num("amount") is { } am) fx.Amount = am;
            if (a.Num("height") is { } he) fx.Height = he;
            if (a.Num("puff") is { } pu) fx.Puff = pu;
            if (a.Num("speed") is { } sp) fx.Speed = sp;
            if (a.Num("wind") is { } wi) fx.Wind = wi;
            if (a.Num("every") is { } ev) fx.Every = ev;
            if (colour != null) fx.Color = colour.Length == 0 ? null : EffectKinds.Recolour(StudioTools.Colour(colour, "#ffffffff").ToUpperInvariant(), fx.Color);
            if (a.Flag("light") is { } li) fx.Light = li;
            if (a.Flag("smoke") is { } sm) fx.Smoke = sm;
            if (a.Num("density") is { } dn) fx.Density = Math.Clamp(dn, SmokeDensity.VeryFine, SmokeDensity.VeryDense);
            if (volley != null) fx.Volley = volley.Length == 0 ? null : volley;
            if (layers != null) fx.Layers = layers;
            else if (kind == EffectDef.LayersKind) fx.Layers ??= new();
            else if (kind != null) fx.Layers = null;
            fx.MadeAt = fx.Layers == null ? null : fx.MadeAt ?? x.Size;
            x.Effect = fx;
            if (!x.Tags.Contains("effect")) x.Tags.Add("effect");
        });
        return new ToolResult(JsonSerializer.Serialize(d.Effect, StudioTools.Opts));
    }
}
