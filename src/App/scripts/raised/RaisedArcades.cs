using System;
using System.Collections.Generic;
using Godot;

namespace KTable.App;

static class RaisedArcades
{
    const int ArcSteps = 6, DeckSteps = 4, TrestleSteps = 2;
    const float SinkM = 0.6f, KeyM = 0.4f, LeastOpenM = 1.2f, AqueductWideM = 2.6f, AqueductBayM = 6, AqueductPierM = 1.6f, ChannelM = 1.4f, AqueductLiftM = 3;
    public const float BridgeWideM = (float)KTable.Core.Model.BuiltSite.DeckWideM;
    const float BridgeBayM = 9, BridgePierM = 1.8f, BridgeDeckM = 1.2f, BridgeLiftM = 1.6f, RiseShare = 0.1f, MostRiseM = 8, WaterDeepM = 2, BankM = 0.3f;
    const float ParapetM = 0.9f, ParapetWideM = 0.4f, AbutmentM = BuiltShapes.AbutmentM;
    const float PlankLiftM = 0.8f, PlankM = 0.3f, PlankWideM = 4.5f, PostM = 0.35f, PostHighM = 4.5f;
    const float TrestleBayM = 5, TrestleLiftM = 1.2f, TrestleRiseShare = 0.04f, MostTrestleRiseM = 4, PileM = 0.32f, PileEveryM = 2.4f, CapM = 0.35f;
    const float RailM = 1.05f, RailPostM = 0.16f, RailBarM = 0.12f;

    public static void Prism(RaisedMesh m, Vector3 a, Vector3 b, Vector3 side, float lowA, float topA, float lowB, float topB, RaisedMesh.Paint paint, bool ends = true)
    {
        var along = (b - a) with { Y = 0 };
        Vector3 la = a - side, ra = a + side, lb = b - side, rb = b + side;
        m.Face([la with { Y = topA }, lb with { Y = topB }, rb with { Y = topB }, ra with { Y = topA }], Vector3.Up, along, la with { Y = topA }, paint);
        m.Face([la with { Y = lowA }, lb with { Y = lowB }, lb with { Y = topB }, la with { Y = topA }], -side, along, la with { Y = lowA }, paint);
        m.Face([ra with { Y = lowA }, rb with { Y = lowB }, rb with { Y = topB }, ra with { Y = topA }], side, along, ra with { Y = lowA }, paint);
        if (!ends) return;
        End(m, a, side, lowA, topA, -along, paint);
        End(m, b, side, lowB, topB, along, paint);
    }

    static void End(RaisedMesh m, Vector3 at, Vector3 side, float low, float top, Vector3 facing, RaisedMesh.Paint paint) =>
        m.Face([(at - side) with { Y = low }, (at + side) with { Y = low }, (at + side) with { Y = top }, (at - side) with { Y = top }], facing, side, (at - side) with { Y = low }, paint);

    static int Bays(float length, float bay) => Math.Max(1, (int)Math.Round(length / bay));

    static float[] Knots(float length, int bays, int steps)
    {
        int n = Math.Max(1, bays * steps);
        var knots = new float[n + 1];
        for (int i = 0; i <= n; i++) knots[i] = length * i / n;
        return knots;
    }

    static float Humped(float x, float length, float lowA, float lowB, float crown)
    {
        float half = length / 2, t = Mathf.Clamp(x <= half ? x / half : (length - x) / half, 0, 1);
        return Mathf.Lerp(x <= half ? lowA : lowB, crown, 1 - (1 - t) * (1 - t));
    }

    static void Band(RaisedMesh m, Vector3 a, Vector3 along, Vector3 side, float[] knots, Func<float, float> low, Func<float, float> top, RaisedMesh.Paint paint)
    {
        for (int i = 0; i + 1 < knots.Length; i++)
        {
            float x0 = knots[i], x1 = knots[i + 1];
            Prism(m, a + along * x0, a + along * x1, side, low(x0), top(x0), low(x1), top(x1), paint, false);
        }
        End(m, a + along * knots[0], side, low(knots[0]), top(knots[0]), -along, paint);
        End(m, a + along * knots[^1], side, low(knots[^1]), top(knots[^1]), along, paint);
    }

    static void Run(RaisedMesh m, Vector3 a, Vector3 b, float deckA, float deckB, Func<Vector3, float> ground, float halfWide, float bayM, float pierM, float bandM,
        RaisedMesh.Paint paint, bool pierAtEnds, float deepM = 0)
    {
        float length = ((b - a) with { Y = 0 }).Length();
        Run(m, a, b, x => Mathf.Lerp(deckA, deckB, length > 0 ? x / length : 0), 0, ground, halfWide, bayM, pierM, bandM, paint, pierAtEnds, deepM);
    }

    static void Run(RaisedMesh m, Vector3 a, Vector3 b, Func<float, float> deck, int steps, Func<Vector3, float> ground, float halfWide, float bayM, float pierM, float bandM,
        RaisedMesh.Paint paint, bool pierAtEnds, float deepM = 0)
    {
        float upm = m.PerMetre, length = ((b - a) with { Y = 0 }).Length();
        if (length < 1e-6f) return;
        var along = ((b - a) with { Y = 0 }) / length;
        var side = new Vector3(-along.Z, 0, along.X) * halfWide;
        int bays = Bays(length, bayM * upm);
        float bay = length / bays, pier = pierM * upm, band = bandM * upm, sink = SinkM * upm;
        Vector3 At(float x) => a + along * x;
        Band(m, a, along, side, Knots(length, bays, steps), x => deck(x) - band, deck, paint);
        for (int k = 0; k <= bays; k++)
        {
            if (!pierAtEnds && (k == 0 || k == bays)) continue;
            float x = k * bay, x0 = Mathf.Max(0, x - pier / 2), x1 = Mathf.Min(length, x + pier / 2);
            float foot = Mathf.Min(ground(At(x0)), ground(At(x1))) - sink;
            if (deck(x) - band > foot) Prism(m, At(x0), At(x1), side, foot, deck(x0) - band, foot, deck(x1) - band, paint);
        }
        for (int k = 0; k < bays; k++)
        {
            float x0 = k * bay + pier / 2, x1 = (k + 1) * bay - pier / 2;
            if (x1 <= x0) continue;
            float r = (x1 - x0) / 2, mid = (x0 + x1) / 2, top = Mathf.Min(deck(x0), deck(x1)) - band, floor = ground(At(mid)) - deepM * upm, spring = top - r - KeyM * upm;
            if (spring < floor + LeastOpenM * upm)
            {
                if (top > floor - sink) Prism(m, At(x0), At(x1), side, floor - sink, deck(x0) - band, floor - sink, deck(x1) - band, paint, false);
                continue;
            }
            Arch(m, At(mid), along, side, r, spring, off => deck(mid + off) - band, paint);
        }
    }

    static void Arch(RaisedMesh m, Vector3 centre, Vector3 along, Vector3 side, float r, float spring, Func<float, float> top, RaisedMesh.Paint paint)
    {
        var arc = new List<(Vector3 At, float Off)>();
        for (int i = 0; i <= ArcSteps; i++)
        {
            float t = Mathf.Pi * (1 - i / (float)ArcSteps), off = Mathf.Cos(t) * r;
            arc.Add((centre + along * off + Vector3.Up * (spring - centre.Y + Mathf.Sin(t) * r), off));
        }
        for (int i = 0; i < ArcSteps; i++)
        {
            var (p, pOff) = arc[i];
            var (q, qOff) = arc[i + 1];
            foreach (int face in new[] { 1, -1 })
            {
                var o = side * face;
                m.Face([p + o, q + o, q with { Y = top(qOff) } + o, p with { Y = top(pOff) } + o], o, along, p + o, paint);
            }
            var inward = (centre with { Y = spring } - (p + q) / 2).Normalized();
            m.Face([p - side, q - side, q + side, p + side], inward, along, p - side, paint);
        }
    }

    public static void Gateway(RaisedMesh m, Vector3 a, Vector3 b, float top, float floor, float halfWide, float passageM, float bandM, RaisedMesh.Paint paint)
    {
        float length = ((b - a) with { Y = 0 }).Length() / m.PerMetre;
        Run(m, a, b, top, top, _ => floor, halfWide, length, length - passageM, bandM, paint, true);
    }

    public static void Aqueduct(RaisedMesh m, Vector3[] world, Func<Vector3, float> ground, RaisedMesh.Paint stone)
    {
        float upm = m.PerMetre, total = 0;
        var at = new float[world.Length];
        for (int i = 1; i < world.Length; i++) at[i] = total += ((world[i] - world[i - 1]) with { Y = 0 }).Length();
        if (total <= 0) return;
        float from = ground(world[0]), to = ground(world[^1]);
        var deck = new float[world.Length];
        for (int i = 0; i < world.Length; i++)
            deck[i] = Mathf.Max(Mathf.Lerp(from, to, at[i] / total) + AqueductLiftM * upm, ground(world[i]) + (ChannelM + LeastOpenM) * upm);
        for (int i = 0; i + 1 < world.Length; i++)
            Run(m, world[i], world[i + 1], deck[i], deck[i + 1], ground, AqueductWideM / 2 * upm, AqueductBayM, AqueductPierM, ChannelM, stone, true);
    }

    readonly record struct Profile(Vector3 A, Vector3 B, Vector3 Flat, Vector3 Across, float Length, float LowA, float LowB, float Crown)
    {
        public float At(float x) => Humped(x, Length, LowA, LowB, Crown);

        public float Over(Vector3 p) => At(Mathf.Clamp(((p - A) with { Y = 0 }).Dot(Flat), 0, Length));
    }

    static Profile DeckOf(float upm, Vector3 centre, Vector3 axis, float spanM, Func<Vector3, float> ground, bool timber)
    {
        float half = (spanM / 2 + (timber ? BuiltShapes.TrestleLandM : AbutmentM)) * upm;
        var flat = (axis with { Y = 0 }).Normalized();
        Vector3 a = centre - flat * half, b = centre + flat * half;
        float lift = timber ? Mathf.Min(TrestleLiftM + spanM * TrestleRiseShare, MostTrestleRiseM) : Mathf.Min(BridgeLiftM + spanM * RiseShare, MostRiseM);
        return new Profile(a, b, flat, new Vector3(-flat.Z, 0, flat.X), 2 * half, ground(a) + BankM * upm, ground(b) + BankM * upm, Mathf.Max(ground(a), ground(b)) + lift * upm);
    }

    public static (float Floor, float Bed) Stood(float upm, Vector3 centre, Vector3 axis, float spanM, Func<Vector3, float> ground, bool timber, Vector3[] ring)
    {
        var deck = DeckOf(upm, centre, axis, spanM, ground, timber);
        float floor = float.PositiveInfinity, bed = float.PositiveInfinity;
        foreach (var p in ring)
        {
            floor = Mathf.Min(floor, deck.Over(p));
            bed = Mathf.Min(bed, ground(p));
        }
        return (floor, Mathf.Min(bed, floor) - (WaterDeepM + SinkM) * upm);
    }

    public static void Bridge(RaisedMesh m, Vector3 centre, Vector3 axis, float spanM, float wideM, Func<Vector3, float> ground, RaisedMesh.Paint stone)
    {
        float upm = m.PerMetre;
        var deck = DeckOf(upm, centre, axis, spanM, ground, false);
        float halfWide = wideM / 2 * upm, parapet = ParapetWideM / 2 * upm;
        Run(m, deck.A, deck.B, deck.At, DeckSteps, ground, halfWide, BridgeBayM, BridgePierM, BridgeDeckM, stone, true, WaterDeepM);
        var knots = Knots(deck.Length, Bays(deck.Length, BridgeBayM * upm), DeckSteps);
        foreach (int face in new[] { 1, -1 })
            Band(m, deck.A + deck.Across * (face * (halfWide - parapet)), deck.Flat, deck.Across * parapet, knots, deck.At, x => deck.At(x) + ParapetM * upm, stone);
    }

    public static void Trestle(RaisedMesh m, Vector3 centre, Vector3 axis, float spanM, float wideM, Func<Vector3, float> ground, RaisedMesh.Paint wood)
    {
        float upm = m.PerMetre;
        var deck = DeckOf(upm, centre, axis, spanM, ground, true);
        Vector3 a = deck.A, flat = deck.Flat, across = deck.Across;
        float length = deck.Length;
        float Deck(float x) => deck.At(x);
        float halfWide = wideM / 2 * upm, plank = PlankM * upm, cap = CapM * upm, pile = PileM / 2 * upm, rail = RailPostM / 2 * upm;
        int bays = Bays(length, TrestleBayM * upm), piles = Math.Max(2, (int)Math.Round(wideM / PileEveryM) + 1);
        var knots = Knots(length, bays, TrestleSteps);
        Band(m, a, flat, across * halfWide, knots, x => Deck(x) - plank, Deck, wood);
        for (int k = 1; k < bays; k++)
        {
            float x = length * k / bays, under = Deck(x) - plank;
            var at = a + flat * x;
            Prism(m, at - across * halfWide, at + across * halfWide, flat * (cap / 2), under - cap, under, under - cap, under, wood);
            for (int j = 0; j < piles; j++)
            {
                var foot = at + across * Mathf.Lerp(pile - halfWide, halfWide - pile, j / (float)(piles - 1));
                float bottom = ground(foot) - (WaterDeepM + SinkM) * upm;
                if (bottom < under - cap) Post(m, foot, flat, across, pile, bottom, under - cap, wood);
            }
        }
        foreach (int face in new[] { 1, -1 })
        {
            var edge = a + across * (face * (halfWide - rail));
            foreach (float x in knots) Post(m, edge + flat * x, flat, across, rail, Deck(x), Deck(x) + RailM * upm, wood);
            Band(m, edge, flat, across * (RailBarM / 2 * upm), knots, x => Deck(x) + (RailM - RailBarM) * upm, x => Deck(x) + RailM * upm, wood);
        }
    }

    static void Post(RaisedMesh m, Vector3 at, Vector3 along, Vector3 across, float half, float bottom, float top, RaisedMesh.Paint paint)
    {
        Vector3 x = along * half, z = across * half;
        RaisedRoofs.Block(m, [at - x - z, at + x - z, at + x + z, at - x + z], bottom, top, paint);
    }

    public static void Drawbridge(RaisedMesh m, Vector3 centre, Vector3 axis, float spanM, Func<Vector3, float> ground, RaisedMesh.Paint wood, RaisedMesh.Paint iron)
    {
        float upm = m.PerMetre, half = spanM / 2 * upm;
        var flat = (axis with { Y = 0 }).Normalized();
        Vector3 a = centre - flat * half, b = centre + flat * half, side = new Vector3(-flat.Z, 0, flat.X) * (PlankWideM / 2 * upm);
        float deckA = ground(a) + PlankLiftM * upm, deckB = ground(b) + PlankLiftM * upm;
        Prism(m, a, b, side, deckA - PlankM * upm, deckA, deckB - PlankM * upm, deckB, wood);
        foreach (int face in new[] { 1, -1 })
        {
            var post = a + side * face * 1.1f;
            var x = flat * (PostM / 2 * upm);
            var z = side.Normalized() * (PostM / 2 * upm);
            RaisedRoofs.Block(m, [post - x - z, post + x - z, post + x + z, post - x + z], ground(post) - SinkM * upm, ground(post) + PostHighM * upm, wood);
            var chain = side * face * 1.02f;
            Prism(m, b + chain, a + chain + Vector3.Up * ((PostHighM - PlankLiftM) * upm), z * 0.2f, deckB, deckB + 0.06f * upm, deckA + (PostHighM - PlankLiftM) * upm,
                deckA + (PostHighM - PlankLiftM + 0.06f) * upm, iron);
        }
    }
}
