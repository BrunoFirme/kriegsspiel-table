using System;
using System.Collections.Generic;
using System.Linq;
using KTable.Client;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class PieceClipboard
{
    readonly TableContext _c;
    readonly PieceLayer _pieces;
    readonly Selection _selection;
    readonly Carry _hand;
    public PieceClipboard(TableContext c, PieceLayer pieces, Selection selection, Carry hand)
    {
        _c = c;
        _pieces = pieces;
        _selection = selection;
        _hand = hand;
    }

    const double WaitForPacks = 10;

    public Action<string>? BringPack { get; set; }

    readonly HashSet<string> _selectWhenArrived = new();
    (Clipping clip, Vec2 at, List<string> packs, double waited)? _waiting;

    public int Count => Clippings.Held?.Pieces.Count ?? 0;

    public void Copy(bool cut = false) => Copy(_selection.Nodes.ToList(), cut);

    public void Copy(List<PieceNode> nodes, bool cut)
    {
        if (nodes.Count == 0) return;
        var layer = nodes[0].Layer;
        var picked = nodes.Where(n => n.Layer == layer).ToHashSet();
        bool stacked = !cut && _hand.AnyRaised(picked);
        var taken = picked.SelectMany(n => stacked ? _hand.Load(n, stacked).Prepend(n) : [n]).Distinct();
        var all = PieceCopy.WithContents(taken.Select(n => n.Piece), id => _c.S.View.Find(layer, id));
        Clippings.Hold(new Clipping
        {
            From = _c.S.View.Name,
            Center = new Vec2(nodes.Average(n => n.Piece.Pos.X), nodes.Average(n => n.Piece.Pos.Z)),
            Packs = PacksOf(all),
            Pieces = Clipped(all, layer),
        });
        _c.Say($"{(cut ? "Cut" : "Copied")} {nodes.Count} piece{(nodes.Count > 1 ? "s" : "")} — Ctrl+V pastes at the pointer, here or in another scenario");
    }

    List<string> PacksOf(List<PieceInstance> pieces)
    {
        var s = _c.S;
        var defs = Naming.WithParts(pieces.Select(p => s.Def(p.Def)).OfType<PieceDef>(), s.Def);
        var packs = defs.Select(d => PackOf(d.Id)).Concat(pieces.Select(p => PackOf(p.Def)));
        var pictures = pieces.Where(p => p.Picture is { Length: > 0 }).Select(p => PieceFiles.DecalFile(s.View, s.Store, p.Picture!, p.Def)?.Package);
        return packs.Concat(pictures).OfType<string>().Where(id => s.Store.Pack(id) != null).Distinct().ToList();
    }

    string? PackOf(string def) => _c.S.Store.PackOfDef(def)?.Id ?? _c.S.View.PackNamedBy(def);

    List<ClippedPiece> Clipped(List<PieceInstance> pieces, string layer)
    {
        var standing = _hand.Standing(pieces.Select(p => _pieces.NodeOf(layer, p.Id)).OfType<PieceNode>()).ToDictionary(h => h.Id);
        var nodes = standing.Values.Select(h => h.Node).ToHashSet();
        var several = standing.Values.Where(h => h.Parent == null).GroupBy(h => h.Whole).Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet();
        return pieces.ConvertAll(p =>
        {
            if (!standing.TryGetValue(p.Id, out var h)) return new ClippedPiece { Piece = p };
            var clipped = new ClippedPiece { Piece = p, Foot = new Vec2(h.Node.Footprint.X, h.Node.Footprint.Y), Middle = h.Node.CentreOffset(p.RotDeg) };
            if (h.Parent != null) (clipped.On, clipped.Above) = p.Y > 0 ? (h.Parent.Id, h.Lift) : (null, 0);
            else if (several.Contains(h.Whole)) (clipped.With, clipped.Above) = (h.Whole.Id, h.Lift);
            else if (p.Y > 0 && p.Y - _hand.SurfaceY(p.Pos, layer, skip: nodes) is > Footing<PieceNode>.Settle and var gap) clipped.Above = gap;
            return clipped;
        });
    }

    Dictionary<string, double> Heights(List<ClippedPiece> pieces, Func<ClippedPiece, Vec2> placed, string layer)
    {
        var there = pieces.ToDictionary(p => p.Piece.Id);
        var under = pieces.ToDictionary(p => p.Piece.Id, p => _hand.Under(placed(p) + (p.Middle ?? default), p.Piece.RotDeg, p.Foot?.X ?? 0, p.Foot?.Z ?? 0, placed(p), layer));
        var rises = pieces.Where(p => p.With != null).GroupBy(p => p.With!).ToDictionary(g => g.Key, g => g.Max(p => under[p.Piece.Id].Surface - under[p.Piece.Id].Ground - p.Above));
        var high = new Dictionary<string, double>();
        double High(ClippedPiece p)
        {
            if (high.TryGetValue(p.Piece.Id, out var done)) return done;
            var (ground, surface) = under[p.Piece.Id];
            return high[p.Piece.Id] = p.On is { } on && there.TryGetValue(on, out var carrier) ? High(carrier) + p.Above
                : p.With is { } with ? ground + Math.Max(0, rises[with] + p.Above)
                : Math.Max(ground, surface) + p.Above;
        }
        return pieces.ToDictionary(p => p.Piece.Id, p => High(p) is var y && y < under[p.Piece.Id].Ground + Footing<PieceNode>.Settle ? 0 : y);
    }

    public void Paste(Vec2 at)
    {
        _waiting = null;
        if (!_c.S.CanEdit(Layers.Umpire)) return;
        if (Clippings.Held is not { Pieces.Count: > 0 } clip) return;
        var wanted = clip.Packs.Where(p => !_c.S.View.Packs.Contains(p)).ToList();
        var coming = wanted.Where(p => _c.S.Store.Pack(p) != null).ToList();
        if (coming.Count > 0 && BringPack is { } bring)
        {
            foreach (var p in coming) bring(p);
            _waiting = (clip, at, coming, 0);
            return;
        }
        Land(clip, at);
    }

    public void Tick(double delta)
    {
        if (_waiting is not { } w) return;
        if (w.waited + delta < WaitForPacks && !w.packs.All(Arrived)) { _waiting = (w.clip, w.at, w.packs, w.waited + delta); return; }
        _waiting = null;
        Land(w.clip, w.at);
    }

    bool Arrived(string pack) => _c.S.View.Packs.Contains(pack) && _c.S.Store.Pack(pack) != null;

    string Named(IEnumerable<string> packs) =>
        string.Join(", ", packs.Select(p => _c.S.Store.Pack(p)?.Name ?? p));

    void Land(Clipping clip, Vec2 at)
    {
        var layer = Layers.Umpire;
        var away = clip.Packs.Where(p => !_c.S.View.Packs.Contains(p)).ToHashSet();
        var taken = clip.Pieces.Where(cp => _c.S.Def(cp.Piece.Def) != null && (PackOf(cp.Piece.Def) is not { } pack || !away.Contains(pack))).ToList();
        if (taken.Count == 0)
        {
            _c.Say($"Nothing pasted: {Named(away)} {(away.Count > 1 ? "are" : "is")} not in the game");
            return;
        }
        static string NewId() => "x-c" + Guid.NewGuid().ToString("N")[..10];
        var map = taken.ToDictionary(cp => cp.Piece.Id, _ => NewId());
        var cmds = new List<Command>();
        var heights = Heights(taken, cp => at + (cp.Piece.Pos - clip.Center), layer);
        foreach (var cp in taken)
        {
            var c = cp.Piece.Clone();
            c.Id = map[cp.Piece.Id];
            PieceCopy.FreshHeld(c, NewId);
            c.Pos = at + (cp.Piece.Pos - clip.Center);
            c.Attached = new();
            ReadyPiece.Rename(c, ready => c.Stowed?.Any(x => x.Id == ready.Id) == true ? ready
                : map.TryGetValue(ready.Id, out var copied) ? ready.Renamed(copied)
                : null);
            c.Stack = 0;
            c.Y = heights[cp.Piece.Id];
            cmds.Add(new RestorePiece { Layer = layer, Piece = c });
        }
        foreach (var cp in taken)
            foreach (var child in cp.Piece.Attached)
                if (map.TryGetValue(child, out var nc)) cmds.Add(new Attach { Layer = layer, Parent = map[cp.Piece.Id], Child = nc });
        _selectWhenArrived.Clear();
        foreach (var cp in taken) _selectWhenArrived.Add(map[cp.Piece.Id]);
        _c.S.Do(cmds.Count == 1 ? cmds[0] : new Batch { Items = cmds });
        int left = clip.Pieces.Count - taken.Count;
        if (left > 0) _c.Say($"{left} left out: {Named(away)} {(away.Count > 1 ? "are" : "is")} not in the game");
    }

    public void SelectArrived()
    {
        if (_selectWhenArrived.Count == 0) return;
        var present = _pieces.Keys.Where(k => _selectWhenArrived.Contains(k.id)).Select(k => k.id).ToList();
        if (present.Count == 0) return;
        _selectWhenArrived.Clear();
        _selection.Set(present);
    }
}
