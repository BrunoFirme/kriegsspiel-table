using System.Diagnostics;
using KTable.Core.Model;
using KTable.Core.Protocol;
using Xunit.Abstractions;

namespace KTable.Server.Tests;

public class ManyPiecesServerTests(ITestOutputHelper output)
{
    const string U = Layers.Umpire;
    const int Pasted = 40, Host = 30_000;

    [Fact]
    public void Pieces_pasted_in_a_long_batch_keep_a_free_name_and_get_a_new_one_where_theirs_is_taken()
    {
        using var t = new Table();
        t.Ok(Table.Ump, new Batch { Items = Enumerable.Range(0, Pasted).Select(i => (Command)new SpawnPiece { Layer = U, Id = "here" + i, Def = "inf", Pos = new(i, 3) }).ToList() });
        var before = t.Server.State.Layer(U).Select(p => p.Id).ToList();
        var paste = new Batch();
        for (int i = 0; i < Pasted; i++)
        {
            paste.Items.Add(new RestorePiece { Layer = U, Piece = new PieceInstance { Id = i % 2 == 0 ? "here" + i : "free" + i, Def = "inf", Pos = new(i, 9) } });
            paste.Items.Add(new SpawnPiece { Layer = U, Id = i % 2 == 0 ? "more" + i : "here" + i, Def = "inf", Pos = new(i, 12) });
        }
        t.Ok(Table.Ump, paste);
        var after = t.Server.State.Layer(U);
        Assert.Equal(before, after.Take(before.Count).Select(p => p.Id));
        Assert.Equal(before.Count + 2 * Pasted, after.Select(p => p.Id).Distinct().Count());
        var came = after.Skip(before.Count).ToList();
        Assert.All(Enumerable.Range(0, Pasted), i => Assert.Equal(3, t.Server.State.Find(U, "here" + i)!.Pos.Z));
        Assert.All(Enumerable.Range(0, Pasted).Where(i => i % 2 == 1), i => Assert.Equal(9, t.Server.State.Find(U, "free" + i)!.Pos.Z));
        Assert.All(Enumerable.Range(0, Pasted).Where(i => i % 2 == 0), i => Assert.Equal(12, t.Server.State.Find(U, "more" + i)!.Pos.Z));
        Assert.Equal(Pasted, came.Count(p => p.Id.StartsWith("p-", StringComparison.Ordinal)));
    }

    static IEnumerable<Command> Flat(IEnumerable<Command> log) => log.SelectMany(c => c is Batch b ? Flat(b.Items) : new[] { c });

    static List<string> Said(Table t, string ending) => Flat(t.Server.Log).OfType<Say>().Select(s => s.Text).Where(s => s.EndsWith(ending, StringComparison.Ordinal)).ToList();

    static string Many(int i) => "many" + i;

    static long BatchOf<T>(Table t) where T : Command => t.Server.Log.Last(c => c is Batch b && b.Items.Any(i => i is T)).Seq;

    static Batch Each(int count, Func<int, Command> step) => new() { Items = Enumerable.Range(0, count).Select(step).ToList() };

    const int Plain = 30;

    [Fact]
    public void Scripts_start_again_when_a_long_batch_brings_their_pieces_back_and_stop_when_one_takes_them_off()
    {
        using var t = new Table();
        t.Store.Def("marker")!.Script = "function on_load(s) game.say(self.id .. ' up') wait.seconds(1, function() game.say(self.id .. ' ghost') end) end";
        t.Ok(Table.Ump, Each(Pasted, i => new SpawnPiece { Layer = U, Id = Many(i), Def = i < Plain ? "inf" : "marker", Pos = new(i, 3) }));
        Assert.Equal(Pasted - Plain, Said(t, " up").Count);
        t.Ok(Table.Ump, Each(Pasted, i => new DeletePiece { Layer = U, Id = Many(i) }));
        t.Ok(Table.Ump, new Undo { TargetSeq = BatchOf<DeletePiece>(t) });
        Assert.Equal(Enumerable.Range(Plain, Pasted - Plain).Select(i => Many(i) + " up").Order(), Said(t, " up").Skip(Pasted - Plain).Order());
        Assert.All(Enumerable.Range(0, Pasted), i => Assert.NotNull(t.Server.State.Find(U, Many(i))));
        t.Ok(Table.Ump, new Undo { TargetSeq = BatchOf<SpawnPiece>(t) });
        Assert.All(Enumerable.Range(0, Pasted), i => Assert.Null(t.Server.State.Find(U, Many(i))));
        t.Server.Scripts.Tick(5);
        Assert.Empty(Said(t, " ghost"));
        Assert.DoesNotContain(t.Server.Scripts.Console, l => l.StartsWith("Script error", StringComparison.Ordinal));
    }

    [Fact]
    public void A_script_that_takes_a_piece_off_as_it_starts_again_leaves_that_piece_s_script_unstarted()
    {
        using var t = new Table();
        t.Store.Def("marker")!.Script = "function on_load(s) local v = board.find('victim') if v and self.id == 'many30' then v.delete() end game.say(self.id .. ' up') end";
        t.Ok(Table.Ump, Each(Pasted - 1, i => new SpawnPiece { Layer = U, Id = Many(i), Def = i < Plain ? "inf" : "marker", Pos = new(i, 3) }));
        t.Ok(Table.Ump, new SpawnPiece { Layer = U, Id = Many(Pasted - 1), Def = "marker", Pos = new(Pasted, 3), Guid = "victim" });
        t.Ok(Table.Ump, Each(Pasted, i => new DeletePiece { Layer = U, Id = Many(Pasted - 1 - i) }));
        int before = Said(t, " up").Count;
        Assert.Equal(Pasted - Plain, before);
        t.Ok(Table.Ump, new Undo { TargetSeq = BatchOf<DeletePiece>(t) });
        var up = Said(t, " up").Skip(before).ToList();
        Assert.Contains(Many(Plain) + " up", up);
        Assert.DoesNotContain(Many(Pasted - 1) + " up", up);
        Assert.Null(t.Server.State.Find(U, Many(Pasted - 1)));
        Assert.Equal(Pasted - 1, t.Server.State.Layer(U).Count(p => p.Id.StartsWith("many", StringComparison.Ordinal)));
        Assert.DoesNotContain(t.Server.Scripts.Console, l => l.StartsWith("Script error", StringComparison.Ordinal));
    }

    [Fact, Trait("Category", "Timing")]
    public void Thirty_thousand_pieces_are_pasted_deleted_and_brought_back_at_a_table_of_as_many_in_moments()
    {
        using var t = new Table();
        Timed("set down", () => t.Ok(Table.Ump, Each(Host, i => new SpawnPiece { Layer = U, Id = "host" + i, Def = "inf", Pos = new(i % 200, i / 200) })));
        var total = Stopwatch.StartNew();
        Timed("pasted", () => t.Ok(Table.Ump, Each(Host, i => new RestorePiece { Layer = U, Piece = new PieceInstance { Id = "paste" + i, Def = "inf", Pos = new(i % 200, 300 + i / 200) } })));
        long pasted = t.Server.Log[^1].Seq;
        Timed("deleted", () => t.Ok(Table.Ump, Each(Host, i => new DeletePiece { Layer = U, Id = "host" + i })));
        Timed("brought back", () => t.Ok(Table.Ump, new Undo { TargetSeq = t.Server.Log[^1].Seq }));
        Timed("paste taken back", () => t.Ok(Table.Ump, new Undo { TargetSeq = pasted }));
        Assert.True(total.Elapsed < TimeSpan.FromSeconds(Seconds), $"{Host} pieces pasted, deleted and brought back took {total.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(Host, t.Server.State.Layer(U).Count(p => p.Id.StartsWith("host", StringComparison.Ordinal)));
        Assert.DoesNotContain(t.Server.State.Layer(U), p => p.Id.StartsWith("paste", StringComparison.Ordinal));
    }

    const int Seconds = 20;

    void Timed(string what, Action work)
    {
        var clock = Stopwatch.StartNew();
        work();
        output.WriteLine($"{Host} pieces {what}: {clock.ElapsedMilliseconds} ms");
    }
}
