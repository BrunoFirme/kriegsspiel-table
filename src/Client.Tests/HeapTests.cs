using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Tests;

public class HeapTests
{
    const string U = Layers.Umpire;
    const double Seen = 0.02, Struck = 0.4;

    enum Way { Carried, Nudged, Turned, Sized, Deleted, Tilted, Thrown, Pasted }

    readonly record struct Gesture(Way Way, List<string> Taken, Vec2 By, double Turn, double Grow);

    sealed class Heap
    {
        public readonly List<FakePiece> Pieces = new();
        readonly GameState _state = new();
        public readonly Footing<FakePiece> Footing;
        public string Sent = "";
        readonly Falling<FakePiece> _falls;

        public Heap(IEnumerable<FakePiece> pieces)
        {
            Footing = new Footing<FakePiece>(Around, _ => false);
            _falls = new Falling<FakePiece>(Footing, Around, Node, _ => true, () => Pieces.Where(p => p.Piece.Y > 0));
            foreach (var p in pieces) Add(p);
        }

        public Heap Without(string? id)
        {
            var kept = new Heap(Pieces.Where(p => p.Piece.Id != id).Select(p => p.Copy()));
            foreach (var p in kept.Pieces) p.Piece.Attached.RemoveAll(c => c == id);
            return kept;
        }

        IEnumerable<FakePiece> Around(Vec2 at, double reach) => Pieces.Where(p => (p.Piece.Pos - at).Length <= reach + p.SurfaceReach + 0.01);

        FakePiece? Node(string layer, string id) => Pieces.FirstOrDefault(p => p.Piece.Id == id);

        public void Add(FakePiece p)
        {
            _state.Layer(U).Add(p.Piece);
            Pieces.Add(p);
        }

        void Do(List<Command> items)
        {
            var sent = _falls.With(new Batch { Items = items });
            Sent = HandLayouts.Describe(((Batch)sent).Items);
            Assert.Null(StateMachine.Apply(_state, sent, out _));
            foreach (var p in Pieces.ToList())
                if (_state.Find(U, p.Piece.Id) is { } now) p.Piece = now;
                else Pieces.Remove(p);
        }

        public Dictionary<string, double> Hanging()
        {
            var attached = Pieces.SelectMany(p => p.Piece.Attached).ToHashSet();
            var found = new Dictionary<string, double>();
            foreach (var p in Pieces.Where(p => p.Piece.Y > 0 && !attached.Contains(p.Piece.Id)))
                if (p.Piece.Y - Footing.Settled(p, p.Piece.Pos, p.Piece.RotDeg, p.Piece.Y, []) is var off and > Seen) found[p.Piece.Id] = off;
            return found;
        }

        List<HeldPiece<FakePiece>> Held(IEnumerable<FakePiece> taken, bool riders)
        {
            var held = taken.Select(Of).ToList();
            Riders.Seat(held, Footing);
            if (riders)
            {
                var by = held.ToDictionary(h => h.Node);
                foreach (var (n, on) in Riders.With(held.ConvertAll(h => h.Node), Footing, _ => Pieces, Node, _ => true, stacked: true))
                {
                    var h = Of(n);
                    (h.Parent, h.Lift) = (by[on], (float)Math.Max(0, Footing.Own(n) - Footing.Own(on)));
                    held.Add(by[n] = h);
                }
            }
            Riders.Join(held, Footing);
            return held;
        }

        static HeldPiece<FakePiece> Of(FakePiece p) => new() { Node = p, Layer = p.Layer, Id = p.Piece.Id, Offset = p.Piece.Pos, Rot = p.Piece.RotDeg };

        public void Make(Gesture g)
        {
            var taken = Pieces.Where(p => g.Taken.Contains(p.Piece.Id)).ToList();
            if (g.Way == Way.Deleted) Do(taken.ConvertAll(p => (Command)new DeletePiece { Layer = U, Id = p.Piece.Id }));
            else if (g.Way == Way.Carried)
            {
                var held = Held(taken, riders: true);
                var landing = new Landing<FakePiece>(Footing, held, g.By, 64);
                Do(Landing<FakePiece>.ParentsFirst(held.ConvertAll(h => (h.Node, landing.Move(h))), _state.Layer(U)));
            }
            else if (g.Way == Way.Tilted) Do(taken.ConvertAll(p => (Command)new TiltPiece { Layer = U, Id = p.Piece.Id, X = p.Piece.HasTilt ? 0 : g.Turn }));
            else if (g.Way == Way.Thrown)
            {
                var held = Held(taken, riders: true);
                var thrown = held.ConvertAll(h => new Thrown<FakePiece>(h.Node, h.Offset + g.By, h.Rot, Footing.Own(h.Node), h));
                var struck = Pieces.Where(p => held.All(h => h.Node != p) && p.Piece.Pos.X % 1 < Struck && (p.Piece.Pos - thrown[0].Pos).Length < 1.5).Take(2).ToList();
                thrown.AddRange(struck.ConvertAll(p => new Thrown<FakePiece>(p, p.Piece.Pos + new Vec2(g.By.X * 0.2, g.By.Z * 0.2), p.Piece.RotDeg + 5, Footing.Own(p), Struck: true)));
                var riding = Riders.With(thrown.ConvertAll(t => t.Node), Footing, _ => Pieces, Node, _ => true, stacked: true).Select(r => r.Piece);
                Do(Landing<FakePiece>.ParentsFirst(ThrowLanding.Land(Footing, thrown, riding), _state.Layer(U)));
            }
            else if (g.Way == Way.Pasted) Paste(taken, g.By);
            else Do(InPlace(taken, g));
        }

        void Paste(List<FakePiece> taken, Vec2 by)
        {
            var held = Held(taken, riders: false)
                .ConvertAll(h => (From: h, To: new HeldPiece<FakePiece> { Node = h.Node.Copy(), Layer = h.Layer, Id = "c" + _copies++, Offset = h.Offset, Rot = h.Rot, Lift = h.Lift }));
            var copy = held.ToDictionary(h => h.From, h => h.To);
            foreach (var (from, to) in held)
            {
                (to.Node.Piece.Id, to.Parent, to.Lead) = (to.Id, from.Parent is { } parent ? copy[parent] : null, from.Lead is { } lead ? copy[lead] : null);
                foreach (var (on, lift) in from.Stands) to.Stands.Add((copy[on], lift));
                to.Node.Piece.Attached = from.Node.Piece.Attached.Select(id => copy.Values.FirstOrDefault(c => held.Any(h => h.To == c && h.From.Id == id))?.Id).OfType<string>().ToList();
            }
            var landing = new Landing<FakePiece, FakePiece>(Footing, held.ConvertAll(h => h.To), by, 0, []);
            foreach (var (to, m) in held.Select(h => (h.To, landing.Move(h.To))).ToList())
            {
                (to.Node.Piece.Pos, to.Node.Piece.Y) = (m.Pos, m.Y);
                Add(to.Node);
            }
        }

        int _copies;

        List<Command> InPlace(List<FakePiece> taken, Gesture g)
        {
            var standing = Held(taken, riders: false);
            var middle = new Vec2(taken.Average(p => p.Piece.Pos.X), taken.Average(p => p.Piece.Pos.Z));
            foreach (var h in standing)
            {
                h.Offset = g.Way == Way.Nudged ? h.Offset + g.By : Riders.Along(h.Offset, middle, middle, g.Turn);
                if (g.Way == Way.Sized) h.Offset = middle + new Vec2((h.Offset.X - middle.X) * g.Grow, (h.Offset.Z - middle.Z) * g.Grow);
                h.Rot += g.Turn;
            }
            var moving = taken.ToHashSet();
            moving.UnionWith(Riders.With(taken, Footing, _ => Pieces, Node, _ => true, stacked: true).Select(r => r.Piece));
            SetScale Grown(FakePiece p) => new() { Layer = U, Id = p.Piece.Id, Scale = p.Piece.Scale * g.Grow };
            var landing = new Landing<FakePiece, ITablePiece>(Footing, Riders.As(standing, p => g.Way == Way.Sized ? Reshaped.Sized(p, Grown(p)) : p), default, 0, moving);
            var parents = PieceTree.Parents(_state.Layer(U));
            var cmds = new List<Command>();
            foreach (var h in standing.OrderBy(h => PieceTree.Depth(parents, h.Id)))
            {
                cmds.Add(landing.Move(h.Layer, h.Id));
                if (g.Way == Way.Sized) cmds.Add(Grown(h.Node));
            }
            return cmds;
        }
    }

    static Heap Heaped(Random rng, int count)
    {
        var heap = new Heap([]);
        (float W, float D, float T)[] sizes = [(2, 1.25f, 0.2f), (1.3f, 1.3f, 0.2f), (1.4f, 0.9f, 0.14f), (2.6f, 1.6f, 0.26f)];
        for (int i = 0; i < count; i++)
        {
            var (w, d, t) = sizes[rng.Next(sizes.Length)];
            var p = new FakePiece("p" + i, 0, 0, w, d, rot: rng.Next(360), thickness: t);
            (p.Piece.Pos, p.Piece.Y) = heap.Footing.Rest(p, new Vec2(rng.NextDouble() * 5, rng.NextDouble() * 5), p.Piece.RotDeg, []);
            heap.Add(p);
            if (rng.Next(8) == 0 && heap.Pieces.FirstOrDefault(u => heap.Footing.RestsOn(p, u)) is { } on) on.Piece.Attached.Add(p.Piece.Id);
        }
        return heap;
    }

    static Gesture Next(Random rng, Heap heap)
    {
        var lead = heap.Pieces[rng.Next(heap.Pieces.Count)];
        var near = heap.Pieces.Where(p => (p.Piece.Pos - lead.Piece.Pos).Length < 1.2).ToList();
        var taken = rng.Next(4) switch
        {
            0 => [lead],
            1 => near,
            2 => near.Where(_ => rng.Next(2) == 0).ToList(),
            _ => near.OrderByDescending(p => p.Piece.Y).Take(1 + rng.Next(3)).ToList(),
        };
        if (taken.Count == 0) taken = [lead];
        var way = (Way)rng.Next(8);
        var by = new Vec2(rng.NextDouble() * 5 - 2.5, rng.NextDouble() * 5 - 2.5);
        double turn = way is Way.Turned or Way.Tilted ? rng.Next(-90, 90) : 0, grow = way != Way.Sized ? 1 : rng.Next(2) == 0 ? 1.3 : 0.7;
        return new Gesture(way, taken.ConvertAll(p => p.Piece.Id), by, turn, grow);
    }

    static Dictionary<string, double> LeftHanging(Heap start, Gesture g)
    {
        var heap = start.Without(null);
        var before = heap.Hanging();
        heap.Make(g);
        return heap.Hanging().Where(x => !before.TryGetValue(x.Key, out var was) || x.Value - was > Seen).ToDictionary();
    }

    static (Heap, Gesture) Smallest(Heap heap, Gesture g)
    {
        for (int i = heap.Pieces.Count - 1; i >= 0; i--)
        {
            var id = heap.Pieces[i].Piece.Id;
            var fewer = g with { Taken = g.Taken.Where(t => t != id).ToList() };
            if (fewer.Taken.Count == 0) continue;
            if (heap.Without(id) is var less && LeftHanging(less, fewer).Count > 0) (heap, g) = (less, fewer);
        }
        return (heap, g);
    }

    static string Told(Heap heap, Gesture g, int seed)
    {
        var after = heap.Without(null);
        after.Make(g);
        var hung = LeftHanging(heap, g);
        var added = after.Pieces.Where(a => heap.Pieces.All(p => p.Piece.Id != a.Piece.Id)).Select(a => FormattableString.Invariant($"  +{a.Piece.Id} {a.Footprint.X:0.00}x{a.Footprint.Y:0.00}x{a.Thickness:0.00} at {a.Piece.Pos.X:0.00},{a.Piece.Pos.Z:0.00} rot {a.Piece.RotDeg:0} y {a.Piece.Y:0.000} tilt {a.Piece.TiltX}{(hung.TryGetValue(a.Piece.Id, out var off) ? $" HANGS {off:0.000}" : "")}"));
        var lines = heap.Pieces.OrderBy(p => p.Piece.Y).Select(p =>
        {
            var to = after.Pieces.FirstOrDefault(a => a.Piece.Id == p.Piece.Id);
            return FormattableString.Invariant($"  {(g.Taken.Contains(p.Piece.Id) ? "*" : " ")}{p.Piece.Id} {p.Footprint.X:0.00}x{p.Footprint.Y:0.00}x{p.Thickness:0.00} at {p.Piece.Pos.X:0.00},{p.Piece.Pos.Z:0.00} rot {p.Piece.RotDeg:0} y {p.Piece.Y:0.000}{(p.Piece.HasTilt ? $" tilt {p.Piece.TiltX}" : "")}{(p.Piece.Attached.Count > 0 ? " carries " + string.Join(",", p.Piece.Attached) : "")}")
                + (to == null ? " -> gone" : FormattableString.Invariant($" -> {to.Piece.Pos.X:0.00},{to.Piece.Pos.Z:0.00} rot {to.Piece.RotDeg:0} y {to.Piece.Y:0.000}{(hung.TryGetValue(p.Piece.Id, out var off) ? $" HANGS {off:0.000}" : "")}"));
        });
        return FormattableString.Invariant($"seed {seed}: {g.Way} by {g.By.X:0.00},{g.By.Z:0.00} turn {g.Turn} grow {g.Grow}\n") + string.Join("\n", lines.Concat(added)) + "\n    " + after.Sent.Replace("\n", "\n    ");
    }

    const int BesideOtherTests = 2;

    [Fact]
    public void Nothing_is_left_in_the_air_whatever_is_done_to_a_heap()
    {
        var asked = Environment.GetEnvironmentVariable("KT_HEAPS");
        int seeds = int.Parse(asked ?? "40");
        var share = new ParallelOptions { MaxDegreeOfParallelism = asked == null ? BesideOtherTests : Environment.ProcessorCount };
        var wrong = new System.Collections.Concurrent.ConcurrentBag<(Way Way, string Told)>();
        var ways = new System.Collections.Concurrent.ConcurrentDictionary<Way, int>();
        Parallel.For(0, seeds, share, seed =>
        {
            var rng = new Random(seed);
            var heap = Heaped(rng, 12 + rng.Next(20));
            for (int i = 0; i < 12 && heap.Pieces.Count > 4; i++)
            {
                var g = Next(rng, heap);
                ways.AddOrUpdate(g.Way, 1, (_, n) => n + 1);
                if (LeftHanging(heap, g).Count > 0)
                {
                    var (least, how) = Smallest(heap, g);
                    wrong.Add((g.Way, Told(least, how, seed)));
                }
                heap.Make(g);
            }
        });
        Assert.True(wrong.IsEmpty, $"{wrong.Count} of {ways.Values.Sum()} left something in the air; {string.Join(", ", ways.OrderBy(w => w.Key).Select(w => $"{w.Key} {wrong.Count(x => x.Way == w.Key)}/{w.Value}"))}\n{string.Join("\n", wrong.GroupBy(x => x.Way).SelectMany(w => w.OrderBy(x => x.Told.Length).Take(3)).Select(x => x.Told).OrderBy(x => x.Length).Take(int.Parse(Environment.GetEnvironmentVariable("KT_SHOWN") ?? "8")))}");
    }
}
