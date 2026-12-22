using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public sealed class Sticking<T> where T : class, ITablePiece
{
    const double RestGap = 0.03, RestReach = 0.12;

    readonly Func<string, string, T?> _nodeOf;
    readonly Func<string, IEnumerable<PieceInstance>> _layer;
    readonly Footing<T>? _footing;

    public Sticking(Func<string, string, T?> nodeOf, Func<string, IEnumerable<PieceInstance>> layer, Footing<T>? footing = null)
    {
        _nodeOf = nodeOf;
        _layer = layer;
        _footing = footing;
    }

    public List<Command> LiftedOff(List<T> dropped, List<(T n, MovePiece m)> moved)
    {
        var cmds = new List<Command>();
        if (dropped.Count == 0) return cmds;
        var pieces = _layer(dropped[0].Layer);
        var carrierOf = new Dictionary<string, PieceInstance>();
        foreach (var p in pieces)
            foreach (var child in p.Attached) carrierOf.TryAdd(child, p);
        if (carrierOf.Count == 0) return cmds;
        var readyOut = ReadyPiece.OutHolders(pieces);
        var together = dropped.Select(d => d.Piece.Id).ToHashSet();
        var movedTo = new Dictionary<T, MovePiece>();
        foreach (var (n, m) in moved) movedTo.TryAdd(n, m);
        foreach (var n in dropped)
        {
            if (readyOut.ContainsKey(n.Piece.Id) || !carrierOf.TryGetValue(n.Piece.Id, out var carrier) || together.Contains(carrier.Id)) continue;
            var on = _nodeOf(n.Layer, carrier.Id);
            var (at, to) = (movedTo.GetValueOrDefault(n), on != null ? movedTo.GetValueOrDefault(on) : null);
            if (on != null && (!Rests(n, null, on, null) || Rests(n, at, on, to))) continue;
            cmds.Add(new Detach { Layer = n.Layer, Child = n.Piece.Id });
        }
        return cmds;
    }

    bool Rests(T n, MovePiece? at, T on, MovePiece? to)
    {
        var (pos, under) = (at?.Pos ?? n.Piece.Pos, to?.Pos ?? on.Piece.Pos);
        double turned = to?.RotDeg ?? on.Piece.RotDeg, y = Absolute(n, pos, at?.RotDeg ?? n.Piece.RotDeg, at?.Y ?? n.Piece.Y);
        double top = to != null ? Absolute(on, under, turned, to.Y) + RestGap + on.Thickness : on.TopY;
        return on.ContainsAt(pos, under, turned) && Math.Abs(y + RestGap - top) <= RestReach;
    }

    double Absolute(T n, Vec2 pos, double rot, double stored) => _footing?.AbsoluteY(n, pos, rot, stored) ?? stored;
}
