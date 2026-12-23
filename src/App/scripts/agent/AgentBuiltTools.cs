using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using KTable.Client;
using KTable.Client.Agent;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class AgentBuiltTools
{
    readonly AgentTableTools _tools;
    readonly AgentEndpoint _a;

    public AgentBuiltTools(AgentTableTools tools, AgentEndpoint a)
    {
        _tools = tools;
        _a = a;
    }

    const int LaidWaitTenths = 50, MostListed = 200, ShapedWaitTenths = 100;
    const double SettleSeconds = 0.2, Tenth = 0.1;

    async Task Shaped(Session s)
    {
        for (int i = 0; i < ShapedWaitTenths && s.Relief.Shaping; i++) await _a.Delay(Tenth);
    }

    async Task Settled(Session s)
    {
        await _a.Delay(SettleSeconds);
        await Shaped(s);
    }
    const double DefaultHouses = 0.5, DefaultOutworks = 0.5, DefaultPlots = 0.5, DefaultBuildings = 0.25;
    public const string NotPainted = "Roads and towns are built, not painted: build_road lays a road and build_place a settlement.";

    static string LineNames => string.Join(", ", BuiltRoads.Roads.Except([Works.Trench, Works.Wire]));

    const string CultureWords = "what it is built in: the name of a mix kept in the scenario, or a culture of any age (read_scenario lists both)";
    const string BuildersWords = "a culture of any age that raises its walls and roofs", AdornersWords = "a culture of any age that gives its towers, domes and gateways";
    const string QuarterWords = "a culture of any age that builds and adorns one quarter of it, or none";
    const string ShareWords = "how much of the place the quarter takes, 0.1 to 0.5 (0.25 if left out)";

    static Arg[] Cultured => [new Arg("culture", "string", CultureWords), new Arg("builders", "string", BuildersWords), new Arg("adorners", "string", AdornersWords),
        new Arg("quarter", "string", QuarterWords), new Arg("quarter_share", "number", ShareWords)];

    public IEnumerable<AgentTool> Tools()
    {
        yield return new AgentTool("build_place",
            "Lays a settlement or a fort, as the Build tool's Town and Fortifications do, or stands one catalogue thing, as Building does. " +
            "A settlement fits the ground inside its reach: it keeps off water, woods and steep slopes, runs out along the roads, bridges a river once and takes the road crossing it as its main street; " +
            "streets and lanes drawn inside its reach (build_road) are its only main streets (draw them first, or lay it again with remove_built again), and blocks drawn in it (build_block) are lined with houses. " +
            "A building inside a settlement joins it and stays when it is laid again; elsewhere it stands alone. " +
            "The fort is the culture's own and the fieldwork the age's. Nothing stands on water, marsh or a steep slope.",
            Args.Schema([new Arg("kind", "string", PlaceKindWords, true), new Arg("x", "number", "its middle, map units", true), new Arg("z", "number", "its middle, map units", true),
                new Arg("radius", "number", "settlement or fort: its reach in map units; a settlement past 1500 m is laid as one of 1500 m scaled up"), new Arg("points", Args.Points, "settlement: its outline [[x, z], …] for radius"), new Arg("houses", "number", "settlement: 0–1, scattered to packed (0.5 if left out)"),
                new Arg("spread", "number", "settlement: 0–1, a close huddle to straggling along its roads (0.5 if left out)"),
                new Arg("order", "number", "settlement: 0–1, winding as it grew to straight and laid out (0.5 if left out)"),
                new Arg("ravaged", "number", "settlement: 0–1, the share of its homes damaged as the age did it (0 if left out)"),
                new Arg("walls", "number", WallsWords + " (0 if left out)"), .. Cultured,
                new Arg("plan", "string", "settlement: one the culture offers of " + string.Join(", ", Plans.All) + " (the culture's own if left out)"),
                new Arg("bastions", "number", "star fort: 4–8 (5 if left out)"), new Arg("outworks", "number", "star fort or redoubt: 0–1, none, a glacis, ravelins (0.5 if left out)"),
                new Arg("castle_plan", "string", CastlePlanWords),
                new Arg("class", "string", "building: its catalogue name, such as house, church, well, quay or amphitheatre (house if left out), of any age"),
                new Arg("length", "number", "building: its length along its front, map units (its usual length if left out)"),
                new Arg("heading", "number", "fort or building: compass degrees it faces; settlement: the line of its main street where no road decides it"),
                new Arg("seed", "number", "the same seed on the same ground lays the same place (random if left out)"),
                new Arg("name", "string", "settlement or fort: the name lettered beside it (none if left out)")]),
            BuildPlace);
        yield return new AgentTool("build_road",
            "Lays a road through waypoints, as the Build tool's Road does: " + LineNames + ", of any age (trench and wire are build_wall's). " +
            "It can find its way over the relief and bridges water it crosses. A street or lane drawn in a settlement is one of its main streets when it is laid again.",
            Args.Schema(new Arg("points", Args.Points, "[[x, z], …] waypoints in map units", true), new Arg("class", "string", LineNames + " (road if left out)"),
                new Arg("finds_way", "boolean", "over the relief between waypoints (true if left out)"),
                new Arg("surface", "string", string.Join(", ", Looks.Surfaces))),
            BuildRoad);
        yield return new AgentTool("build_wall",
            "Draws a wall through points, as Build's Fortifications does. A stone wall stands in straight legs with towers; roads crossing it get gates and houses under it make way. " +
            "Closed round a settlement, a wall or palisade becomes its wall; from a town's wall and back, it takes in the ground between.",
            Args.Schema(new Arg("points", Args.Points, "[[x, z], …] corners, map units", true), new Arg("class", "string", WallClassWords + " (wall)"), new Arg("closed", "boolean", "last point joins the first"),
                new Arg("towers", "string", "none, few or many (many)"), new Arg("ditch", "boolean", "a ditch outside (true)")),
            BuildWall);
        yield return new AgentTool("build_block",
            "Draws a block of a settlement, as Change, Block does: the settlement is laid again with houses lining the block and its own streets and houses kept out. " +
            "edit_built remove_part takes it out.",
            Args.Schema(new Arg("points", Args.Points, "[[x, z], …] the block's corners in map units, three or more", true)), BuildBlock);
        yield return new AgentTool("build_details",
            "Settles the country along a stroke, as the Build tool's Country does: plot boundaries and farmsteads within the radius, each farm joined to the nearest road by a track.",
            Args.Schema([new Arg("points", Args.Points, "[[x, z], …] the stroke in map units", true), new Arg("radius", "number", "the brush's radius, map units", true),
                new Arg("plots", "number", "0–1, big open fields to small bounded plots (0.5 if left out)"), new Arg("buildings", "number", "0–1, none, lone farms, hamlets (0.25 if left out)"),
                new Arg("shares", "boolean", "fields as strips of one width running out from the stroke as far as water, wood or a place"), .. Cultured,
                new Arg("seed", "number", "random if left out")]),
            BuildDetails);
        yield return new AgentTool("list_built", "What is built on the map: each thing's id, kind, sheet, middle in map units, culture, plan or fort, settings and the count of its parts by class. " +
            "With id, that one thing in full: every part by its number with its class, place and whether it is kept, and the corners of its wall.",
            Args.Schema(new Arg("id", "string", "one built thing, in full"), new Arg("offset", "number", "skip this many things, or parts with id (0 if left out)")), x => Task.FromResult(ListBuilt(x)));
        yield return new AgentTool("remove_built", "Removes a built thing by its id (list_built), or lays it afresh another way with again.",
            Args.Schema(new Arg("id", "string", "the built thing's id", true), new Arg("again", "boolean", "lay it afresh instead of removing it; parts moved by hand stay")), RemoveBuilt);
        yield return new AgentTool("shape_built", "Lays a built thing afresh another way, as Pick does: its culture, builders, adorners and quarter; " +
            "a settlement's houses, spread, order, walls and plan; a castle's plan; a star fort's bastions and outworks; a wall's kind, towers and ditch, a town's wall's too. " +
            "Parts moved or added by hand stay; a thing kept as it is (edit_built keep) is refused.",
            Args.Schema([new Arg("id", "string", "the built thing's id (list_built)", true), new Arg("houses", "number", "settlement: 0 scattered to 1 packed"), new Arg("spread", "number", "settlement: 0 huddled to 1 straggling"),
                new Arg("order", "number", "settlement: 0 winding to 1 laid out"), new Arg("ravaged", "number", "settlement: 0 none to 1 most homes burned, shelled or bombed as the age did it"),
                new Arg("walls", "number", WallsWords),
                new Arg("plan", "string", "settlement: one the culture offers of " + string.Join(", ", Plans.All)), .. Cultured,
                new Arg("bastions", "number", "star fort: 4–8"), new Arg("outworks", "number", "star fort: 0–1, none, a glacis, ravelins"),
                new Arg("castle_plan", "string", CastlePlanWords), new Arg("kind", "string", WallClassWords), new Arg("towers", "string", "none, few or many"),
                new Arg("ditch", "boolean", "a ditch outside"),
                new Arg("seed", "number", "another seed lays it another way")]), ShapeBuilt);
        yield return new AgentTool("culture_mix", "Keeps a mix of cultures in the scenario under a name, as the Build panel's Add mix and Keep mix do: one culture lays a place out, others build and adorn it, and one may hold a quarter. " +
            "build_place, build_details and shape_built then take the name as culture, and read_scenario lists the mixes. With from, the mix is the one a built thing has; with remove, the name is taken off the list and places laid in it stay.",
            Args.Schema([new Arg("name", "string", "the mix's name on the Culture list", true), new Arg("from", "string", "a built thing's id (list_built) whose mix is kept"), .. Cultured.Skip(1),
                new Arg("lays", "string", "a culture of any age that lays the place out"), new Arg("new_name", "string", "another name for a mix already kept"),
                new Arg("remove", "boolean", "take the mix off the list")]), CultureMix);
        yield return new AgentTool("edit_built",
            "Changes a built thing by hand, as Pick does (list_built with id numbers the parts and gives the wall's corners): " +
            "move puts the thing's middle, or a part, at x, z; turn turns it; size resizes a part; stretch gives a building part its length and width; look sets a building part's storeys, roof and cover, or a tower's storeys and its shape as roof; keep holds a part, or the whole thing, as it is when the place is laid again and free lets it go; " +
            "remove_part takes a part out; fill and thin add or take houses along a stroke; lamps_out and lamps_lit put out or light lamps along one; " +
            "wall_corner moves a wall's corner (a bastion's tip) to x, z; corner_add adds one at x, z after corner; corner_remove takes corner out; " +
            "gate opens or closes a gate in the wall at x, z, tower a tower; name letters a settlement's or fort's name; " +
            "place sets what a place is (host and lead umpires): a building part's culture and wealth, a settlement's lives_on, state, held_by and coat. One undoable change.",
            Args.Schema(new Arg("id", "string", "the built thing's id (list_built)", true), new Arg("action", "string", string.Join(", ", Edits), true),
                new Arg("part", "number", "a part's number; left out, the whole thing"), new Arg("x", "number", "map units"), new Arg("z", "number", "map units"),
                new Arg("degrees", "number", "turn: degrees clockwise"), new Arg("by", "number", $"size: times its size, {LeastSizing}–{MostSizing}"),
                new Arg("length", "number", "stretch: its length along its front, map units"), new Arg("width", "number", "stretch: its depth, map units"),
                new Arg("storeys", "number", $"look: 1–{Looks.MostStoreys}"), new Arg("roof", "string", string.Join(", ", Looks.Roofs) + "; a tower: " + string.Join(", ", Looks.TowerShapes)),
                new Arg("cover", "string", "as tile, thatch, lead, mud"),
                new Arg("points", Args.Points, "the stroke of fill, thin and the lamps: [[x, z], …]"), new Arg("radius", "number", "the stroke's radius, map units"),
                new Arg("corner", "number", "the corner's number"), new Arg("name", "string", "name: empty for none"),
                new Arg("culture", "string", "place: the part's culture, of any age"), new Arg("wealth", "string", "place: poor, middling or rich"),
                new Arg("lives_on", "number", "place: 0–1, its living from the land; lays it again"), new Arg("state", "string", "place: peace or war"),
                new Arg("held_by", "string", "place: the culture of the troops holding it"), new Arg("coat", "string", "place: their coat, #rrggbb or a colour name; usual for none")),
            EditBuilt);
    }

    static readonly string[] PlaceKinds = [.. BuildPrefs.PlaceKinds, BuiltKinds.Building];
    const string PlaceKindWords = "settlement, fort (the culture's own: camp, hillfort, fortress, castle, laager, star fort or strongpoint), redoubt (the age's fieldwork: redoubt, or battery in the Modern style; none on an ancient or medieval map) or building";
    const string WallsWords = "settlement: 0 open, 0.5 walled (Modern style: trenches and wire; Japanese: a castle inside; Rus': a kremlin inside a palisade; Mongol: a ring of carts), 1 a bastioned trace in the 18th-century styles, walled in the others";
    static readonly (string Arg, string Setting)[] SideArgs = [("builders", Manners.Builders), ("adorners", Manners.Adorners), ("quarter", Manners.Ward)];
    static readonly string[] Shapeable = [BuiltKinds.Settlement, BuiltKinds.Fort, BuiltKinds.Building, BuiltKinds.Details, BuiltKinds.Works];
    static readonly string[] TowerWords = ["none", "few", "many"];
    static readonly string WallClassWords = string.Join(", ", Works.All);
    static readonly string CastlePlanWords = "castle: one its culture builds of " + string.Join(", ", Castles.Plans);
    static readonly string[] NamedSettings = [Manners.Setting, Manners.Builders, Manners.Adorners, Manners.Ward, Manners.WardShare, Settlements.Plan, Forts.Form, Settlements.Farming, PlaceZones.War,
        PlaceZones.HeldBy, PlaceZones.Coat];
    const string NoQuarter = "none";

    static string CultureIds => string.Join(", ", Manners.ByAge.Select(Manners.Id));

    static bool Known(string? asked, int epoch, out int manner)
    {
        var id = asked?.Trim().ToLowerInvariant() ?? "";
        manner = Manners.All.Any(m => m.Id == id) ? Manners.For(epoch, Manners.Of(id)) : -1;
        return manner >= 0;
    }

    static IEnumerable<NamedMix> Mixes(Session s) => s.View.Cultures ?? [];

    static NamedMix? MixNamed(Session s, string? name) => Mixes(s).FirstOrDefault(kept => string.Equals(kept.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    static string? Culture(Session s, JsonElement a, out int lays, out Manners.Mix? mix)
    {
        lays = -1;
        mix = null;
        if (a.Str("culture") is not { Length: > 0 } asked) return null;
        if (MixNamed(s, asked) is { } kept)
        {
            mix = Manners.Parse(kept.Code);
            lays = mix.Value.Lays;
            return null;
        }
        if (Known(asked, BuildTool.Epoch(s), out lays)) return null;
        var mixes = string.Join(", ", Mixes(s).Select(m => m.Name));
        return $"culture is one of {CultureIds}{(mixes.Length > 0 ? ", or a mix kept in the scenario: " + mixes : "")}.";
    }

    static void Mixed(Manners.Mix mix, BuiltThing thing)
    {
        thing.Settings[Manners.Setting] = mix.Lays;
        thing.Settings[Manners.Builders] = mix.Builds;
        thing.Settings[Manners.Adorners] = mix.Adorns;
        thing.Settings[Manners.Ward] = mix.Ward;
        if (mix.Ward >= 0) thing.Settings[Manners.WardShare] = mix.Share;
    }

    static string? Sided(Session s, JsonElement a, Manners.Mix? mix, BuiltThing thing)
    {
        if (mix is { } kept) kept.Onto(thing);
        foreach (var (arg, setting) in SideArgs)
        {
            if (a.Str(arg)?.Trim().ToLowerInvariant() is not { Length: > 0 } asked) continue;
            if (setting == Manners.Ward && asked == NoQuarter) thing.Settings[setting] = -1;
            else if (Known(asked, BuildTool.Epoch(s), out int side)) thing.Settings[setting] = side;
            else return $"{arg} is one of {CultureIds}{(setting == Manners.Ward ? ", or none" : "")}.";
        }
        if (a.Num("quarter_share") is { } share) thing.Settings[Manners.WardShare] = Math.Clamp(share, Manners.LeastWard, Manners.MostWard);
        return null;
    }

    static double Walled(Session s, double walls) =>
        !Defences.Bastioned(BuildTool.Epoch(s)) && walls >= Settlements.BastionedFrom ? (Settlements.WalledFrom + Settlements.BastionedFrom) / 2 : Math.Clamp(walls, 0, 1);

    static bool Modern(Session s) => BuildTool.Epoch(s) == Manners.Modern;

    static string? Unfit(Session s, string cls, bool blocksOnly)
    {
        var fitting = Catalogue.Every(blocksOnly).SelectMany(section => section.Entries).Select(e => e.Id).ToList();
        return fitting.Contains(cls) ? null : "one of: " + string.Join(", ", fitting) + ".";
    }

    async Task<ToolResult> CultureMix(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, _)) return why!;
        if (!AgentTableTools.CanChange(s, out why)) return why!;
        if (PlaceNames.Tidy(a.Str("name")) is not { Length: > 0 } name) return ToolResult.Fail("name is needed.");
        var list = (s.View.Cultures ?? []).Select(mix => mix.Clone()).ToList();
        var known = list.FirstOrDefault(mix => string.Equals(mix.Name, name, StringComparison.OrdinalIgnoreCase));
        string did;
        if (a.Flag("remove") == true)
        {
            if (known == null) return ToolResult.Fail($"No mix {name} is kept (read_scenario lists them).");
            list.Remove(known);
            did = "took a mix off the Culture list";
        }
        else if (PlaceNames.Tidy(a.Str("new_name")) is { Length: > 0 } renamed)
        {
            if (known == null) return ToolResult.Fail($"No mix {name} is kept (read_scenario lists them).");
            if (list.Any(mix => mix != known && string.Equals(mix.Name, renamed, StringComparison.OrdinalIgnoreCase))) return ToolResult.Fail($"A mix is already named {renamed}.");
            known.Name = renamed;
            did = "renamed a mix";
        }
        else
        {
            if (Kept(s, a, known, out var mix) is { } refused) return ToolResult.Fail(refused);
            if (mix.Pure) return ToolResult.Fail("A mix needs a second culture: builders, adorners or a quarter other than the one that lays it.");
            list.RemoveAll(other => other == known);
            if (list.Count >= NamedMix.Most) return ToolResult.Fail($"The scenario keeps {NamedMix.Most} mixes at most.");
            list.Add(new NamedMix { Name = name, Code = mix.Code });
            did = "kept a mix of cultures";
        }
        s.Do(new SetCultures { Cultures = list });
        await _a.Delay(0.2);
        _a.Log(did);
        var kept = (s.View.Cultures ?? []).Select(mix => (JsonNode?)new JsonObject { ["name"] = mix.Name, ["mix"] = Manners.Parse(mix.Code).Name });
        return new ToolResult(new JsonArray(kept.ToArray()).ToJsonString(AgentTableTools.Opts));
    }

    static string? Kept(Session s, JsonElement a, NamedMix? known, out Manners.Mix mix)
    {
        int epoch = BuildTool.Epoch(s);
        var draft = new BuiltThing { Kind = BuiltKinds.Settlement };
        mix = default;
        if (a.Str("from") is { Length: > 0 } from)
        {
            if (s.View.Built.FirstOrDefault(b => b.Id == from) is not { } thing || Array.IndexOf(Shapeable, thing.Kind) < 0) return "No such settlement, fort, building or stretch of country (list_built).";
            Mixed(Manners.MixOf(thing), draft);
        }
        else if (known != null) Mixed(Manners.Parse(known.Code), draft);
        else draft.Settings[Manners.Setting] = Manners.For(epoch, -1);
        if (a.Str("lays") is { Length: > 0 } lays)
        {
            if (!Known(lays, epoch, out int laid)) return $"lays is one of {CultureIds}.";
            draft.Settings[Manners.Setting] = laid;
        }
        if (Sided(s, a, null, draft) is { } refused) return refused;
        mix = Manners.MixOf(draft);
        return null;
    }

    const string Move = "move", Turn = "turn", Size = "size", Stretch = "stretch", Keep = "keep", Free = "free", RemovePart = "remove_part", Fill = "fill", Thin = "thin", LampsOut = "lamps_out", LampsLit = "lamps_lit", WallCorner = "wall_corner", Gate = "gate", Name = "name", Look = "look", Place = "place";
    const string CornerAdd = "corner_add", CornerRemove = "corner_remove", Tower = "tower";
    static readonly string[] Edits = [Move, Turn, Size, Stretch, Look, Keep, Free, RemovePart, Fill, Thin, LampsOut, LampsLit, WallCorner, CornerAdd, CornerRemove, Gate, Tower, Name, Place];
    const double LeastSizing = 0.2, MostSizing = 5, GateReachM = 40;

    async Task<ToolResult> EditBuilt(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, _)) return why!;
        if (!AgentTableTools.CanChange(s, out why)) return why!;
        var id = a.Str("id") ?? "";
        if (s.View.Built.FirstOrDefault(b => b.Id == id) is not { } thing) return ToolResult.Fail("No such built thing (list_built).");
        if (s.View.Sheets.FirstOrDefault(x => x.Id == thing.Sheet) is not { } sheet) return ToolResult.Fail("Its sheet is gone.");
        var action = (a.Str("action") ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(Edits, action) < 0) return ToolResult.Fail("action is one of " + string.Join(", ", Edits) + ".");
        int part = a.Num("part") is { } number ? (int)number : -1;
        if (a.Num("part") != null && (part < 0 || part >= thing.Parts.Count)) return ToolResult.Fail($"part is 0 to {thing.Parts.Count - 1} (list_built with id).");
        Vec2? to = a.Num("x") is { } x && a.Num("z") is { } z ? new Vec2(x, z) : null;
        if (action is Move or WallCorner or CornerAdd or Gate or Tower && to == null) return ToolResult.Fail($"{action} takes x and z, in map units.");
        int corner = a.Num("corner") is >= 0 and var number2 ? (int)number2 : -1;
        bool works = thing.Kind == BuiltKinds.Works;
        const string NoCorner = "No such corner on its wall (list_built with id gives them).";
        if (action is Size or Stretch or RemovePart or Look && part < 0) return ToolResult.Fail($"{action} takes part (list_built with id).");
        var site = BuildTool.Site(s, sheet, thing.Id);
        var (changed, refused) = action switch
        {
            Move => (Moved(sheet, thing, part, to!.Value), null),
            Turn => a.Num("degrees") is { } degrees ? (part >= 0 ? BuiltThings.WithPartTurned(thing, part, degrees * Math.PI / 180) : BuiltThings.Turned(thing, degrees * Math.PI / 180), null) : (null, "turn takes degrees."),
            Size => a.Num("by") is >= LeastSizing and <= MostSizing and var by ? (BuiltThings.WithPartSized(thing, part, by), null) : (null, $"size takes by, {LeastSizing}–{MostSizing}."),
            Stretch => BuiltThings.Stretches(thing.Parts[part]) && a.Num("length") is > 0 and var length && a.Num("width") is > 0 and var width
                ? (BuiltThings.WithPartStretched(thing, part, length, width), null) : (null, "stretch takes a building part, and length and width in map units."),
            Look => Looks.Takes(thing.Parts[part])
                ? (Looks.With(thing, part, (int)(a.Num("storeys") ?? thing.Parts[part].Storeys), a.Str("roof") is { } roof ? roof.Trim().ToLowerInvariant() : thing.Parts[part].Roof,
                    a.Str("cover") is { } cover ? cover.Trim().ToLowerInvariant() : thing.Parts[part].Cover), null)
                : Looks.Towered(thing.Parts[part])
                ? (Looks.WithTower(thing, part, (int)(a.Num("storeys") ?? thing.Parts[part].Storeys), a.Str("roof") is { } shape ? shape.Trim().ToLowerInvariant() : thing.Parts[part].Roof), null)
                : (null, "look takes a building part or a tower."),
            Keep or Free => (BuiltThings.WithKept(thing, part, action == Keep), null),
            RemovePart => thing.Parts.Count > 1 ? (Traces.Without(site, thing, part), null) : (null, "It is the thing's last part: remove_built removes the thing."),
            Fill or Thin => Swept(site, sheet, thing, a, action == Fill),
            LampsOut or LampsLit => Switched(s, sheet, thing, a, action == LampsLit),
            WallCorner => (corner < 0 ? null : works ? Works.CornerMoved(site, thing, corner, On(sheet, to!.Value)) : Walls.CornerMoved(site, thing, corner, On(sheet, to!.Value)), NoCorner),
            CornerAdd => (corner < 0 ? null : works ? Works.CornerAdded(site, thing, corner, On(sheet, to!.Value)) : Walls.CornerAdded(site, thing, corner, On(sheet, to!.Value)), NoCorner),
            CornerRemove => (corner < 0 ? null : works ? Works.CornerRemoved(site, thing, corner) : Walls.CornerRemoved(site, thing, corner), NoCorner + " A wall keeps two corners, a ring three."),
            Gate => (works ? Works.Gated(site, thing, On(sheet, to!.Value), site.M(GateReachM)) : Walls.Gated(site, thing, On(sheet, to!.Value), site.M(GateReachM)), "No wall of this place runs there, or it takes no gate."),
            Tower => (works ? Works.Towered(thing, On(sheet, to!.Value), site.M(GateReachM)) : Walls.Towered(thing, On(sheet, to!.Value), site.M(GateReachM)), "No wall of this place runs there."),
            Place => AgentPlaces.Placed(s, sheet, thing, part, a),
            _ => BuiltThings.Named(thing) ? (Named(thing, a.Str("name")), null) : ((BuiltThing?)null, "Only a settlement or a fort carries a name."),
        };
        if (changed == null) return ToolResult.Fail(refused ?? "Nothing changed.");
        if (part >= 0 && action is Move or Turn or Size or Stretch) changed = Traces.Refilled(site, changed, [part]);
        s.Do(new SetBuilt { Thing = changed });
        await Settled(s);
        _a.Log($"changed a built {thing.Kind} ({action.Replace('_', ' ')})");
        return new ToolResult(BuiltRow(s, s.View.Built.First(b => b.Id == id)).ToJsonString(AgentTableTools.Opts));
    }

    static Spot On(SheetDef sheet, Vec2 world) => Spot.Of(BuiltGeometry.ToSheet(sheet, world));

    static BuiltThing Moved(SheetDef sheet, BuiltThing thing, int part, Vec2 to)
    {
        var goal = BuiltGeometry.ToSheet(sheet, to);
        var from = part >= 0 ? BuiltSite.Round(thing.Parts[part]).At.Stored : BuiltGeometry.Box(thing) is var (low, high) ? new SheetPoint((low.X + high.X) / 2, (low.Y + high.Y) / 2) : goal;
        return part >= 0 ? BuiltThings.WithPartMoved(thing, part, goal.X - from.X, goal.Y - from.Y) : BuiltGeometry.Moved(thing, goal.X - from.X, goal.Y - from.Y);
    }

    static (BuiltThing?, string?) Swept(BuiltSite site, SheetDef sheet, BuiltThing place, JsonElement a, bool fills)
    {
        if (place.Kind != BuiltKinds.Settlement) return (null, "Only a settlement is filled or thinned.");
        if (AgentTableTools.Points(a) is not { Count: > 0 } pts || a.Num("radius") is not > 0 and var _) return (null, "fill and thin take points, [[x, z], …], and radius, in map units.");
        var stroke = pts.Select(p => On(sheet, p)).ToList();
        int seed = Random.Shared.Next(1, int.MaxValue);
        return (fills ? Brushed.Filled(site, place, stroke, a.Num("radius")!.Value, seed) : Brushed.Thinned(site, place, stroke, a.Num("radius")!.Value, seed), "The stroke passes over no houses of this place, or no room for more.");
    }

    static (BuiltThing?, string?) Switched(Session s, SheetDef sheet, BuiltThing thing, JsonElement a, bool on)
    {
        if (AgentTableTools.Points(a) is not { Count: > 0 } pts || a.Num("radius") is not > 0 and var _) return (null, "lamps_out and lamps_lit take points, [[x, z], …], and radius, in map units.");
        if (s.View.BuiltPerMetre is not { } perMetre || perMetre <= 0) return (null, GroundKinds.NeedsScale + ".");
        var stroke = pts.Select(p => On(sheet, p)).ToList();
        return (Lamps.Switched(thing, BuildTool.Epoch(s), perMetre, stroke, a.Num("radius")!.Value, on), on ? "No dark lamp of this thing lies under the stroke." : "No lit lamp of this thing lies under the stroke.");
    }

    static BuiltThing Named(BuiltThing thing, string? name)
    {
        var named = thing.Clone();
        named.Name = PlaceNames.Tidy(name);
        return named;
    }

    async Task<ToolResult> ShapeBuilt(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, _)) return why!;
        if (!AgentTableTools.CanChange(s, out why)) return why!;
        var id = a.Str("id") ?? "";
        if (s.View.Built.FirstOrDefault(b => b.Id == id) is not { } place || Array.IndexOf(Shapeable, place.Kind) < 0) return ToolResult.Fail("No such settlement, fort, building or stretch of country (list_built).");
        if (s.View.Sheets.FirstOrDefault(x => x.Id == place.Sheet) is not { } sheet) return ToolResult.Fail("Its sheet is gone.");
        if (BuiltThings.Fixed(place)) return ToolResult.Fail("It is kept as it is: edit_built with free lets it be laid afresh.");
        var shaped = place.Clone();
        if (Culture(s, a, out int lays, out var mix) is { } refused) return ToolResult.Fail(refused);
        if (mix is { } kept) Mixed(kept, shaped);
        else if (lays >= 0) shaped.Settings[Manners.Setting] = lays;
        if (Sided(s, a, null, shaped) is { } sideRefused) return ToolResult.Fail(sideRefused);
        if (place.Kind == BuiltKinds.Works || a.Str("kind") != null || a.Str("towers") != null || a.Flag("ditch") != null) return await Rewalled(s, sheet, place, a);
        bool town = place.Kind == BuiltKinds.Settlement, star = place.Kind == BuiltKinds.Fort && Defences.Named(place).Starred;
        if (!town && (a.Num("houses") != null || a.Num("spread") != null || a.Num("order") != null || a.Num("ravaged") != null || a.Num("walls") != null || a.Str("plan") is { Length: > 0 }))
            return ToolResult.Fail("houses, spread, order, ravaged, walls and plan are a settlement's.");
        if (!star && (a.Num("bastions") != null || a.Num("outworks") != null)) return ToolResult.Fail("bastions and outworks are a star fort's.");
        if (a.Num("houses") is { } houses) shaped.Settings[Settlements.Houses] = Math.Clamp(houses, 0, 1);
        if (a.Num("spread") is { } spread) shaped.Settings[Settlements.Spread] = Math.Clamp(spread, 0, 1);
        if (a.Num("order") is { } order) shaped.Settings[Settlements.Order] = Math.Clamp(order, 0, 1);
        if (a.Num("ravaged") is { } ravaged) shaped.Settings[Settlements.Ravaged] = Math.Clamp(ravaged, 0, 1);
        if (a.Num("walls") is { } walls) shaped.Settings[Settlements.Walls] = Walled(s, walls);
        if (a.Str("plan")?.Trim().ToLowerInvariant() is { Length: > 0 } plan)
        {
            var offered = Plans.Offered(Manners.Of(shaped));
            if (!offered.Contains(plan)) return ToolResult.Fail("plan is one its culture offers: " + string.Join(", ", offered) + ".");
            shaped.Settings[Settlements.Plan] = Plans.Value(plan);
        }
        if (a.Num("bastions") is { } bastions)
        {
            if (bastions is < Forts.FewestBastions or > Forts.MostBastions) return ToolResult.Fail($"bastions is {Forts.FewestBastions}–{Forts.MostBastions}.");
            shaped.Settings[Forts.Bastions] = (int)bastions;
        }
        if (a.Num("outworks") is { } outworks) shaped.Settings[Forts.Outworks] = Math.Clamp(outworks, 0, 1);
        if (a.Str("castle_plan")?.Trim().ToLowerInvariant() is { Length: > 0 } castle)
        {
            if (place.Kind != BuiltKinds.Fort || !Defences.Castled(Manners.Of(shaped), Defences.KindOf(place)) || !Castles.PlansOf(Manners.Of(shaped)).Contains(castle))
                return ToolResult.Fail("castle_plan is a castle's, one its culture builds: " + string.Join(", ", Castles.PlansOf(Manners.Of(shaped))) + ".");
            shaped.Settings[Castles.Asked] = Castles.Plans.ToList().IndexOf(castle);
        }
        s.Do(new SetBuilt { Thing = BuiltThings.Remade(BuildTool.Site(s, sheet, place.Id), shaped, a.Num("seed") is { } seed ? (int)Math.Clamp(seed, 1, int.MaxValue) : place.Seed) });
        await Settled(s);
        _a.Log("shaped a built " + place.Kind);
        return new ToolResult(BuiltRow(s, s.View.Built.First(b => b.Id == id)).ToJsonString(AgentTableTools.Opts));
    }

    bool BuildSheet(Session s, Hud hud, Vec2 at, out SheetDef sheet, out ToolResult? why)
    {
        sheet = null!;
        if (!AgentTableTools.CanChange(s, out why)) return false;
        if (!ReliefTool.Scaled(s)) { why = ToolResult.Fail(AgentTableTools.NeedsScaleWords); return false; }
        if (ReliefTool.Target(s, hud.T.Sheets, at) is not { } target) { why = ToolResult.Fail("No map sheet under that point (view_map)."); return false; }
        if (!BuiltGeometry.Fits(target)) { why = ToolResult.Fail(BuiltGeometry.TooWideToBuild); return false; }
        sheet = target;
        return true;
    }

    async Task<ToolResult> Laid(Session s, BuiltThing thing, string what, string? name = null)
    {
        if (thing.Parts.Count == 0) return ToolResult.Fail($"Nothing could be laid there: the ground under the {what} is water, marsh, too steep, or off the sheet.");
        int before = s.View.Built.Count;
        if (BuiltThings.Named(thing)) thing.Name = name;
        s.Do(BuildCommands.Laying(s, thing));
        for (int i = 0; i < LaidWaitTenths && s.View.Built.Count == before; i++) await _a.Delay(0.1);
        if (s.View.Built.Count == before) return ToolResult.Fail($"The {what} was not laid (read_log).");
        await Shaped(s);
        _a.Log($"laid a {what}");
        return new ToolResult(BuiltRow(s, s.View.Built[^1]).ToJsonString(AgentTableTools.Opts));
    }

    static int SeedOf(JsonElement a) => a.Num("seed") is { } seed ? (int)Math.Clamp(seed, 1, int.MaxValue) : Random.Shared.Next(1, int.MaxValue);

    async Task<ToolResult> BuildPlace(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, hud)) return why!;
        var kind = (a.Str("kind") ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(PlaceKinds, kind) < 0) return ToolResult.Fail("kind is settlement, fort, redoubt or building.");
        if (a.Num("x") is not { } x || a.Num("z") is not { } z) return ToolResult.Fail("x and z are needed, in map units.");
        if (!BuildSheet(s, hud, new Vec2(x, z), out var sheet, out why)) return why!;
        if (Culture(s, a, out int lays, out var mix) is { } refused) return ToolResult.Fail(refused);
        var site = BuildTool.Site(s, sheet, null, lays);
        var at = Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(x, z)));
        double heading = (a.Num("heading") ?? 0) * Math.PI / 180;
        var facing = Spot.Of(BuiltGeometry.ToSheet(sheet, new Vec2(x + Math.Sin(heading), z - Math.Cos(heading)))) - at;
        if (kind == BuiltKinds.Building)
        {
            var cls = (a.Str("class") ?? "house").Trim().ToLowerInvariant();
            if (Unfit(s, cls, false) is { } unfit) return ToolResult.Fail("class is " + unfit);
            var parts = BuildTool.Heathen(new BuiltThing { Parts = Traces.Thing(site, cls, at, facing.Left, a.Num("length") is > 0 and var length ? length : 0) }, BuildTool.Ancient(s)).Parts;
            if (parts is [var gate] && BuiltSite.Decked(s.View.Built, sheet.Id, gate, s.View.BuiltPerMetre ?? 0) is { } decked)
                return await Joined(s, BuiltThings.WithPart(decked.Thing, decked.Gate), "stood a " + cls + " on the bridge");
            if (Traces.Holder(s.View.Built, sheet.Id, at) is { } holder) return await Joined(s, Traces.Stood(holder, parts), "stood a " + cls);
            var building = Traces.Alone(site, sheet.Id, parts);
            return Sided(s, a, mix, building) is { } sideRefused ? ToolResult.Fail(sideRefused) : await Laid(s, building, cls);
        }
        if (a.Num("radius") is not > 0 and var _) return ToolResult.Fail("radius is needed, in map units.");
        double radius = a.Num("radius")!.Value;
        if (kind is BuiltKinds.Fort or BuildPrefs.Redoubt)
        {
            var work = kind == BuildPrefs.Redoubt ? Defences.Fieldwork(site.Manner) : Defences.Fort(site.Manner);
            if (work == null) return ToolResult.Fail("the map's age has no fieldwork: build a fort.");
            int bastions = (int)(a.Num("bastions") ?? Forts.FewestBastions + 1);
            if (work.Starred && bastions is < Forts.FewestBastions or > Forts.MostBastions) return ToolResult.Fail($"bastions is {Forts.FewestBastions}–{Forts.MostBastions}.");
            int castlePlan = -1;
            if (a.Str("castle_plan")?.Trim().ToLowerInvariant() is { Length: > 0 } castle)
            {
                if (!Defences.Castled(site.Manner, work.Id) || !Castles.PlansOf(site.Manner).Contains(castle))
                    return ToolResult.Fail("castle_plan is a castle's, one its culture builds: " + string.Join(", ", Castles.PlansOf(site.Manner)) + ".");
                castlePlan = Castles.Plans.ToList().IndexOf(castle);
            }
            var fort = Defences.Lay(site, sheet.Id, work.Id, at, radius, SeedOf(a), bastions, Math.Clamp(a.Num("outworks") ?? DefaultOutworks, 0, 1), Math.Atan2(facing.Y, facing.X), plan: castlePlan);
            return Sided(s, a, mix, fort) is { } sideRefused ? ToolResult.Fail(sideRefused) : await Laid(s, fort, work.Id, a.Str("name"));
        }
        double houses = Math.Clamp(a.Num("houses") ?? DefaultHouses, 0, 1), walls = Walled(s, a.Num("walls") ?? 0);
        var offered = Plans.Offered(site.Manner);
        var plan = (a.Str("plan") ?? Plans.Own(site.Manner, radius / site.UnitsPerMetre)).Trim().ToLowerInvariant();
        if (!offered.Contains(plan)) return ToolResult.Fail("plan is one the culture offers: " + string.Join(", ", offered) + ".");
        var shape = new Settlements.Shape(a.Num("spread") ?? Settlements.UsualSpread, a.Num("order") ?? Settlements.UsualOrder, a.Num("heading") == null ? null : Math.Atan2(facing.Y, facing.X),
            a.Num("ravaged") ?? 0);
        var ring = AgentTableTools.Points(a) is { Count: >= 3 } pts ? pts.Select(p => Spot.Of(BuiltGeometry.ToSheet(sheet, p))).ToList() : null;
        int seed = SeedOf(a);
        bool ancient = BuildTool.Ancient(s);
        var place = await Task.Run(() => ring == null ? Settlements.Lay(site, sheet.Id, at, radius, seed, houses, walls, Plans.Value(plan), ancient, null, shape)
            : Settlements.Lay(site, sheet.Id, ring, seed, houses, walls, Plans.Value(plan), ancient, shape));
        return Sided(s, a, mix, place) is { } placeRefused ? ToolResult.Fail(placeRefused) : await Laid(s, place, "settlement", a.Str("name"));
    }

    async Task<ToolResult> BuildRoad(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, hud)) return why!;
        if (AgentTableTools.Points(a) is not { Count: > 0 } pts) return ToolResult.Fail("points is needed: [[x, z], …], at most " + AgentTableTools.MostPoints + ".");
        var cls = (a.Str("class") ?? "road").Trim().ToLowerInvariant();
        var routes = Defences.Routes;
        if (!routes.Contains(cls)) return ToolResult.Fail("class is one of: " + string.Join(", ", routes) + ".");
        bool findsWay = a.Flag("finds_way") != false;
        if (pts.Count < 2) return ToolResult.Fail("A road takes two or more waypoints.");
        if (!BuildSheet(s, hud, pts[0], out var sheet, out why)) return why!;
        var through = pts.Select(p => Spot.Of(BuiltGeometry.ToSheet(sheet, p))).ToList();
        var line = BuiltRoads.Lay(BuildTool.Site(s, sheet), sheet.Id, through, cls, findsWay, Looks.Surface(a.Str("surface")?.Trim().ToLowerInvariant()));
        return await Laid(s, BuildTool.Heathen(line, BuildTool.Ancient(s)), cls);
    }

    async Task<ToolResult> BuildWall(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, hud)) return why!;
        if (AgentTableTools.Points(a) is not { Count: >= 2 } pts) return ToolResult.Fail("points is needed: [[x, z], …], two or more, at most " + AgentTableTools.MostPoints + ".");
        var cls = (a.Str("class") ?? Works.Wall).Trim().ToLowerInvariant();
        var offered = Works.Of(BuildTool.Epoch(s)).Concat(Works.Fields).ToList();
        if (!offered.Contains(cls)) return ToolResult.Fail("class is one the map's age has: " + string.Join(", ", offered) + ".");
        int towers = a.Str("towers") is { } named ? Array.IndexOf(TowerWords, named.Trim().ToLowerInvariant()) : Works.ManyTowers;
        if (towers < 0) return ToolResult.Fail("towers is none, few or many.");
        if (!BuildSheet(s, hud, pts[0], out var sheet, out why)) return why!;
        bool closed = a.Flag("closed") == true && pts.Count >= 3;
        var course = pts.Select(p => On(sheet, p)).ToList();
        if (closed) course.Add(course[0]);
        var site = BuildTool.Site(s, sheet);
        double reach = site.M(JoinReachM);
        if (BuildTool.WallCommand(s, sheet, BuildTool.Snapped(s, sheet, course, closed, reach), closed, cls, towers, a.Flag("ditch") != false, site.Manner, reach) is not { } done)
            return ToolResult.Fail("Nothing could be laid there: the ground under the wall is water, marsh or off the sheet.");
        int before = s.View.Built.Count;
        var changed = done is SetBuilt { Thing: { } town } ? town.Id : null;
        s.Do(done);
        for (int i = 0; i < LaidWaitTenths && changed == null && s.View.Built.Count == before; i++) await _a.Delay(0.1);
        await Settled(s);
        _a.Log("drew a " + Works.Named(cls).ToLowerInvariant());
        var row = changed != null ? s.View.Built.First(b => b.Id == changed)
            : done is Batch { Items: [SetBuilt { Thing: { } grown }, ..] } ? s.View.Built.First(b => b.Id == grown.Id) : s.View.Built[^1];
        return new ToolResult(BuiltRow(s, row).ToJsonString(AgentTableTools.Opts));
    }

    const double JoinReachM = 12;

    async Task<ToolResult> Rewalled(Session s, SheetDef sheet, BuiltThing place, JsonElement a)
    {
        bool works = place.Kind == BuiltKinds.Works;
        if (!works && Walls.Of(place) == null) return ToolResult.Fail("kind, towers and ditch are a wall's, or a walled settlement's wall.");
        var kinds = works ? (Works.Fields.Contains(Works.ClassOf(place)) ? Works.Fields : Works.Of(BuildTool.Epoch(s))) : [Works.Wall, Works.Palisade];
        var cls = a.Str("kind")?.Trim().ToLowerInvariant();
        if (cls != null && !kinds.Contains(cls)) return ToolResult.Fail("kind is one of " + string.Join(", ", kinds) + ".");
        int? towers = a.Str("towers") is { } named ? Array.IndexOf(TowerWords, named.Trim().ToLowerInvariant()) : null;
        if (towers < 0) return ToolResult.Fail("towers is none, few or many.");
        var site = BuildTool.Site(s, sheet, place.Id);
        var changed = works ? Works.Reworked(site, place, cls, towers, a.Flag("ditch"))
            : Walls.Of(place) is { } trace ? Walls.Optioned(site, place, cls == null ? trace.Masonry : cls == Works.Wall, towers ?? trace.Towers, a.Flag("ditch") ?? trace.Ditch) : null;
        if (changed == null) return ToolResult.Fail("Nothing changed.");
        s.Do(new SetBuilt { Thing = changed });
        await Settled(s);
        _a.Log("shaped a wall");
        return new ToolResult(BuiltRow(s, s.View.Built.First(b => b.Id == place.Id)).ToJsonString(AgentTableTools.Opts));
    }

    async Task<ToolResult> BuildBlock(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, hud)) return why!;
        if (AgentTableTools.Points(a) is not { Count: > 0 } pts) return ToolResult.Fail("points is needed: [[x, z], …], at most " + AgentTableTools.MostPoints + ".");
        if (!BuildSheet(s, hud, pts[0], out var sheet, out why)) return why!;
        var corners = pts.Select(p => Spot.Of(BuiltGeometry.ToSheet(sheet, p))).ToList();
        if (BuildTool.BlockCommand(s, sheet, corners, out var refused) is not SetBuilt { Thing: { } drawn } done) return ToolResult.Fail(refused!);
        s.Do(done);
        return await Joined(s, null, "drew a block", drawn.Id);
    }

    async Task<ToolResult> Joined(Session s, BuiltThing? changed, string did, string? id = null)
    {
        if (changed != null) s.Do(new SetBuilt { Thing = changed });
        await Settled(s);
        _a.Log(did);
        return new ToolResult(BuiltRow(s, s.View.Built.First(b => b.Id == (id ?? changed!.Id))).ToJsonString(AgentTableTools.Opts));
    }

    async Task<ToolResult> BuildDetails(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, hud)) return why!;
        if (AgentTableTools.Points(a) is not { Count: > 0 } pts) return ToolResult.Fail("points is needed: [[x, z], …], at most " + AgentTableTools.MostPoints + ".");
        if (a.Num("radius") is not > 0 and var _) return ToolResult.Fail("radius is needed, in map units.");
        if (!BuildSheet(s, hud, pts[0], out var sheet, out why)) return why!;
        double plots = Math.Clamp(a.Num("plots") ?? DefaultPlots, 0, 1), buildings = Math.Clamp(a.Num("buildings") ?? DefaultBuildings, 0, 1);
        var stroke = pts.Select(p => Spot.Of(BuiltGeometry.ToSheet(sheet, p))).ToList();
        if (Culture(s, a, out int lays, out var mix) is { } refused) return ToolResult.Fail(refused);
        var site = BuildTool.Site(s, sheet, null, lays);
        if (BuiltDetails.TooMuch(site, stroke, a.Num("radius")!.Value, plots, buildings, a.Flag("shares") == true))
            return ToolResult.Fail($"That stroke would lay more than {BuiltDetails.MostParts} parts at this map's scale: a smaller radius, a shorter stroke or lower plots and buildings.");
        var country = BuiltDetails.Lay(site, sheet.Id, stroke, a.Num("radius")!.Value, SeedOf(a), plots, buildings, a.Flag("shares") == true);
        return Sided(s, a, mix, country) is { } sideRefused ? ToolResult.Fail(sideRefused) : await Laid(s, country, "stretch of country");
    }

    static JsonObject BuiltRow(Session s, BuiltThing thing)
    {
        var row = new JsonObject { ["id"] = thing.Id, ["kind"] = thing.Kind, ["sheet"] = thing.Sheet, ["seed"] = thing.Seed };
        if (BuiltGeometry.Box(thing) is var (low, high) && s.View.Sheets.FirstOrDefault(x => x.Id == thing.Sheet) is { } sheet)
        {
            var middle = BuiltGeometry.ToWorld(sheet, new SheetPoint((low.X + high.X) / 2, (low.Y + high.Y) / 2));
            row["x"] = Math.Round(middle.X, 2);
            row["z"] = Math.Round(middle.Z, 2);
        }
        if (thing.Name != null) row["name"] = thing.Name;
        foreach (var (name, value) in thing.Settings.Where(setting => Array.IndexOf(NamedSettings, setting.Key) < 0)) row[name] = Math.Round(value, 2);
        if (Array.IndexOf(Shapeable, thing.Kind) >= 0)
        {
            var mix = Manners.MixOf(thing);
            row["culture"] = Manners.Id(mix.Lays);
            if (!mix.Pure) row["builders"] = Manners.Id(mix.Builds);
            if (!mix.Pure) row["adorners"] = Manners.Id(mix.Adorns);
            if (mix.Ward >= 0) row["quarter"] = Manners.Id(mix.Ward);
            if (mix.Ward >= 0) row["quarter_share"] = Math.Round(mix.Share, 2);
        }
        if (thing.Kind == BuiltKinds.Settlement) row["plan"] = Settlements.Form(thing);
        AgentPlaces.Held(thing, row);
        if (thing.Kind == BuiltKinds.Fort) row["fort"] = Defences.KindOf(thing);
        row["parts"] = new JsonObject(thing.Parts.GroupBy(p => p.Class).Select(g => new KeyValuePair<string, JsonNode?>(g.Key, g.Count())));
        return row;
    }

    ToolResult ListBuilt(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, _)) return why!;
        int offset = (int)Math.Max(0, a.Num("offset") ?? 0);
        if (a.Str("id") is { Length: > 0 } id) return s.View.Built.FirstOrDefault(b => b.Id == id) is { } one ? InFull(s, one, offset) : ToolResult.Fail("No such built thing (list_built).");
        var rows = new JsonArray(s.View.Built.Skip(offset).Take(MostListed).Select(b => (JsonNode?)BuiltRow(s, b)).ToArray());
        string more = s.View.Built.Count > offset + MostListed ? $"\n{s.View.Built.Count - offset - MostListed} more: pass offset {offset + MostListed}." : "";
        return new ToolResult(rows.ToJsonString(AgentTableTools.Opts) + more);
    }

    static ToolResult InFull(Session s, BuiltThing thing, int offset)
    {
        var row = BuiltRow(s, thing);
        if (s.View.Sheets.FirstOrDefault(x => x.Id == thing.Sheet) is not { } sheet) return new ToolResult(row.ToJsonString(AgentTableTools.Opts));
        JsonArray Place(Spot at) => BuiltGeometry.ToWorld(sheet, at.Stored) is var p ? new JsonArray(Math.Round(p.X, 2), Math.Round(p.Z, 2)) : new JsonArray();
        row["kept"] = BuiltThings.Fixed(thing);
        row["parts"] = new JsonArray(thing.Parts.Select((part, i) => (JsonNode?)new JsonObject { ["part"] = i, ["class"] = part.Class, ["at"] = Place(BuiltSite.Round(part).At), ["kept"] = part.Kept })
            .Skip(offset).Take(MostListed).ToArray());
        if ((thing.Kind == BuiltKinds.Works ? new Walls.Trace(Works.Corners(thing), [], false) : Walls.Handles(thing)) is { } trace)
            row["wall_corners"] = new JsonArray(trace.Corners.Select(c => (JsonNode?)Place(c)).ToArray());
        if (thing.Kind == BuiltKinds.Works)
        {
            row["wall"] = Works.ClassOf(thing);
            row["closed"] = Works.Closed(Works.Course(thing));
            row["towers"] = TowerWords[Works.TowersOf(thing)];
        }
        else if (Walls.Of(thing) is { } circuit) row["wall"] = (circuit.Masonry ? Works.Wall : Works.Palisade) + ", towers " + TowerWords[circuit.Towers] + (circuit.Ditch ? ", ditch" : "");
        string more = thing.Parts.Count > offset + MostListed ? $"\n{thing.Parts.Count - offset - MostListed} more parts: pass offset {offset + MostListed}." : "";
        return new ToolResult(row.ToJsonString(AgentTableTools.Opts) + more);
    }

    async Task<ToolResult> RemoveBuilt(JsonElement a)
    {
        if (_tools.Table(out var why) is not var (s, _)) return why!;
        if (!AgentTableTools.CanChange(s, out why)) return why!;
        var id = a.Str("id") ?? "";
        if (s.View.Built.FirstOrDefault(b => b.Id == id) is not { } thing) return ToolResult.Fail("No such built thing (list_built).");
        if (a.Flag("again") == true)
        {
            if (s.View.Sheets.FirstOrDefault(x => x.Id == thing.Sheet) is not { } sheet) return ToolResult.Fail("Its sheet is gone.");
            s.Do(new SetBuilt { Thing = BuiltThings.Remade(BuildTool.Site(s, sheet, thing.Id), thing, BuiltThings.Rerolls(thing) ? Random.Shared.Next(1, int.MaxValue) : thing.Seed) });
            await Settled(s);
            return new ToolResult(BuiltRow(s, s.View.Built.First(b => b.Id == id)).ToJsonString(AgentTableTools.Opts));
        }
        s.Do(new RemoveBuilt { Id = id });
        for (int i = 0; i < LaidWaitTenths && s.View.Built.Any(b => b.Id == id); i++) await _a.Delay(0.1);
        _a.Log("removed a built " + thing.Kind);
        return new ToolResult($"Removed the {thing.Kind} {id}.");
    }
}
