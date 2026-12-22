using KTable.Client.Hand;
using KTable.Core.Model;

namespace KTable.Client.Tests;

public class NeatStackTests
{
    static List<HeldPiece<FakePiece>> Taken(Footing<FakePiece> footing, params FakePiece[] pieces)
    {
        var held = pieces.Select(p => new HeldPiece<FakePiece> { Node = p, Layer = p.Layer, Id = p.Piece.Id, Offset = p.Piece.Pos, Rot = p.Piece.RotDeg }).ToList();
        Riders.Seat(held, footing);
        Riders.Join(held, footing);
        return held;
    }

    static Footing<FakePiece> On(params FakePiece[] table) => new((_, _) => table, _ => false);

    static Dictionary<string, (double X, double Y)> SetDown(Footing<FakePiece> footing, List<HeldPiece<FakePiece>> held, Vec2 by)
    {
        var landing = new Landing<FakePiece>(footing, held, by, 64);
        return held.Select(landing.Move).ToDictionary(m => m.Id, m => (Math.Round(m.Pos.X - by.X, 3), Math.Round(m.Y, 3)));
    }

    static FakePiece Block(string id, double x, double y) => new(id, x, 0, 1, 1, y: y, thickness: 0.3f);

    static FakePiece[] Wall() => [Block("top", 1, 0.6), Block("a", 0, 0), Block("d", 0.5, 0.3), Block("b", 1, 0), Block("e", 1.5, 0.3), Block("c", 2, 0)];

    [Fact]
    public void Each_piece_of_a_stack_in_the_hand_is_at_its_height_above_the_lowest()
    {
        FakePiece[] tower = [Block("a", 0, 0), Block("b", 0, 0.3), Block("c", 0, 0.6), Block("d", 0, 0.9)];
        Assert.Equal(new[] { 0, 0.3, 0.6, 0.9 }, Taken(On(tower), tower).Select(h => Math.Round(h.High, 3)));
    }

    [Fact]
    public void A_stack_with_gaps_and_a_board_held_up_by_its_ends_are_set_down_as_they_were()
    {
        FakePiece[] gaps = [Block("a", 0, 0), Block("b", 0, 0.4), Block("c", 0, 0.8)];
        Assert.Equal(new() { ["a"] = (0, 0), ["b"] = (0, 0.4), ["c"] = (0, 0.8) }, SetDown(On(gaps), Taken(On(gaps), gaps), new Vec2(30, 0)));
        FakePiece[] bridge = [new("board", 0, 0, 3, 1, y: 0.3, thickness: 0.2f), new("left", -1.2, 0, 0.5f, 0.5f, thickness: 0.3f), new("right", 1.2, 0, 0.5f, 0.5f, thickness: 0.3f)];
        var held = Taken(On(bridge), bridge);
        Assert.Single(held.Select(h => h.Whole).Distinct());
        Assert.Equal(new() { ["board"] = (0, 0.3), ["left"] = (-1.2, 0), ["right"] = (1.2, 0) }, SetDown(On(bridge), held, new Vec2(30, 0)));
    }

    [Fact]
    public void A_wall_set_down_partly_on_a_block_comes_to_rest_level_on_it()
    {
        var wall = Wall();
        var under = new FakePiece("under", 30, 0, 1, 1, thickness: 0.2f);
        var footing = On([.. wall, under]);
        var down = SetDown(footing, Taken(footing, wall), new Vec2(30, 0));
        Assert.Equal(new() { ["top"] = (1, 0.8), ["a"] = (0, 0.2), ["d"] = (0.5, 0.5), ["b"] = (1, 0.2), ["e"] = (1.5, 0.5), ["c"] = (2, 0.2) }, down);
        Assert.All(SetDown(footing, Taken(footing, wall), new Vec2(60, 0)).Where(x => x.Key is "a" or "b" or "c"), x => Assert.Equal(0, x.Value.Y));
    }

    [Fact]
    public void Stacks_that_do_not_touch_find_their_own_heights()
    {
        FakePiece[] two = [Block("a", 0, 0), Block("a2", 0, 0.3), Block("b", 3, 0), Block("b2", 3, 0.3)];
        var under = new FakePiece("under", 30, 0, 1, 1, thickness: 0.2f);
        var footing = On([.. two, under]);
        var held = Taken(footing, two);
        Assert.Equal(2, held.Select(h => h.Whole).Distinct().Count());
        Assert.Equal(new() { ["a"] = (0, 0.2), ["a2"] = (0, 0.5), ["b"] = (3, 0), ["b2"] = (3, 0.3) }, SetDown(footing, held, new Vec2(30, 0)));
    }

    [Fact]
    public void A_piece_standing_on_one_that_stays_behind_is_not_hung_over_a_lower_one_taken_with_it()
    {
        var shelf = new FakePiece("shelf", 0, 0, 2, 2, y: 0.7, thickness: 0.3f);
        FakePiece[] taken = [Block("low", 0.9, 0), Block("on", 0.5, 1)];
        var footing = On([.. taken, shelf]);
        Assert.Equal(0, SetDown(footing, Taken(footing, taken), new Vec2(30, 0))["on"].Y);
    }

    [Fact]
    public void A_wall_formed_up_or_shaken_is_a_wall_no_more()
    {
        var wall = Wall();
        var held = Taken(On(wall), wall);
        Assert.Single(held.Select(h => h.Whole).Distinct());
        Riders.Part(held);
        Assert.Equal(3, held.Select(h => h.Whole).Distinct().Count());
        Assert.All(held.Where(h => h.Parent == null), h => Assert.Equal(0, h.Lift));
    }

    [Fact]
    public void A_thrown_wall_lands_whole_and_on_what_was_pushed_by_the_same_throw()
    {
        var wall = Wall();
        var pushed = new FakePiece("pushed", 50, 0, 1, 1, thickness: 0.2f);
        var footing = On([.. wall, pushed]);
        var held = Taken(footing, wall);
        var thrown = held.Select(h => new Thrown<FakePiece>(h.Node, h.Offset + new Vec2(30, 0), 180, h.Node.Piece.Y + 0.21, h)).Append(new Thrown<FakePiece>(pushed, new Vec2(32, 0), 180, 0)).ToList();
        var landed = ThrowLanding.Land(footing, thrown).ToDictionary(x => x.n.Piece.Id, x => Math.Round(x.m.Y, 3));
        Assert.Equal(new() { ["pushed"] = 0, ["a"] = 0.2, ["b"] = 0.2, ["c"] = 0.2, ["d"] = 0.5, ["e"] = 0.5, ["top"] = 0.8 }, landed);
    }
}
