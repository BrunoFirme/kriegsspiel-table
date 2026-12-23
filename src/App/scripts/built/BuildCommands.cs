using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class BuildCommands
{
    public static Command Laying(Session s, BuiltThing laid, bool again = false)
    {
        Command lay = again ? new SetBuilt { Thing = laid } : new LayBuilt { Thing = laid };
        var sheet = s.View.Sheets.FirstOrDefault(x => x.Id == laid.Sheet);
        var batch = new Batch { Items = { lay } };
        if (laid.Kind == BuiltKinds.Settlement && sheet != null)
            foreach (var other in s.View.Built.Where(b => b.Sheet == laid.Sheet).ToList())
                if (Walls.Joined(BuildTool.Site(s, sheet, other.Id), other, laid) is { } gated) batch.Items.Add(new SetBuilt { Thing = gated });
        var stroke = laid.Kind == BuiltKinds.Details ? BuiltGeometry.Points(laid.Outline).Select(Spot.Of).ToList() : [];
        foreach (var other in s.View.Built.Where(b => b.Sheet == laid.Sheet && b.Kind == BuiltKinds.Details && b.Id != laid.Id).ToList())
            if (BuiltDetails.Cleared(other, stroke, laid.Setting(BuiltDetails.Radius, 0)) is { } cleared)
                batch.Items.Insert(0, cleared.Parts.Count == 0 ? new RemoveBuilt { Id = other.Id } : new SetBuilt { Thing = cleared });
        double perMetre = s.View.BuiltPerMetre ?? 0;
        if (laid.Kind is BuiltKinds.Settlement or BuiltKinds.Fort)
            foreach (var other in s.View.Built.Where(b => b.Sheet == laid.Sheet && b.Kind == BuiltKinds.Details).ToList())
                if (Works.Cleared(other, laid, perMetre) is { } fields) batch.Items.Add(new SetBuilt { Thing = fields });
        if (laid.Kind == BuiltKinds.Works)
        {
            foreach (var other in s.View.Built.Where(b => b.Sheet == laid.Sheet && b.Id != laid.Id).ToList())
                if (Works.Cleared(other, laid, perMetre) is { } clear) batch.Items.Add(new SetBuilt { Thing = clear });
            return batch.Items.Count == 1 ? lay : batch;
        }
        if (laid.Kind is not (BuiltKinds.Road or BuiltKinds.Water)) return batch.Items.Count == 1 ? lay : batch;
        foreach (var other in s.View.Built.Where(b => b.Sheet == laid.Sheet && b.Id != laid.Id).ToList())
        {
            var cleared = BuiltRoads.MadeWay(other, laid, perMetre);
            var fronted = sheet != null && other.Kind == BuiltKinds.Settlement ? Settlements.Fronted(BuildTool.Site(s, sheet, other.Id), cleared ?? other, laid) : null;
            var gated = sheet == null ? null
                : other.Kind == BuiltKinds.Works ? Works.Opened(BuildTool.Site(s, sheet, other.Id), other, laid)
                : Walls.Opened(BuildTool.Site(s, sheet, other.Id), fronted ?? cleared ?? other, laid) ?? Settlements.Opened(BuildTool.Site(s, sheet, other.Id), fronted ?? cleared ?? other, laid);
            if ((gated ?? fronted ?? cleared) is { } changed) batch.Items.Add(new SetBuilt { Thing = changed });
        }
        return batch.Items.Count == 1 ? lay : batch;
    }
}
