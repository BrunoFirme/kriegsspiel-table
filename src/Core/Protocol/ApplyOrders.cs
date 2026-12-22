using KTable.Core.Model;

namespace KTable.Core.Protocol;

public static class TimedOrders
{
    internal static string? Apply(GameState g, OrderPiece o, ref Command? inverse)
    {
        if (o.Asks) return "an order is routed by the host";
        var p = g.Find(o.Layer, o.Id);
        if (p == null) return "no such piece";
        if (o.Order?.Fault() is { } fault) return fault;
        if (o.Order == null && o.Pos == null) return "a piece taken off its order needs a place";
        inverse = Unordered(o.Layer, p);
        var with = o.Order?.With ?? p.Timed?.With;
        p.Timed = o.Order?.Clone();
        var at = o.Order is { } order ? order.At(g.Clock.Moment) : new OrderPoint(o.Pos!.Value, o.RotDeg ?? p.RotDeg, true);
        Shift(g, o.Layer, p, at.Pos, at.RotDeg, with);
        return null;
    }

    static OrderPiece Unordered(string layer, PieceInstance p) =>
        new() { Layer = layer, Id = p.Id, Order = p.Timed?.Clone(), Pos = p.Pos, RotDeg = p.RotDeg };

    internal static Command Ending(string layer, PieceInstance p, Command back)
    {
        if (p.Timed == null) return back;
        var restore = Unordered(layer, p);
        p.Timed = null;
        return new Batch { Items = new() { back, restore } };
    }

    static List<PieceInstance> LyingOn(GameState g, string layer, PieceInstance p, List<OrderRider> with, List<PieceInstance> attached)
    {
        var lying = new List<PieceInstance>();
        foreach (var r in with)
        {
            if (g.Find(layer, r.Id) is not { Timed: null } rider || !r.Rides(p, rider)) continue;
            foreach (var one in StateMachine.Carried(g, layer, rider).Prepend(rider))
                if (one != p && !attached.Contains(one) && !lying.Contains(one)) lying.Add(one);
        }
        return lying;
    }

    public static void Shift(GameState g, string layer, PieceInstance p, Vec2 pos, double rotDeg, List<OrderRider>? with = null)
    {
        var attached = StateMachine.Carried(g, layer, p);
        var lying = with is { Count: > 0 } ? LyingOn(g, layer, p, with, attached) : [];
        var from = p.Pos;
        double drot = StateMachine.Norm(rotDeg) - p.RotDeg;
        p.Pos = pos;
        p.RotDeg = StateMachine.Norm(rotDeg);
        if (attached.Count + lying.Count == 0) return;
        var rad = -drot * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        void Along(PieceInstance ch, bool turns)
        {
            var off = ch.Pos - from;
            ch.Pos = pos + new Vec2(off.X * cos - off.Z * sin, off.X * sin + off.Z * cos);
            if (turns) ch.RotDeg = StateMachine.Norm(ch.RotDeg + drot);
        }
        foreach (var ch in attached) Along(ch, turns: true);
        foreach (var ch in lying) Along(ch, turns: !ch.NoTurn);
    }

    public static int Play(GameState g, double moment, List<(string Layer, PieceInstance Piece)>? moved = null)
    {
        int count = 0;
        foreach (var (layer, pieces) in g.Layers)
        {
            HashSet<string>? riding = null;
            foreach (var p in pieces)
            {
                if (p.Timed is not { } order) continue;
                riding ??= pieces.SelectMany(x => x.Attached ?? []).ToHashSet();
                if (riding.Contains(p.Id)) continue;
                var at = order.At(moment);
                if (at.Pos == p.Pos && Math.Abs(StateMachine.Norm(at.RotDeg) - p.RotDeg) < 1e-9) continue;
                Shift(g, layer, p, at.Pos, at.RotDeg, order.With);
                moved?.Add((layer, p));
                count++;
            }
        }
        return count;
    }

    public static IEnumerable<(string Layer, PieceInstance Piece)> Ordered(GameState g) =>
        g.Layers.SelectMany(l => l.Value.Where(p => p.Timed != null).Select(p => (l.Key, p)));
}
