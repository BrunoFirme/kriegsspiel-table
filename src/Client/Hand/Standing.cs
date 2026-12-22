using System.Numerics;
using KTable.Client.Geometry;
using KTable.Core.Model;

namespace KTable.Client.Hand;

public sealed partial class Footing<T>
{
    readonly record struct Contact(Vec2 At, double Level, bool AtFoot);

    const double UnevenShare = 0.15, OpenTurn = Math.PI * 1.02, OnTheSpot = 0.02, InnerShare = 0.27;
    const double Under = 0.005;
    const int EdgeSteps = 4;

    static Slant? LeansNow(Support u) => u.Form.Leans(u.At?.Rot ?? u.Piece.Piece.RotDeg);

    static Slant Box(ITablePiece n, double rot) => n.Leans(rot) ?? Slant.Of(rot, 0, 0, new Vector3(n.Footprint.X, n.Thickness, n.Footprint.Y));

    static double? Highest(List<Contact> contacts) => contacts.Count == 0 ? null : contacts.Max(c => c.Level);

    List<Contact> Contacts(ITablePiece n, Vec2 pos, double rot, List<Support> under, double below = double.PositiveInfinity)
    {
        var found = new List<Contact>();
        var face = under.Count == 0 ? [] : Within(n, pos, rot).Concat(Middle(n, pos, rot)).ToList();
        foreach (var u in under) Meet(n, pos, rot, u, below, face, found);
        return found;
    }

    double BaseOf(Support u) => u.At?.Base ?? AbsoluteY(u.Piece, u.Piece.Piece.Pos, u.Piece.Piece.RotDeg, u.Piece.Piece.Y);

    void Meet(ITablePiece n, Vec2 pos, double rot, Support u, double below, List<Vec2> face, List<Contact> found)
    {
        if (!double.IsPositiveInfinity(below) && BaseOf(u) > below - Under) return;
        if (LeansNow(u) != null || n.Leans(rot) != null)
        {
            if (u.Piece.IsProp && LeansNow(u) == null) MeetShape(n, pos, rot, u, below, found);
            else MeetBoxes(n, pos, rot, u, below, found);
            if (n.Leans(rot) == null && LeansNow(u) is { Stands: false }) MeetFace(face, u, below, found);
            return;
        }
        var (at, turned) = (u.At?.Pos ?? u.Piece.Piece.Pos, u.At?.Rot ?? u.Piece.Piece.RotDeg);
        MeetFace(face, u, below, found);
        foreach (var q in Within(u.Form, at, turned)) if (n.ContainsAt(q, pos, rot) && TopBelow(u, q, below) is { } t) found.Add(new Contact(q, t, true));
    }

    void MeetFace(List<Vec2> face, Support u, double below, List<Contact> found)
    {
        foreach (var q in face) if (TopBelow(u, q, below) is { } t) found.Add(new Contact(q, t, true));
    }

    void MeetShape(ITablePiece n, Vec2 pos, double rot, Support u, double below, List<Contact> found)
    {
        var middle = n.MiddleAt(pos, rot);
        var lean = Box(n, rot);
        foreach (var (from, to) in lean.Edges())
            for (int i = 0; i <= EdgeSteps; i++)
            {
                var off = Along(from, to - from, i / (double)EdgeSteps);
                if (lean.Column(off) is not { } c) continue;
                double rise = c.Low + lean.Rise;
                if (TopBelow(u, middle + off, below + rise) is { } t) found.Add(new Contact(middle + off, t - rise, rise < Touch));
            }
    }

    void MeetBoxes(ITablePiece n, Vec2 pos, double rot, Support u, double below, List<Contact> found)
    {
        int before = found.Count;
        var (at, turned) = (u.At?.Pos ?? u.Piece.Piece.Pos, u.At?.Rot ?? u.Piece.Piece.RotDeg);
        Slant over = Box(n, rot), beneath = Box(u.Form, turned);
        Vec2 here = n.MiddleAt(pos, rot), there = u.Form.MiddleAt(at, turned), apart = there - here;
        if (Math.Abs(apart.X) > over.Shadow.X + beneath.Shadow.X + Margin || Math.Abs(apart.Z) > over.Shadow.Y + beneath.Shadow.Y + Margin) return;
        double high = BaseOf(u) + beneath.Rise;
        void Look(Vec2 off)
        {
            if (over.Column(off) is not { } mine || beneath.Column(off - apart) is not { } its) return;
            double rise = mine.Low + over.Rise, level = high + its.High - rise;
            if (level <= below + Touch && high + its.High <= (Ceiling ?? double.PositiveInfinity)) found.Add(new Contact(here + off, level, rise < Touch));
        }
        foreach (var c in over.Corners) Look(c);
        foreach (var c in beneath.Corners) Look(apart + c);
        var its = beneath.Edges().Select(e => (From: e.From + apart, To: e.To + apart)).ToList();
        foreach (var (from, to) in over.Edges())
            foreach (var e in its)
                if (Crossing(from, to, e.From, e.To) is { } q) Look(q);
        Fill(found, before);
    }

    static void Fill(List<Contact> found, int from)
    {
        int to = found.Count;
        if (to - from < 2) return;
        double top = found.Skip(from).Max(c => c.Level) - Settle;
        for (int i = from; i < to; i++)
            for (int j = i + 1; j < to; j++)
                if (found[i].Level > top && found[j].Level > top)
                    for (int k = 1; k < EdgeSteps; k++) found.Add(found[i] with { At = Along(found[i].At, found[j].At - found[i].At, k / (double)EdgeSteps) });
    }

    static Vec2? Crossing(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        Vec2 r = b - a, s = d - c, ac = c - a;
        double turn = r.X * s.Z - r.Z * s.X;
        if (Math.Abs(turn) < 1e-9) return null;
        double t = (ac.X * s.Z - ac.Z * s.X) / turn, k = (ac.X * r.Z - ac.Z * r.X) / turn;
        return t is >= 0 and <= 1 && k is >= 0 and <= 1 ? Along(a, r, t) : null;
    }

    static Vec2 Along(Vec2 from, Vec2 way, double far) => new(from.X + way.X * far, from.Z + way.Z * far);

    double? TopBelow(Support u, Vec2 q, double below)
    {
        double dx = u.X - q.X, dz = u.Z - q.Z;
        if (dx * dx + dz * dz > u.Reach * u.Reach || TopOf(u, q) is not { } top) return null;
        if (top <= below + Touch) return top;
        return u.At == null && u.Piece.IsProp && u.Piece.FloorAt(q, (float)(below + Touch + Sink)) - Sink is { } floor && floor <= below + Touch ? floor : null;
    }

    static double Uneven(ITablePiece n) => Math.Max(Touch, Math.Max(n.Footprint.X, n.Footprint.Y) * UnevenShare);

    double? HeldAt(ITablePiece n, Vec2 pos, double rot, List<Contact> contacts)
    {
        contacts.Sort((a, b) => b.Level.CompareTo(a.Level));
        double uneven = Uneven(n), last = double.PositiveInfinity;
        for (int i = 0; i < contacts.Count; i++)
        {
            double level = contacts[i].Level;
            if (last - level < Settle && i < contacts.Count - 1) continue;
            last = level;
            if (Holds(n, pos, rot, contacts.Where(c => c.Level <= level + Settle && c.Level > level - Touch))) return level;
            var near = contacts.Where(c => c.Level <= level + uneven && c.Level > level - Touch).ToList();
            if (Holds(n, pos, rot, near)) return near[0].Level;
        }
        return null;
    }

    static bool Holds(ITablePiece n, Vec2 pos, double rot, IEnumerable<Contact> contacts)
    {
        if (n.Leans(rot) != null) return contacts.Any(c => c.AtFoot);
        var middle = n.MiddleAt(pos, rot);
        double near = OnTheSpot * Math.Max(n.Footprint.X, n.Footprint.Y), rad = rot * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        var round = new List<double>();
        foreach (var c in contacts)
        {
            var off = c.At - middle;
            double across = off.X * -cos + off.Z * sin, deep = off.X * -sin + off.Z * -cos;
            if (Math.Abs(across) <= n.Footprint.X * InnerShare && Math.Abs(deep) <= n.Footprint.Y * InnerShare || off.Length <= near) return true;
            round.Add(Math.Atan2(off.Z, off.X));
        }
        if (round.Count < 2) return false;
        round.Sort();
        double widest = round[0] + 2 * Math.PI - round[^1];
        for (int i = 1; i < round.Count; i++) widest = Math.Max(widest, round[i] - round[i - 1]);
        return widest <= OpenTurn;
    }

    List<Support> Among(T n, IEnumerable<T> on)
    {
        var found = new List<Support>();
        foreach (var u in on)
            if (Meets(n, u)) found.Add(new Support(u, u.Piece.Pos.X, u.Piece.Pos.Z, u.SurfaceReach + Margin));
        return found;
    }

    public bool Meets(T n, T u) =>
        n != u && n.Layer == u.Layer && !n.IsDie && !u.IsDie && !n.Piece.PassesThrough && !u.Piece.PassesThrough && !BothFollowGround(n, u) && Reaches(n, u);

    public double Own(ITablePiece n) => AbsoluteY(n, n.Piece.Pos, n.Piece.RotDeg, n.Piece.Y);

    public double? Beneath(T n, T under)
    {
        if (!Meets(n, under)) return null;
        var on = Among(n, [under]);
        return Highest(Contacts(n, n.Piece.Pos, n.Piece.RotDeg, on, Own(n))) ?? Highest(Contacts(n, n.Piece.Pos, n.Piece.RotDeg, on));
    }

    public bool HeldBy(T n, IEnumerable<T> by)
    {
        double y = Own(n);
        var touching = Contacts(n, n.Piece.Pos, n.Piece.RotDeg, Among(n, by), y).Where(c => Math.Abs(c.Level - y) < Touch).ToList();
        return touching.Count > 0 && Holds(n, n.Piece.Pos, n.Piece.RotDeg, touching);
    }

    public bool Against(T n, T other) => Meets(n, other) && Beneath(n, other) is { } level && Touches(n, level);

    public bool Bears(T under, T n, Vec2 pos, double rot, double y) =>
        n != under && Contacts(n, pos, rot, [new Support(under, under.Piece.Pos.X, under.Piece.Pos.Z, under.SurfaceReach + Margin)], y).Any(c => Touching(c.Level, y));

    public double? SettledOn(T n, IEnumerable<T> on) => HeldAt(n, n.Piece.Pos, n.Piece.RotDeg, Contacts(n, n.Piece.Pos, n.Piece.RotDeg, Among(n, on), Own(n)));

    public double Settled(ITablePiece n, Vec2 pos, double rot, double y, HashSet<T> without, LandedPieces? landed = null, LandedPieces? others = null)
    {
        var under = Supports(n.MiddleAt(pos, rot), ProbeRadius(n), n.Layer, n, without, landed);
        if (others != null) AddLanded(under, n.MiddleAt(pos, rot), ProbeRadius(n), n.Layer, n, others);
        double ground = GroundUnder(n, pos, rot);
        var contacts = Contacts(n, pos, rot, under, y);
        if (contacts.Any(c => Touching(c.Level, y)) && Holds(n, pos, rot, contacts.Where(c => c.Level > y - Uneven(n)))) return y;
        return HeldAt(n, pos, rot, contacts) is { } held && held > ground + Settle ? held : ground;
    }

    (Vec2 pos, double y) RestLeaning(ITablePiece n, Vec2 pos, double rot, HashSet<T> moving, bool slide, LandedPieces? landed)
    {
        double size = Math.Max(n.Leans(rot)!.Shadow.X, n.Leans(rot)!.Shadow.Y) * 2;
        var under = Supports(n.MiddleAt(pos, rot), ProbeRadius(n) + (slide ? size * SlideReach : 0), n.Layer, n, moving, landed);
        (double Foot, double All) Stands(Vec2 at)
        {
            double foot = GroundUnder(n, at, rot), all = foot;
            foreach (var c in Contacts(n, at, rot, under))
            {
                all = Math.Max(all, c.Level);
                if (c.AtFoot) foot = Math.Max(foot, c.Level);
            }
            return (foot, all);
        }
        bool Clear((double Foot, double All) at, double foot) => at.All - at.Foot <= Clash && at.Foot <= foot + Clash;
        var here = Stands(pos);
        if (!slide || here.All - here.Foot <= Clash) return (pos, here.Foot);
        double reach = size * SlideReach;
        Vec2? best = null;
        for (int k = 0; k < SlideWays; k++)
        {
            double a = k * 2 * Math.PI / SlideWays - rot * Math.PI / 180;
            var way = new Vec2(Math.Cos(a), Math.Sin(a));
            double clear = 0;
            for (double r = reach / SlideSteps; r < reach && clear == 0; r += reach / SlideSteps) if (Clear(Stands(Along(pos, way, r)), here.Foot)) clear = r;
            if (clear == 0) continue;
            double hit = clear - reach / SlideSteps;
            for (int i = 0; i < Closer; i++) (hit, clear) = Clear(Stands(Along(pos, way, (hit + clear) / 2)), here.Foot) ? (hit, (hit + clear) / 2) : ((hit + clear) / 2, clear);
            (reach, best) = (clear, Along(pos, way, clear));
        }
        return best is { } at ? (at, Stands(at).Foot) : (pos, here.Foot);
    }

    const double Clash = 0.05;
    const int SlideWays = 16, SlideSteps = 24, Closer = 8;
}
