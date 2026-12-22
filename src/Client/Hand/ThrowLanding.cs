using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Hand;

public readonly record struct Thrown<T>(T Node, Vec2 Pos, double Rot, double Bottom, HeldPiece<T>? From = null, bool Struck = false) where T : class, ITablePiece;

public static class ThrowLanding
{
    public static List<(T n, MovePiece m)> Land<T>(Footing<T> footing, IReadOnlyList<Thrown<T>> thrown, IEnumerable<T>? riding = null) where T : class, ITablePiece
    {
        var moving = thrown.Select(t => t.Node).Concat(riding ?? []).ToHashSet();
        var landed = new LandedPieces();
        var moves = new List<(T, MovePiece)>();
        foreach (var body in thrown.GroupBy(t => (object?)t.From?.Whole ?? t.Node).OrderBy(b => b.Min(t => t.Bottom)))
        {
            if (body.Skip(1).Any())
            {
                foreach (var (piece, m) in Together(footing, body.ToList(), moving, landed))
                {
                    landed[piece] = new Landed(m.Pos, m.RotDeg, footing.AbsoluteY(piece, m.Pos, m.RotDeg, m.Y));
                    moves.Add((piece, m));
                }
                continue;
            }
            var t = body.First();
            var (n, pos) = (t.Node, t.Pos);
            double stored = 0;
            if (t.Bottom > footing.GroundUnder(n, pos, t.Rot) + Footing<T>.Settle)
            {
                double y;
                if (t.Struck) y = footing.Settled(n, pos, t.Rot, Math.Max(footing.Own(n), t.Bottom), moving, landed);
                else (pos, y) = footing.Rest(n, pos, t.Rot, moving, slide: true, landed);
                stored = footing.Stored(n, pos, t.Rot, y, moving, landed);
            }
            landed[n] = new Landed(pos, t.Rot, footing.AbsoluteY(n, pos, t.Rot, stored));
            moves.Add((n, new MovePiece { Layer = n.Layer, Id = n.Piece.Id, Pos = pos, RotDeg = t.Rot, Stack = 0, Y = stored }));
        }
        return moves;
    }

    static List<(T, MovePiece)> Together<T>(Footing<T> footing, List<Thrown<T>> body, HashSet<T> moving, LandedPieces landed) where T : class, ITablePiece
    {
        foreach (var t in body) (t.From!.Offset, t.From.Rot) = (t.Pos, t.Rot);
        var held = body.Select(t => t.From!).ToList();
        bool grounded = body.All(t => t.From!.Parent != null || t.Bottom <= footing.GroundUnder(t.Node, t.Pos, t.Rot) + Footing<T>.Settle);
        var landing = new Landing<T>(footing, held, default, grounded ? 0 : held.Count, moving, landed);
        return held.Select(h => (h.Node, landing.Move(h))).ToList();
    }
}
