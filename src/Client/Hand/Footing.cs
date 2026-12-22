using KTable.Client.Geometry;
using KTable.Core.Model;

namespace KTable.Client.Hand;

public sealed partial class Footing<T> where T : class, ITablePiece
{
    public const float Settle = 0.02f;
    public const int MostPasses = 100;
    const float Sink = 0.03f;

    const double ProbeSpread = 0.51, SlideReach = 0.7, Margin = 1e-3, ProbeStep = 0.255, ShapeStep = 0.235;

    readonly Func<Vec2, double, IEnumerable<T>> _around;
    readonly Func<T, bool> _inHand;
    readonly Func<Ground> _ground;

    readonly record struct Support(ITablePiece Piece, double X, double Z, double Reach, Landed? At = null)
    {
        public ITablePiece Form => At?.As ?? Piece;
    }

    public Footing(Func<Vec2, double, IEnumerable<T>> around, Func<T, bool> inHand, Func<Ground>? ground = null)
    {
        _around = around;
        _inHand = inHand;
        _ground = ground ?? (() => Ground.Flat);
    }

    public float? Ceiling { get; set; }

    public float GroundAt(Vec2 p) => (float)_ground().DrawnAt(p);

    public float GroundUnder(ITablePiece n, Vec2 pos, double rot) => (float)n.GroundUnder(_ground(), pos, rot);

    public double Stored(ITablePiece n, Vec2 pos, double rot, double y, HashSet<T>? skip = null, LandedPieces? landed = null) =>
        Ceiling != null ? y > GroundUnder(n, pos, rot) + Margin ? y : 0
            : y <= GroundUnder(n, pos, rot) + Settle || OnGround(n, pos, rot, skip, landed) && !OnPieces(n, pos, rot, y, skip, landed) ? 0 : y;

    public bool OnPieces(ITablePiece n, Vec2 pos, double rot, double y, HashSet<T>? skip = null, LandedPieces? landed = null) =>
        Contacts(n, pos, rot, Supports(n.MiddleAt(pos, rot), ProbeRadius(n), n.Layer, n, skip, landed)).Any(c => Touching(c.Level, y));

    public bool OnGround(ITablePiece n, Vec2 pos, double rot, HashSet<T>? skip = null, LandedPieces? landed = null)
    {
        float w = n.Footprint.X, d = n.Footprint.Y;
        var rad = rot * Math.PI / 180;
        var along = new Vec2(-Math.Cos(rad), Math.Sin(rad));
        var back = new Vec2(-Math.Sin(rad), -Math.Cos(rad));
        var middle = n.MiddleAt(pos, rot);
        var under = Supports(middle, ProbeRadius(n), n.Layer, n, skip, landed);
        if (n.Leans(rot) != null) return true;
        int shaped = Shaped(n, pos, rot, middle, along, back);
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                if ((shaped & Cell(i, j)) == 0) continue;
                var q = middle + new Vec2(along.X * i * w * ProbeStep + back.X * j * d * ProbeStep, along.Z * i * w * ProbeStep + back.Z * j * d * ProbeStep);
                if (PiecesTop(q, under) > GroundAt(q) + Settle) return false;
            }
        return true;
    }

    public double StoredAt(Vec2 p, double y) => y < GroundAt(p) + Settle ? 0 : y;

    public double AbsoluteY(ITablePiece n, Vec2 pos, double rot, double stored) => stored > 0 ? stored : GroundUnder(n, pos, rot);

    static double ProbeRadius(ITablePiece n) => ProbeSpread * Math.Sqrt(n.Footprint.X * n.Footprint.X + n.Footprint.Y * n.Footprint.Y + (n.Piece.HasTilt ? n.Thickness * n.Thickness : 0));

    List<Support> Supports(Vec2 at, double radius, string layer, ITablePiece? except, HashSet<T>? skip, LandedPieces? landed = null)
    {
        var found = new List<Support>();
        foreach (var n in _around(at, radius))
        {
            if (n.Layer != layer || n == except || n.Piece.PassesThrough || BothFollowGround(except, n)) continue;
            if ((skip != null && skip.Contains(n)) || _inHand(n) || n.IsDie || (landed != null && landed.Has(n))) continue;
            double reach = n.SurfaceReach + Margin, dx = n.Piece.Pos.X - at.X, dz = n.Piece.Pos.Z - at.Z, within = reach + radius;
            if (dx * dx + dz * dz > within * within) continue;
            found.Add(new Support(n, n.Piece.Pos.X, n.Piece.Pos.Z, reach));
        }
        if (landed != null) AddLanded(found, at, radius, layer, except, landed);
        return found;
    }

    static void AddLanded(List<Support> found, Vec2 at, double radius, string layer, ITablePiece? except, LandedPieces landed)
    {
        foreach (var (n, l) in landed.Near(at, radius))
        {
            if (n.Layer != layer || n == except || l.As is { } form && form == except || n.Piece.PassesThrough || n.IsDie || BothFollowGround(except, n)) continue;
            double reach = (l.As ?? n).SurfaceReach + Margin, dx = l.Pos.X - at.X, dz = l.Pos.Z - at.Z, within = reach + radius;
            if (dx * dx + dz * dz <= within * within) found.Add(new Support(n, l.Pos.X, l.Pos.Z, reach, l));
        }
    }

    static bool BothFollowGround(ITablePiece? a, ITablePiece b) => a is { FollowsGround: true } && b.FollowsGround;

    float PiecesTop(Vec2 p, List<Support> under)
    {
        float top = float.MinValue;
        foreach (var u in under)
        {
            double dx = u.X - p.X, dz = u.Z - p.Z;
            if (dx * dx + dz * dz <= u.Reach * u.Reach && TopOf(u, p) is { } s) top = Mathf.Max(top, s);
        }
        return top;
    }

    float BearingTop(Vec2 p, List<Support> under)
    {
        float top = float.MinValue;
        foreach (var u in under)
            if (LeansNow(u) is not { Stands: true } && TopOf(u, p) is { } s) top = Mathf.Max(top, s);
        return top;
    }

    float? TopOf(Support u, Vec2 p)
    {
        var piece = u.Piece;
        if (u.At is not null || !piece.AtRest)
        {
            var l = u.At ?? new Landed(piece.Piece.Pos, piece.Piece.RotDeg, Own(piece));
            return u.Form.RiseAt(p, l.Pos, l.Rot) is { } rise && l.Base + rise <= (Ceiling ?? float.MaxValue) ? (float)l.Base + rise : null;
        }
        if (Ceiling is not { } ceiling) return piece.SurfaceAt(p) - Sink;
        if (piece.HasFloors) return piece.FloorAt(p, ceiling);
        return piece.SurfaceAt(p) - Sink is { } s && s <= ceiling ? s : null;
    }

    public float SurfaceY(Vec2 p, string layer, T? except = null, HashSet<T>? skip = null) =>
        Mathf.Max(GroundAt(p), PiecesTop(p, Supports(p, 0, layer, except, skip)));

    const int FiledFrom = 4096;

    public float HighestSurface(IReadOnlyList<Vec2> points, string layer)
    {
        if (points.Count == 0) return float.MinValue;
        var centre = new Vec2(points.Average(p => p.X), points.Average(p => p.Z));
        var under = Supports(centre, points.Max(p => (p - centre).Length), layer, null, null);
        if ((long)points.Count * under.Count < FiledFrom) return points.Max(p => Mathf.Max(GroundAt(p), PiecesTop(p, under)));
        double cell = under.Max(u => u.Reach);
        var filed = new Dictionary<(long, long), List<Support>>();
        foreach (var u in under)
        {
            var at = ((long)Math.Floor(u.X / cell), (long)Math.Floor(u.Z / cell));
            if (!filed.TryGetValue(at, out var there)) filed[at] = there = new();
            there.Add(u);
        }
        float top = float.MinValue;
        var near = new List<Support>();
        foreach (var p in points)
        {
            near.Clear();
            long x = (long)Math.Floor(p.X / cell), z = (long)Math.Floor(p.Z / cell);
            for (long dx = -1; dx <= 1; dx++)
                for (long dz = -1; dz <= 1; dz++)
                    if (filed.TryGetValue((x + dx, z + dz), out var there)) near.AddRange(there);
            top = Mathf.Max(top, Mathf.Max(GroundAt(p), PiecesTop(p, near)));
        }
        return top;
    }

    public (Vec2 pos, double y) Rest(ITablePiece n, Vec2 pos, double rot, HashSet<T> moving, bool slide = true, LandedPieces? landed = null)
    {
        if (n.Piece.PassesThrough) return (pos, GroundUnder(n, pos, rot));
        if (n.Leans(rot) != null) return RestLeaning(n, pos, rot, moving, slide, landed);
        float w = n.Footprint.X, d = n.Footprint.Y;
        var rad = rot * Math.PI / 180;
        var along = new Vec2(-Math.Cos(rad), Math.Sin(rad));
        var back = new Vec2(-Math.Sin(rad), -Math.Cos(rad));
        float size = Mathf.Max(w, d);
        var under = Supports(n.MiddleAt(pos, rot), ProbeRadius(n) + (slide && !n.IsProp ? size * SlideReach : 0), n.Layer, n, moving, landed);
        var leaning = under.Where(u => LeansNow(u) != null).ToList();
        bool steep = leaning.Any(u => LeansNow(u)!.Stands);
        double reach = size * SlideReach;
        if (steep && slide && !n.IsProp)
        {
            reach = size + leaning.Max(u => LeansNow(u)!.Shadow.Length() * 2);
            under = Supports(n.MiddleAt(pos, rot), ProbeRadius(n) + reach, n.Layer, n, moving, landed);
            leaning = under.Where(u => LeansNow(u) != null).ToList();
        }
        int shaped = Shaped(n, pos, rot, n.MiddleAt(pos, rot), along, back);
        bool hollow = Hollow(shaped);
        (float middle, float all, float middleTop) Probe(Vec2 at)
        {
            float mid = 0, all = 0, midTop = float.MinValue;
            var from = n.MiddleAt(at, rot);
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    if ((shaped & Cell(i, j)) == 0) continue;
                    var q = Probed(from, along, back, i, j, w, d);
                    float top = PiecesTop(q, under);
                    all = Mathf.Max(all, top - GroundAt(q));
                    float t = steep ? BearingTop(q, under) : top;
                    float rel = Mathf.Max(0, t - GroundAt(q));
                    if (hollow || Inner(i, j)) { mid = Mathf.Max(mid, rel); midTop = Mathf.Max(midTop, t); }
                }
            if (leaning.Count > 0 && Contacts(n, at, rot, leaning) is var leant && Highest(leant) is { } lean)
            {
                float ground = GroundUnder(n, at, rot);
                all = Mathf.Max(all, (float)lean - ground);
                if (steep && HeldAt(n, at, rot, leant) is { } ridge && ridge > midTop) (mid, midTop) = (Mathf.Max(mid, (float)ridge - ground), (float)ridge);
            }
            return (mid, all, midTop);
        }
        double On(Vec2 at, float top) => Math.Max(GroundUnder(n, at, rot), top);
        var (m0, a0, mt0) = Probe(pos);
        if (under.Count > 0 && HeldAt(n, pos, rot, Contacts(n, pos, rot, under)) is { } held && held > mt0) (m0, mt0) = (Mathf.Max(m0, (float)held - GroundUnder(n, pos, rot)), (float)held);
        if (a0 - m0 <= 0.05f || n.IsProp || !slide) return (pos, On(pos, mt0));
        float step = size * 0.06f;
        for (float r = step; r <= reach; r += step)
            for (int k = 0; k < 16; k++)
            {
                double a = k * Math.PI / 8;
                var cand = pos + new Vec2(Math.Cos(a) * r, Math.Sin(a) * r);
                var (m, all, mt) = Probe(cand);
                if (all - m <= 0.05f && m <= m0 + 0.05f) return (cand, On(cand, mt));
            }
        return (pos, On(pos, mt0));
    }

    const int ProbesAcross = 5, EveryProbe = (1 << ProbesAcross * ProbesAcross) - 1;

    static int Cell(int i, int j) => 1 << (i + 2) * ProbesAcross + j + 2;

    static int Shaped(ITablePiece n, Vec2 pos, double rot, Vec2 middle, Vec2 along, Vec2 back)
    {
        float w = n.Footprint.X, d = n.Footprint.Y;
        int inside = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                var q = middle + new Vec2(along.X * i * w * ShapeStep + back.X * j * d * ShapeStep, along.Z * i * w * ShapeStep + back.Z * j * d * ShapeStep);
                if (n.IsProp || n.ContainsAt(q, pos, rot)) inside |= Cell(i, j);
            }
        return inside == 0 ? EveryProbe : inside;
    }

    static bool Inner(int i, int j) => Math.Abs(i) <= 1 && Math.Abs(j) <= 1;

    static bool Hollow(int shaped)
    {
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if ((shaped & Cell(i, j)) != 0) return false;
        return true;
    }

    static Vec2 Probed(Vec2 from, Vec2 along, Vec2 back, int i, int j, float w, float d) =>
        from + new Vec2(along.X * i * w * ProbeStep + back.X * j * d * ProbeStep, along.Z * i * w * ProbeStep + back.Z * j * d * ProbeStep);

    public static List<Vec2> Middle(ITablePiece n, Vec2 pos, double rot)
    {
        float w = n.Footprint.X, d = n.Footprint.Y;
        var rad = rot * Math.PI / 180;
        var along = new Vec2(-Math.Cos(rad), Math.Sin(rad));
        var back = new Vec2(-Math.Sin(rad), -Math.Cos(rad));
        var middle = n.MiddleAt(pos, rot);
        int shaped = Shaped(n, pos, rot, middle, along, back);
        bool hollow = Hollow(shaped);
        var points = new List<Vec2>();
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                if ((shaped & Cell(i, j)) != 0 && (hollow || Inner(i, j))) points.Add(Probed(middle, along, back, i, j, w, d));
        return points;
    }

    double? TopUnder(T n, T under)
    {
        if (StoredTop(under, n.Piece.Pos) is { } centre) return centre;
        double? top = null;
        foreach (var q in Middle(n, n.Piece.Pos, n.Piece.RotDeg))
            if (StoredTop(under, q) is { } t && (top == null || t > top)) top = t;
        return top;
    }

    double? StoredTop(T u, Vec2 p) => u.AtRest ? u.SurfaceAt(p) - Sink : Own(u) + u.RiseAt(p, u.Piece.Pos, u.Piece.RotDeg);

    static List<Vec2> Within(ITablePiece n, Vec2 pos, double rot)
    {
        float w = n.Footprint.X, d = n.Footprint.Y;
        var rad = rot * Math.PI / 180;
        var along = new Vec2(-Math.Cos(rad), Math.Sin(rad));
        var back = new Vec2(-Math.Sin(rad), -Math.Cos(rad));
        var middle = n.MiddleAt(pos, rot);
        var points = new List<Vec2>();
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                var q = middle + new Vec2(along.X * i * w * ShapeStep + back.X * j * d * ShapeStep, along.Z * i * w * ShapeStep + back.Z * j * d * ShapeStep);
                if (n.IsProp || n.ContainsAt(q, pos, rot)) points.Add(q);
            }
        return points;
    }

    const double Touch = 0.07;

    public static bool Touching(double y, double top) => Math.Abs(y - top) < Touch;

    public bool Touches(T n, double top) => Touching(Own(n), top);

    public List<T> RestingOn(T under, IEnumerable<T> near, Func<string, bool> interactive) =>
        near.Where(n => n.Piece.Y > 0 && Reaches(n, under) && !_inHand(n) && !n.Away && interactive(n.Layer) && RestsOn(n, under)).ToList();

    public static bool Reaches(T n, T under)
    {
        double dx = n.Piece.Pos.X - under.Piece.Pos.X, dz = n.Piece.Pos.Z - under.Piece.Pos.Z, reach = n.SurfaceReach + under.SurfaceReach + Margin;
        return dx * dx + dz * dz <= reach * reach;
    }

    public bool RestsOn(T n, T under)
    {
        if (n == under || n.Layer != under.Layer || n.Piece.Locked || n.IsDie || n.Piece.Y <= 0 || BothFollowGround(n, under) || !Reaches(n, under)) return false;
        double underY = AbsoluteY(under, under.Piece.Pos, under.Piece.RotDeg, under.Piece.Y);
        if (n.Piece.Y <= underY + 0.005) return false;
        return TopUnder(n, under) is { } top && Touching(n.Piece.Y, top) && n.Leans(n.Piece.RotDeg) == null || HeldBy(n, [under]);
    }
}
