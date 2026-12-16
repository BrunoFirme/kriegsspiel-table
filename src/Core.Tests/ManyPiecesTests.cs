using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Core.Tests;

public class ManyPiecesTests
{
    const string U = Layers.Umpire, Scratch = "scratch:red";
    const int Tables = 240, Passes = 3, LongRun = 64;

    [Fact]
    public void Pieces_put_on_taken_off_and_hooked_up_in_one_batch_end_as_they_would_one_command_at_a_time()
    {
        int longRuns = 0, refusedRuns = 0, takenBack = 0;
        for (int seed = 1; seed <= Tables; seed++)
        {
            var rng = new Random(seed);
            bool tidy = seed % 3 != 0;
            var start = Table(rng, tidy);
            var steps = new Maker(rng, start.DeepClone(), Pick(rng, 0, 0, 40, 150, 400), tidy).Steps();
            if (steps.Sum(Leaves) >= LongRun) longRuns++;
            int passes = Same(start, steps, $"table {seed}");
            if (passes < Passes) refusedRuns++;
            takenBack += Math.Max(0, passes - 1);
        }
        Assert.True(longRuns > Tables / 2, $"only {longRuns} of {Tables} tables had a long run of changes");
        Assert.True(refusedRuns > Tables / 8, $"only {refusedRuns} of {Tables} batches were refused part way");
        Assert.True(takenBack > Tables / 2, $"only {takenBack} batches were taken back or made again");
    }

    static int Same(GameState start, List<Command> steps, string what)
    {
        var one = start.DeepClone();
        var many = start.DeepClone();
        Command? next = new Batch { Items = steps };
        for (int pass = 0; pass < Passes && next != null; pass++)
        {
            var backs = new List<Command>();
            string? refused = OneAtATime(one, Json.Clone(next), backs, out var backOne);
            if (refused != null)
                for (int i = backs.Count - 1; i >= 0; i--) StateMachine.Apply(one, backs[i], out _);
            string? refusedMany = StateMachine.Apply(many, Json.Clone(next), out var backMany);
            Assert.True(refused == refusedMany, $"{what}, pass {pass}: one at a time said {refused ?? "yes"}, the batch said {refusedMany ?? "yes"}");
            Assert.True(Json.Serialize(one) == Json.Serialize(many), $"{what}, pass {pass}: the batch left another table than one command at a time");
            if (refused != null) return pass;
            Assert.True(Json.Serialize(backOne) == Json.Serialize(backMany), $"{what}, pass {pass}: the batch is taken back another way than one command at a time");
            next = backMany;
        }
        return Passes;
    }

    const int PutBack = 4000, Front = 40;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Thousands_put_back_near_the_front_and_taken_off_in_one_batch_stand_in_the_order_they_would_one_at_a_time(int seed)
    {
        var rng = new Random(seed);
        var start = Crowded();
        var names = start.Layer(U).Select(p => p.Id).ToList();
        var steps = new List<Command>();
        for (int i = 0; i < PutBack; i++)
        {
            bool off = names.Count > 0 && rng.Next(seed + 2) == 0;
            int at = rng.Next(off ? names.Count : Math.Min(names.Count, Front) + 1);
            if (off) steps.Add(new DeletePiece { Layer = U, Id = names[seed == 3 ? 0 : at] });
            else steps.Add(new RestorePiece { Layer = U, Piece = new PieceInstance { Id = "back" + i, Def = "d", Pos = new Vec2(i, 3) }, Index = at });
            if (off) names.RemoveAt(seed == 3 ? 0 : at);
            else names.Insert(at, "back" + i);
        }
        Assert.Equal(Passes, Same(start, steps, $"front {seed}"));
        var g = start.DeepClone();
        Assert.Null(StateMachine.Apply(g, new Batch { Items = steps }, out _));
        Assert.Equal(names, g.Layer(U).Select(p => p.Id));
    }

    static int Leaves(Command? c) => c is Batch b ? b.Items.Sum(Leaves) : 1;

    static string? OneAtATime(GameState g, Command c, List<Command> leafBacks, out Command? back)
    {
        back = null;
        if (c is not Batch b)
        {
            string? refused = StateMachine.Apply(g, c, out back);
            if (refused == null && back != null) leafBacks.Add(back);
            return refused;
        }
        var backs = new List<Command>();
        foreach (var item in b.Items)
        {
            if (OneAtATime(g, item, leafBacks, out var itemBack) is { } refused) return refused;
            if (itemBack != null) backs.Add(itemBack);
        }
        backs.Reverse();
        back = backs.Count > 0 ? new Batch { Items = backs } : null;
        return null;
    }

    static int Pick(Random rng, params int[] of) => of[rng.Next(of.Length)];

    static GameState Table(Random rng, bool tidy)
    {
        var g = new GameState();
        Fill(rng, g, U, Pick(rng, 0, 1, 5, 40, 70, 200, 600), tidy);
        Fill(rng, g, Scratch, Pick(rng, 0, 0, 3, 70), tidy);
        if (!tidy && rng.Next(6) == 0 && g.Layer(U).Count > 2) g.Layer(U)[^1].Id = g.Layer(U)[0].Id;
        g.EnsureNextId();
        return g;
    }

    static void Fill(Random rng, GameState g, string layer, int count, bool tidy)
    {
        if (count == 0 && rng.Next(2) == 0) return;
        var pieces = g.Layer(layer);
        for (int i = 0; i < count; i++)
        {
            var p = new PieceInstance { Id = rng.Next(3) == 0 ? $"p-{i + 1:D6}" : $"{layer[0]}{i}", Def = "d", Pos = Place(rng, pieces) };
            if (i > 0 && rng.Next(6) == 0) Hook(rng, pieces, p, tidy);
            if (i > 0 && !tidy && rng.Next(20) == 0) p.Ready = new ReadyPiece { Id = pieces[rng.Next(pieces.Count)].Id };
            if (p.Ready != null && rng.Next(3) == 0) p.Stowed = new() { new PieceInstance { Id = p.Ready.Id } };
            pieces.Add(p);
        }
    }

    static void Hook(Random rng, List<PieceInstance> pieces, PieceInstance p, bool tidy)
    {
        for (int n = rng.Next(1, 4); n > 0; n--)
        {
            int kind = tidy ? 3 : rng.Next(20);
            string child = kind == 0 ? "nobody" : kind == 1 ? p.Id : pieces[rng.Next(pieces.Count)].Id;
            if (tidy && pieces.Append(p).Any(o => o.Attached.Contains(child) || child == p.Id)) continue;
            p.Attached.Add(child);
            if (kind == 2) p.Attached.Add(child);
        }
    }

    static Vec2 Place(Random rng, List<PieceInstance> pieces)
    {
        int kind = rng.Next(10);
        if (pieces.Count > 0 && kind < 4) return pieces[rng.Next(pieces.Count)].Pos;
        if (pieces.Count > 0 && kind < 7)
        {
            double turn = rng.NextDouble() * Math.Tau, far = Pick(rng, 4, 9, 11, 30) / 1000.0;
            return pieces[rng.Next(pieces.Count)].Pos + new Vec2(Math.Cos(turn) * far, Math.Sin(turn) * far);
        }
        if (kind == 7) return new Vec2(rng.Next(-3, 4), rng.Next(-3, 4));
        if (kind == 8 && rng.Next(8) == 0) return new Vec2(rng.Next(2) == 0 ? double.MaxValue : -1e18, 1e300);
        return new Vec2(rng.NextDouble() * 8 - 4, rng.NextDouble() * 8 - 4);
    }

    sealed class Maker(Random rng, GameState plan, int othersOneIn, bool tidy)
    {
        int _made;

        public List<Command> Steps()
        {
            int wanted = Pick(rng, 1, 2, 3) switch { 1 => rng.Next(1, 60), 2 => rng.Next(64, 220), _ => rng.Next(220, 700) };
            int wrongAt = rng.Next(3) == 0 ? rng.Next(wanted) : -1;
            var steps = new List<Command>();
            while (steps.Count < wanted)
            {
                bool wrong = steps.Count == wrongAt;
                var step = rng.Next(25) == 0 && !wrong ? Several() : Tried(wrong);
                if (step != null) steps.Add(step);
            }
            return steps;
        }

        Command? Several()
        {
            var inner = new List<Command>();
            for (int n = rng.Next(1, 6); n > 0; n--)
                if (Tried(false) is { } step) inner.Add(step);
            return inner.Count > 0 ? new Batch { Items = inner } : null;
        }

        Command? Tried(bool wrong)
        {
            var step = Step(rng.Next(5) == 0 ? Scratch : U, wrong);
            if (step == null) return null;
            var sent = Json.Clone(step);
            long nextId = plan.NextId;
            bool refused = StateMachine.Apply(plan, step, out _) != null;
            if (refused) plan.NextId = nextId;
            return refused == wrong ? sent : null;
        }

        Command? Step(string layer, bool wrong)
        {
            var pieces = plan.Layers.GetValueOrDefault(layer) ?? new();
            string? some = pieces.Count > 0 ? pieces[rng.Next(pieces.Count)].Id : null;
            string? other = pieces.Count > 0 ? pieces[rng.Next(pieces.Count)].Id : null;
            string fresh = $"n{_made++}";
            int roll = othersOneIn > 0 && rng.Next(othersOneIn) == 0 ? 100 + rng.Next(2) : rng.Next(100);
            switch (roll)
            {
                case < 20:
                    return new SpawnPiece { Layer = layer, Id = wrong ? some : rng.Next(3) == 0 ? "" : fresh, Def = "d", Pos = Place(rng, pieces), Y = rng.Next(3) };
                case < 45:
                    return Restored(layer, pieces, wrong ? rng.Next(2) == 0 ? "" : some ?? "" : fresh, some);
                case < 70:
                    return wrong || some != null ? new DeletePiece { Layer = layer, Id = wrong ? "nobody" : some! } : null;
                case < 88:
                    if (wrong) return new Attach { Layer = layer, Parent = some ?? "nobody", Child = rng.Next(2) == 0 ? "nobody" : some ?? "nobody" };
                    return some != null && other != null ? new Attach { Layer = layer, Parent = some, Child = other } : null;
                case < 100:
                    var held = pieces.SelectMany(p => p.Attached).ToList();
                    if (wrong) return new Detach { Layer = layer, Child = "nowhere" };
                    return held.Count > 0 ? new Detach { Layer = layer, Child = held[rng.Next(held.Count)] } : null;
                case 100:
                    return wrong || some != null ? new MovePiece { Layer = layer, Id = wrong ? "nobody" : some!, Pos = Place(rng, pieces) } : null;
                default:
                    return wrong || some != null ? new SetLabel { Layer = layer, Id = wrong ? "nobody" : some!, Value = fresh } : null;
            }
        }

        RestorePiece Restored(string layer, List<PieceInstance> pieces, string id, string? some)
        {
            var piece = new PieceInstance { Id = id, Def = "d", Pos = Place(rng, pieces) };
            if (pieces.Count > 0 && rng.Next(8) == 0) Hook(rng, pieces, piece, tidy);
            if (some != null && !tidy && rng.Next(12) == 0) piece.Ready = new ReadyPiece { Id = some };
            return new RestorePiece { Layer = layer, Piece = piece, Index = Pick(rng, 0, 1, 2, 3, 4) switch { 0 => null, 1 => -1, 2 => pieces.Count + 5, _ => rng.Next(pieces.Count + 1) } };
        }
    }

    const int Crowd = 300;

    static GameState Crowded()
    {
        var g = new GameState();
        g.Layers[U] = Enumerable.Range(0, Crowd).Select(i => new PieceInstance { Id = "c" + i, Def = "d", Pos = new Vec2(100 + i, 0) }).ToList();
        return g;
    }

    static IEnumerable<Command> Spawned(int count) => Enumerable.Range(0, count).Select(i => (Command)new SpawnPiece { Layer = U, Id = "far" + i, Def = "d", Pos = new Vec2(-500 - i, 40) });

    [Theory]
    [InlineData(0, 0, 0.004, 0, 1, 2)]
    [InlineData(0, 0, 0.012, 0, 1, 0)]
    [InlineData(0.998, 0, 1.003, 0, 1, 2)]
    [InlineData(-0.003, -0.003, 0.003, 0.003, 1, 2)]
    [InlineData(-0.003, 2, 0.008, 2, 1, 0)]
    [InlineData(6, -0.999, 6, -1.005, 1, 2)]
    [InlineData(1e15, 0, 1e15, 0, 1, 2)]
    [InlineData(1e300, 5, 1e300, 5, 1, 2)]
    [InlineData(double.NaN, 0, double.NaN, 0, 0, 0)]
    [InlineData(double.PositiveInfinity, 0, double.PositiveInfinity, 0, 0, 0)]
    public void A_piece_set_down_counts_the_pieces_it_lands_on_late_in_a_long_batch_as_alone(double x, double z, double onX, double onZ, int second, int third)
    {
        foreach (bool together in new[] { false, true })
        {
            var g = Crowded();
            var last = new[] { ("first", x, z), ("second", x, z), ("third", onX, onZ) }.Select(s => (Command)new SpawnPiece { Layer = U, Id = s.Item1, Def = "d", Pos = new Vec2(s.Item2, s.Item3) });
            var steps = Spawned(Crowd).Concat(last).ToList();
            if (together) Assert.Null(StateMachine.Apply(g, new Batch { Items = steps }, out _));
            else Assert.All(steps, s => Assert.Null(StateMachine.Apply(g, s, out _)));
            Assert.Equal((0, second, third), (g.Find(U, "first")!.Stack, g.Find(U, "second")!.Stack, g.Find(U, "third")!.Stack));
        }
    }

    [Fact]
    public void Pieces_deleted_in_a_long_batch_let_go_of_their_carriers_and_come_back_hooked_where_they_stood()
    {
        var g = Crowded();
        var pieces = g.Layer(U);
        for (int i = 0; i < Crowd; i += 3) pieces[i].Attached.Add("c" + (i + 1));
        var before = pieces.Select(p => p.Id).ToList();
        var gone = Enumerable.Range(0, Crowd).Where(i => i % 3 != 0).Reverse().Select(i => (Command)new DeletePiece { Layer = U, Id = "c" + i }).ToList();
        Assert.Null(StateMachine.Apply(g, new Batch { Items = gone }, out var back));
        Assert.Equal(Crowd / 3, pieces.Count);
        Assert.All(pieces, p => Assert.Empty(p.Attached));
        Assert.Null(StateMachine.Apply(g, back!, out var again));
        Assert.Equal(before, pieces.Select(p => p.Id));
        Assert.All(Enumerable.Range(0, Crowd / 3), i => Assert.Equal(new[] { "c" + (3 * i + 1) }, pieces[3 * i].Attached));
        Assert.Null(StateMachine.Apply(g, again!, out _));
        Assert.Equal(Crowd / 3, pieces.Count);
    }

    [Fact]
    public void A_long_batch_refused_at_its_last_step_leaves_every_piece_where_it_was()
    {
        var g = Crowded();
        var before = Json.Serialize(g.Layers);
        var steps = Spawned(Crowd).Concat(Enumerable.Range(0, Crowd).Select(i => (Command)new DeletePiece { Layer = U, Id = "c" + i })).Append(new DeletePiece { Layer = U, Id = "nobody" }).ToList();
        Assert.Equal("no such piece", StateMachine.Apply(g, new Batch { Items = steps }, out _));
        Assert.Equal(before, Json.Serialize(g.Layers));
    }

    [Fact]
    public void A_piece_put_on_in_a_long_batch_is_found_by_the_steps_after_it_and_one_taken_off_is_not()
    {
        var g = Crowded();
        var steps = Spawned(Crowd).ToList();
        steps.Add(new Attach { Layer = U, Parent = "far1", Child = "far2" });
        steps.Add(new DeletePiece { Layer = U, Id = "far3" });
        steps.Add(new SetLabel { Layer = U, Id = "far7", Value = "found" });
        steps.Add(new MovePiece { Layer = U, Id = "far4", Pos = new Vec2(1, 1) });
        steps.Add(new Attach { Layer = U, Parent = "far5", Child = "far6" });
        Assert.Null(StateMachine.Apply(g, new Batch { Items = steps }, out _));
        Assert.Equal("found", g.Find(U, "far7")!.Label);
        Assert.Equal(new[] { "far2" }, g.Find(U, "far1")!.Attached);
        Assert.Equal(new[] { "far6" }, g.Find(U, "far5")!.Attached);
        Assert.Null(g.Find(U, "far3"));
        Assert.Equal(new Vec2(1, 1), g.Find(U, "far4")!.Pos);
        Assert.Equal(2 * Crowd - 1, g.Layer(U).Count);
        steps.Add(new SetLabel { Layer = U, Id = "far3", Value = "lost" });
        Assert.Equal("no such piece", StateMachine.Apply(Crowded(), new Batch { Items = steps }, out _));
    }

    const int Host = 60_000;

    [Fact]
    [Trait("Category", "Timing")]
    public void Sixty_thousand_pieces_are_pasted_deleted_and_brought_back_among_as_many_in_a_moment()
    {
        var g = new GameState();
        g.Layers[U] = Enumerable.Range(0, Host).Select(i => new PieceInstance { Id = "p" + i, Def = "d", Pos = new Vec2(i % 300, i / 300) }).ToList();
        for (int i = 0; i < Host; i += 50) g.Layers[U][i].Attached.Add("p" + (i + 1));
        static Batch Each(Func<int, Command> step) => new() { Items = Enumerable.Range(0, Host).Select(step).ToList() };
        var paste = Each(i => new RestorePiece { Layer = U, Piece = new PieceInstance { Id = "q" + i, Def = "d", Pos = new Vec2(i % 300, 400 + i / 300) } });
        var delete = Each(i => new DeletePiece { Layer = U, Id = "p" + i });
        var spawn = Each(i => new SpawnPiece { Layer = U, Id = "s" + i, Def = "d", Pos = new Vec2(i % 300, 900 + i / 300) });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(StateMachine.Apply(g, paste, out var unpaste));
        Assert.Null(StateMachine.Apply(g, delete, out var undelete));
        Assert.Null(StateMachine.Apply(g, undelete!, out _));
        Assert.Null(StateMachine.Apply(g, unpaste!, out _));
        Assert.Null(StateMachine.Apply(g, spawn, out _));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{Host} pieces pasted, deleted, brought back and set down took {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(2 * Host, g.Layer(U).Count);
        Assert.Equal("p0", g.Layer(U)[0].Id);
        Assert.Equal(new[] { "p1" }, g.Layer(U)[0].Attached);
    }
}
