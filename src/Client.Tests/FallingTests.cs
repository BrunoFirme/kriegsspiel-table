using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Tests;

public class FallingTests
{
    static Falling<FakePiece> On(params FakePiece[] table)
    {
        var footing = new Footing<FakePiece>((_, _) => table, _ => false);
        return new Falling<FakePiece>(footing, (_, _) => table, (_, id) => table.FirstOrDefault(p => p.Piece.Id == id), _ => true, () => table.Where(p => p.Piece.Y > 0));
    }

    static Dictionary<string, double> Drops(Command c) =>
        (c as Batch)?.Items.OfType<MovePiece>().ToDictionary(m => m.Id, m => Math.Round(m.Y, 3)) ?? new();

    static MovePiece Move(FakePiece p, double x, double z) => new() { Layer = p.Layer, Id = p.Piece.Id, Pos = new Vec2(x, z), RotDeg = p.Piece.RotDeg };

    [Fact]
    public void A_piece_left_in_the_air_when_the_one_under_it_is_deleted_comes_down_to_the_table()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 0, 0, 1, 1, y: 0.3);
        var sent = On(block, rider).With(new DeletePiece { Layer = Layers.Umpire, Id = "base" });
        Assert.Equal(new Dictionary<string, double> { ["rider"] = 0 }, Drops(sent));
        Assert.IsType<DeletePiece>(((Batch)sent).Items[0]);
    }

    static MovePiece Sent(Command c, string id) => Assert.Single(((Batch)c).Items.OfType<MovePiece>(), m => m.Id == id);

    static void At(MovePiece m, double x, double z, double rot, double y)
    {
        Assert.Equal((x, z, rot, y), (Math.Round(m.Pos.X, 3), Math.Round(m.Pos.Z, 3), Math.Round(m.RotDeg, 3), Math.Round(m.Y, 3)));
    }

    [Fact]
    public void What_lies_on_a_moved_or_turned_piece_goes_with_it_without_being_attached()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 1.5, 0, 1, 1, y: 0.3);
        At(Sent(On(block, rider).With(Move(block, 10, 2)), "rider"), 11.5, 2, 180, 0.3);
        var turn = new MovePiece { Layer = Layers.Umpire, Id = "base", Pos = new Vec2(0, 0), RotDeg = 270 };
        var sent = (Batch)On(block, rider).With(turn);
        Assert.Same(turn, sent.Items[0]);
        At(Sent(sent, "rider"), 0, -1.5, 270, 0.3);
        Assert.DoesNotContain(sent.Items, i => i is Attach);
    }

    [Fact]
    public void A_whole_stack_goes_along_and_a_piece_beside_it_does_not()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var lower = new FakePiece("lower", 1, 0, 2, 2, y: 0.3, thickness: 0.2f);
        var upper = new FakePiece("upper", 1, 0, 1, 1, y: 0.5);
        var beside = new FakePiece("beside", 6, 0, 2, 2, thickness: 0.3f);
        var other = new FakePiece("other", 6, 0, 1, 1, y: 0.3);
        var sent = On(block, upper, lower, beside, other).With(Move(block, 0, 9));
        At(Sent(sent, "lower"), 1, 9, 180, 0.3);
        At(Sent(sent, "upper"), 1, 9, 180, 0.5);
        Assert.Equal(new[] { "base", "lower", "upper" }, ((Batch)sent).Items.OfType<MovePiece>().Select(m => m.Id));
    }

    [Fact]
    public void What_lies_on_an_attached_piece_goes_with_the_carrier_too()
    {
        var block = new FakePiece("base", 0, 0, 2, 2, thickness: 0.3f);
        var wing = new FakePiece("wing", 5, 0, 2, 2, thickness: 0.3f);
        var rider = new FakePiece("rider", 5, 0, 1, 1, y: 0.3);
        block.Piece.Attached.Add("wing");
        var sent = On(block, wing, rider).With(Move(block, 0, 3));
        At(Sent(sent, "rider"), 5, 3, 180, 0.3);
        Assert.DoesNotContain(((Batch)sent).Items.OfType<MovePiece>(), m => m.Id == "wing");
    }

    [Fact]
    public void A_piece_that_keeps_its_facing_rides_without_turning()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 1.5, 0, 1, 1, y: 0.3);
        rider.Piece.NoTurn = true;
        At(Sent(On(block, rider).With(new MovePiece { Layer = Layers.Umpire, Id = "base", Pos = new Vec2(0, 0), RotDeg = 270 }), "rider"), 0, -1.5, 180, 0.3);
    }

    [Fact]
    public void A_piece_left_behind_when_one_that_does_not_carry_its_stack_moves_away_comes_down()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 1.5, 0, 1, 1, y: 0.3);
        block.Piece.NotSticky = true;
        var sent = On(block, rider).With(Move(block, 10, 0));
        Assert.Equal(0, Drops(sent)["rider"]);
        At(Sent(sent, "rider"), 1.5, 0, 180, 0);
    }

    [Fact]
    public void A_piece_still_over_a_moved_one_that_does_not_carry_its_stack_stays_where_it_is()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 0, 0, 1, 1, y: 0.3);
        block.Piece.NotSticky = true;
        var nudge = Move(block, 0.2, 0);
        Assert.Same(nudge, On(block, rider).With(nudge));
    }

    [Fact]
    public void A_locked_piece_stays_put()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 0, 0, 1, 1, y: 0.3);
        rider.Piece.Locked = true;
        var delete = new DeletePiece { Layer = Layers.Umpire, Id = "base" };
        Assert.Same(delete, On(block, rider).With(delete));
    }

    [Fact]
    public void A_piece_falls_only_as_far_as_the_next_piece_below()
    {
        var bottom = new FakePiece("bottom", 0, 0, 6, 6, thickness: 0.2f);
        var middle = new FakePiece("middle", 0, 0, 3, 3, y: 0.2, thickness: 0.3f);
        var top = new FakePiece("top", 0, 0, 1, 1, y: 0.5);
        var sent = On(bottom, middle, top).With(new DeletePiece { Layer = Layers.Umpire, Id = "middle" });
        Assert.Equal(0.2, Drops(sent)["top"]);
    }

    [Fact]
    public void A_piece_left_with_only_its_edge_over_another_block_comes_down_past_it()
    {
        var under = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var beside = new FakePiece("beside", 3.2, 0, 2, 2, thickness: 0.3f);
        var rider = new FakePiece("rider", 1.5, 0, 2, 1, y: 0.3);
        var sent = On(under, beside, rider).With(new DeletePiece { Layer = Layers.Umpire, Id = "base" });
        Assert.Equal(new Dictionary<string, double> { ["rider"] = 0 }, Drops(sent));
    }

    [Fact]
    public void A_stack_left_in_the_air_comes_down_together()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var lower = new FakePiece("lower", 0, 0, 2, 2, y: 0.3, thickness: 0.2f);
        var upper = new FakePiece("upper", 0, 0, 1, 1, y: 0.5);
        var sent = On(block, lower, upper).With(new Stow { Layer = Layers.Umpire, Holder = "bag", Id = "base" });
        Assert.Equal(new Dictionary<string, double> { ["lower"] = 0, ["upper"] = 0.2 }, Drops(sent));
    }

    [Fact]
    public void A_piece_attached_to_the_moved_one_is_left_to_travel_with_it()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var flag = new FakePiece("flag", 0, 0, 1, 1, y: 0.3);
        block.Piece.Attached.Add("flag");
        var move = Move(block, 10, 0);
        Assert.Same(move, On(block, flag).With(move));
    }

    [Fact]
    public void A_piece_carried_in_the_same_batch_is_not_dropped()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var rider = new FakePiece("rider", 0, 0, 1, 1, y: 0.3);
        var batch = new Batch { Items = { Move(block, 10, 0), new MovePiece { Layer = Layers.Umpire, Id = "rider", Pos = new Vec2(10, 0), Y = 0.3 } } };
        Assert.Same(batch, On(block, rider).With(batch));
    }

    [Fact]
    public void Commands_that_move_nothing_pass_through()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var c = new SetLabel { Layer = Layers.Umpire, Id = "base", Value = "x" };
        Assert.Same(c, On(block).With(c));
    }

    [Fact]
    public void A_big_move_on_a_table_with_nothing_raised_looks_under_no_piece()
    {
        var table = Enumerable.Range(0, 100).Select(i => new FakePiece("p" + i, i % 10 * 2.0, i / 10 * 2.0, 1, 1)).ToList();
        int looked = 0;
        var footing = new Footing<FakePiece>((_, _) => table, _ => false);
        IEnumerable<FakePiece> Around(Vec2 at, double reach)
        {
            looked++;
            return table;
        }
        var falling = new Falling<FakePiece>(footing, Around, (_, id) => table.FirstOrDefault(p => p.Piece.Id == id), _ => true, () => table.Where(p => p.Piece.Y > 0));
        var moves = new Batch { Items = table.Select(p => (Command)new MovePiece { Layer = Layers.Umpire, Id = p.Piece.Id, Pos = new Vec2(p.Piece.Pos.X + 40, p.Piece.Pos.Z) }).ToList() };

        Assert.Same(moves, falling.With(moves));
        Assert.Equal(0, looked);
    }

    [Fact]
    public void Two_pieces_side_by_side_on_one_that_leaves_both_come_down()
    {
        var block = new FakePiece("base", 0, 0, 4, 4, thickness: 0.3f);
        var left = new FakePiece("left", -1, 0, 1, 1, y: 0.3);
        var right = new FakePiece("right", 1, 0, 1, 1, y: 0.3);
        var sent = On(block, left, right).With(new DeletePiece { Layer = Layers.Umpire, Id = "base" });
        Assert.Equal(new Dictionary<string, double> { ["left"] = 0, ["right"] = 0 }, Drops(sent));
    }

    [Fact]
    public void A_piece_on_one_that_stays_is_left_alone_when_its_neighbours_on_the_ground_leave()
    {
        var stays = new FakePiece("stays", 0, 0, 2, 2, thickness: 0.3f);
        var rider = new FakePiece("rider", 0, 0, 1, 1, y: 0.3);
        var goes = new FakePiece("goes", 1.6, 0, 1, 1, thickness: 0.2f);
        var move = Move(goes, 30, 0);
        Assert.Same(move, On(stays, rider, goes).With(move));
    }

    const int Marching = 400, Stacked = 12, LooksAStackedPiece = 8;

    [Fact]
    public void A_far_move_of_many_pieces_looks_round_the_stacked_ones_only()
    {
        var table = Enumerable.Range(0, Marching).Select(i => new FakePiece("m" + i, i % 20 * 2.0, i / 20 * 2.0, 1, 1) { Unbounded = true }).ToList();
        for (int i = 0; i < Stacked; i++)
        {
            table.Add(new FakePiece("s" + i, 100 + i * 4.0, 0, 2, 2, thickness: 0.3f));
            table.Add(new FakePiece("r" + i, 100 + i * 4.0, 0, 1, 1, y: 0.3));
        }
        int looked = 0;
        var footing = new Footing<FakePiece>((_, _) => table, _ => false);
        IEnumerable<FakePiece> Around(Vec2 at, double reach)
        {
            looked++;
            return table;
        }
        var falling = new Falling<FakePiece>(footing, Around, (_, id) => table.FirstOrDefault(p => p.Piece.Id == id), _ => true, () => table.Where(p => p.Piece.Y > 0));
        Command Far(FakePiece p) => new MovePiece { Layer = Layers.Umpire, Id = p.Piece.Id, Pos = new Vec2(p.Piece.Pos.X, p.Piece.Pos.Z + 500) };
        var moves = new Batch { Items = table.Take(Marching).Select(Far).ToList() };

        Assert.Same(moves, falling.With(moves));
        Assert.True(looked <= Stacked * LooksAStackedPiece, $"{looked} looks round the table for {Stacked} stacked pieces and {Marching} moved ones");
    }

    [Fact]
    public void A_piece_carried_off_the_one_it_is_attached_to_comes_down_with_what_it_was_set_on()
    {
        var home = new FakePiece("home", 0, 0, 2, 2, thickness: 0.3f);
        var taken = new FakePiece("taken", 0, 0, 1, 1, y: 0.3, thickness: 0.2f);
        home.Piece.Attached.Add("taken");
        var under = new FakePiece("under", 20, 0, 2, 2, thickness: 0.5f);
        var over = new FakePiece("over", 20, 0, 2, 2, y: 0.5, thickness: 0.4f);
        var onto = Move(taken, 20, 0);
        onto.Y = 0.9;
        var sent = On(home, taken, under, over).With(new Batch { Items = [new DeletePiece { Layer = Layers.Umpire, Id = "under" }, onto] });
        var last = ((Batch)sent).Items.OfType<MovePiece>().Last(m => m.Id == "taken");
        Assert.Equal(0.4, last.Y, 3);
    }

    [Fact]
    public void One_piece_moved_on_a_table_of_stacks_looks_round_the_pieces_near_it_only()
    {
        const int Stacks = 400, Looks = 12;
        var table = new List<FakePiece>();
        for (int i = 0; i < Stacks; i++)
        {
            table.Add(new FakePiece("s" + i, i % 20 * 4.0, i / 20 * 4.0, 2, 2, thickness: 0.3f));
            table.Add(new FakePiece("r" + i, i % 20 * 4.0, i / 20 * 4.0, 1, 1, y: 0.3));
        }
        int looked = 0;
        var footing = new Footing<FakePiece>((_, _) => table, _ => false);
        IEnumerable<FakePiece> Around(Vec2 at, double reach)
        {
            looked++;
            return table;
        }
        var falling = new Falling<FakePiece>(footing, Around, (_, id) => table.FirstOrDefault(p => p.Piece.Id == id), _ => true, () => table.Where(p => p.Piece.Y > 0));
        var sent = falling.With(new DeletePiece { Layer = Layers.Umpire, Id = "s210" });
        Assert.Equal(["r210"], ((Batch)sent).Items.OfType<MovePiece>().Select(m => m.Id));
        Assert.True(looked <= Looks, $"{looked} looks round a table of {Stacks} stacks for one piece taken away");
    }

    [Fact]
    public void What_lies_on_a_piece_attached_to_one_that_comes_down_comes_down_with_it()
    {
        var foot = new FakePiece("foot", 0, 0, 1, 1, thickness: 0.4f);
        var carrier = new FakePiece("carrier", 0, 0, 1, 1, y: 0.4, thickness: 0.3f);
        var attached = new FakePiece("attached", 0.1, 0, 1, 1, y: 0.7, thickness: 0.3f);
        var lies = new FakePiece("lies", 0.2, 0, 1, 1, y: 1, thickness: 0.3f);
        carrier.Piece.Attached.Add("attached");
        var sent = Assert.IsType<Batch>(On(foot, carrier, attached, lies).With(new MovePiece { Layer = Layers.Umpire, Id = "foot", Pos = new Vec2(9, 9), RotDeg = 180 }));
        foot.Piece.NotSticky = true;
        var stays = Assert.IsType<Batch>(On(foot, carrier, attached, lies).With(new MovePiece { Layer = Layers.Umpire, Id = "foot", Pos = new Vec2(9, 9), RotDeg = 180 }));
        Assert.Equal(new[] { "carrier 9", "lies 9" }, sent.Items.Skip(1).OfType<MovePiece>().Select(m => $"{m.Id} {m.Pos.Z}").Distinct());
        var down = stays.Items.Skip(1).OfType<MovePiece>().ToDictionary(m => m.Id, m => Math.Round(m.Y, 3));
        Assert.Equal((0, 0.6), (down["carrier"], down["lies"]));
    }

    [Theory]
    [InlineData(2, 0.6, 0.9)]
    [InlineData(0.5, 0.15, 0.45)]
    public void What_stands_on_a_piece_that_is_resized_stands_on_it_at_its_new_height(double by, double first, double second)
    {
        var under = new FakePiece("under", 0, 0, 4, 4, thickness: 0.3f);
        FakePiece on = new("on", 0.2, 0, 1, 1, y: 0.3, thickness: 0.3f), above = new("above", 0.3, 0, 1, 1, y: 0.6, thickness: 0.3f), edge = new("edge", 1.8, 0, 1, 1, y: 0.3, thickness: 0.3f);
        var sent = Assert.IsType<Batch>(On(under, on, above, edge).With(new SetScale { Layer = Layers.Umpire, Id = "under", Scale = by }));
        var y = sent.Items.OfType<MovePiece>().GroupBy(m => m.Id).ToDictionary(g => g.Key, g => Math.Round(g.Last().Y, 3));
        Assert.Equal((first, second), (y["on"], y["above"]));
        Assert.Equal(by > 1 ? first : 0, y["edge"]);
    }

    [Fact]
    public void A_piece_attached_to_one_that_is_deleted_comes_down_and_one_attached_to_a_resized_one_keeps_on_it()
    {
        var carrier = new FakePiece("carrier", 0, 0, 1, 1, thickness: 0.3f);
        var attached = new FakePiece("attached", 0.1, 0, 1, 1, y: 0.3, thickness: 0.3f);
        carrier.Piece.Attached.Add("attached");
        MovePiece After(Command c) => Assert.IsType<Batch>(On(carrier, attached).With(c)).Items.OfType<MovePiece>().Last(m => m.Id == "attached");
        Assert.Equal(0, After(new DeletePiece { Layer = Layers.Umpire, Id = "carrier" }).Y);
        Assert.Equal(0.6, After(new SetScale { Layer = Layers.Umpire, Id = "carrier", Scale = 2 }).Y, 3);
    }
}
