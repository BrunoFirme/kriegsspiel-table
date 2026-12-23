using System;
using System.Collections.Generic;
using System.Linq;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class BuildWalls
{
    public static Command? Command(Session s, SheetDef sheet, List<Spot> course, bool closed, string cls, int towers, bool ditch, int manner, double reach)
    {
        bool circuit = cls is Works.Wall or Works.Palisade;
        if (circuit && closed && TownRinged(s, sheet, course, cls, towers, ditch) is { } walled) return new SetBuilt { Thing = walled };
        if (circuit && !closed && Looped(s, sheet, course, towers, reach) is { } looped) return looped;
        var laid = Works.Lay(BuildTool.Site(s, sheet, null, manner), sheet.Id, course, cls, towers, ditch);
        return laid.Parts.Count == 0 ? null : BuildCommands.Laying(s, laid);
    }

    static BuiltThing? TownRinged(Session s, SheetDef sheet, List<Spot> course, string cls, int towers, bool ditch)
    {
        var ring = course.Take(course.Count - 1).ToList();
        var place = s.View.Built.Where(b => b.Sheet == sheet.Id && b.Kind == BuiltKinds.Settlement && !BuiltThings.Fixed(b) && b.Setting(Settlements.Walls, 0) < Settlements.BastionedFrom)
            .Where(b => Enclosures.Inside(ring, BuiltThings.Round(b).At)).OrderByDescending(b => BuiltThings.Round(b).Reach).FirstOrDefault();
        return place == null ? null : Walls.Ringed(BuildTool.Site(s, sheet, place.Id), place, ring, cls == Works.Wall, towers, ditch);
    }

    static Command? Looped(Session s, SheetDef sheet, List<Spot> course, int towers, double reach)
    {
        foreach (var place in s.View.Built.Where(b => b.Sheet == sheet.Id && b.Kind == BuiltKinds.Settlement && !BuiltThings.Fixed(b)).ToList())
        {
            if (Walls.Spliced(BuildTool.Site(s, sheet, place.Id), place, course, reach) is not { } spliced) continue;
            var inner = Works.Lay(BuildTool.Site(s, sheet), sheet.Id, spliced.Inner, Walls.Of(place)!.Masonry ? Works.Wall : Works.Palisade, towers, false);
            return new Batch { Items = { new SetBuilt { Thing = spliced.Place }, new LayBuilt { Thing = inner } } };
        }
        return null;
    }

    public static List<Spot> Snapped(Session s, SheetDef sheet, List<Spot> course, bool closed, double reach)
    {
        if (closed || course.Count < 2) return course;
        var walls = s.View.Built.Where(b => b.Sheet == sheet.Id).SelectMany(WallLines).Where(w => w.Count >= 2).ToList();
        Spot Snap(Spot p)
        {
            Spot best = p;
            double least = reach;
            foreach (var wall in walls)
                for (int i = 0; i + 1 < wall.Count; i++)
                {
                    var ab = wall[i + 1] - wall[i];
                    var at = wall[i] + ab * Math.Clamp((p - wall[i]).Dot(ab) / Math.Max(ab.Dot(ab), 1e-18), 0, 1);
                    if ((at - p).Length >= least) continue;
                    (best, least) = (at, (at - p).Length);
                }
            return best;
        }
        var snapped = course.ToList();
        snapped[0] = Snap(course[0]);
        snapped[^1] = Snap(course[^1]);
        return snapped;
    }

    static IEnumerable<List<Spot>> WallLines(BuiltThing thing) =>
        thing.Kind == BuiltKinds.Works ? [Works.Course(thing)] : Walls.Of(thing) is { } trace ? [trace.Corners.Append(trace.Corners[0]).ToList()] : [];
}
