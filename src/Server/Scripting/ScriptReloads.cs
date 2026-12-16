using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Server.Scripting;

internal sealed class ScriptReloads(ScriptHost host)
{
    public void After(Command c)
    {
        var ids = c.ScriptsToReload().Distinct().ToList();
        if (ids.Remove(Command.GlobalScript)) host.ReloadGlobal(askOwn: false);
        ids.RemoveAll(id => CrowdScript.Is(id) && new CrowdScripts(host).Touch(CrowdScript.OwnerOf(id), force: true));
        var standing = new LayerNames(host.Server.State);
        bool quiet = true;
        foreach (var id in ids)
        {
            bool runs = host.PieceScripts.ContainsKey(id);
            var p = quiet && !standing.Has(Layers.Umpire, id) ? null : host.Find(id);
            if (p != null && !runs && string.IsNullOrWhiteSpace(host.CodeFor(p))) continue;
            quiet &= !runs && p == null;
            if (p == null) host.Unload(id, pieceGone: true);
            else host.LoadPiece(p);
        }
    }
}
