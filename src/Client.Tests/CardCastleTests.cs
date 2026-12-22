using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Client.Tests;

public class CardCastleTests
{
    const float Wide = 6.3f, Long = 8.8f, Thick = 0.12f;
    const double Lean = 62, Pitch = Long - 0.01;

    static readonly Slant Leaning = Slant.Of(180, Lean, 0, new System.Numerics.Vector3(Wide, Thick, Long));

    static FakePiece Card(string id, double z, double y, double rot = 180, double tilt = 0)
    {
        var card = new FakePiece(id, 0, z, Wide, Long, y, rot, Thick);
        card.Piece.TiltX = tilt;
        return card;
    }

    static List<FakePiece> Castle(int frames)
    {
        double storey = Leaning.Rise * 2 + Thick;
        var cards = new List<FakePiece>();
        for (int up = 0; up < frames; up++)
        {
            double from = -(frames - 1 - up) * Pitch / 2, y = up * storey;
            for (int i = 0; i < frames - up; i++)
            {
                cards.Add(Card($"l{up}{i}", from + i * Pitch - Leaning.Shadow.Y, y, 180, Lean));
                cards.Add(Card($"r{up}{i}", from + i * Pitch + Leaning.Shadow.Y, y, 0, Lean));
            }
            for (int i = 0; i < frames - up - 1; i++) cards.Add(Card($"f{up}{i}", from + (i + 0.5) * Pitch, y + Leaning.Rise * 2));
        }
        cards.Add(Card("roof", 0, frames * storey - Thick));
        return cards;
    }

    static Footing<FakePiece> On(IEnumerable<FakePiece> table) => new((_, _) => table, _ => false);

    static List<HeldPiece<FakePiece>> Taken(Footing<FakePiece> footing, IEnumerable<FakePiece> pieces)
    {
        var held = pieces.Select(p => new HeldPiece<FakePiece> { Node = p, Layer = p.Layer, Id = p.Piece.Id, Offset = p.Piece.Pos, Rot = p.Piece.RotDeg }).ToList();
        Riders.Seat(held, footing);
        Riders.Join(held, footing);
        return held;
    }

    static void Put(IEnumerable<FakePiece> table, Command c)
    {
        foreach (var m in c is Batch b ? b.Items : [c])
            if (m is MovePiece move && table.First(p => p.Piece.Id == move.Id).Piece is var p) (p.Pos, p.RotDeg, p.Y) = (move.Pos, move.RotDeg, move.Y);
    }

    static Falling<FakePiece> Fall(List<FakePiece> table) =>
        new(On(table), (_, _) => table, (_, id) => table.FirstOrDefault(p => p.Piece.Id == id), _ => true, () => table.Where(p => p.Piece.Y > 0));

    static void NothingHangs(List<FakePiece> table)
    {
        var footing = On(table);
        foreach (var p in table.Where(p => p.Piece.Y > 0))
        {
            double y = footing.Settled(p, p.Piece.Pos, p.Piece.RotDeg, p.Piece.Y, []);
            Assert.True(Math.Abs(y - p.Piece.Y) < 0.001, $"{p.Piece.Id} hangs at {p.Piece.Y:0.00} over {y:0.00}");
        }
    }

    static void Same(List<FakePiece> table, List<FakePiece> built, Vec2 by)
    {
        foreach (var (now, was) in table.Zip(built))
        {
            Assert.True((now.Piece.Pos - was.Piece.Pos - by).Length < 0.001, $"{was.Piece.Id} at {now.Piece.Pos} for {was.Piece.Pos + by}");
            Assert.True(Math.Abs(now.Piece.Y - was.Piece.Y) < 0.01, $"{was.Piece.Id} at {now.Piece.Y:0.000} for {was.Piece.Y:0.000}");
        }
    }

    [Fact]
    public void Every_card_of_a_castle_is_held_by_the_ones_under_it() => NothingHangs(Castle(4));

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    public void A_castle_carried_to_another_place_is_the_same_castle(int slideAtMost)
    {
        var table = Castle(4);
        var held = Taken(On(table), table);
        Assert.Single(held.Select(h => h.Whole).Distinct());
        var landing = new Landing<FakePiece>(On(table), held, new Vec2(40, 7), slideAtMost);
        Put(table, new Batch { Items = held.ConvertAll(h => (Command)landing.Move(h)) });
        Same(table, Castle(4), new Vec2(40, 7));
    }

    [Fact]
    public void A_castle_set_down_half_on_a_book_stands_on_both_with_nothing_in_the_air()
    {
        var table = Castle(3);
        var held = Taken(On(table), table);
        var book = new FakePiece("book", 40, 12, 20, 14, thickness: 0.6f);
        var landing = new Landing<FakePiece>(On([.. table, book]), held, new Vec2(40, 0), 64);
        Put(table, new Batch { Items = held.ConvertAll(h => (Command)landing.Move(h)) });
        table.Add(book);
        NothingHangs(table);
        Assert.Contains(table, p => p.Piece.HasTilt && Math.Abs(p.Piece.Y - 0.6) < 0.01);
        Assert.Contains(table, p => p.Piece.HasTilt && p.Piece.Y == 0);
    }

    [Fact]
    public void A_card_drawn_from_the_foot_of_a_castle_leaves_the_rest_standing()
    {
        foreach (var id in new[] { "l00", "r01", "l02" })
        {
            var table = Castle(4);
            var drawn = table.First(p => p.Piece.Id == id);
            var sent = Fall(table).With(new MovePiece { Layer = drawn.Layer, Id = id, Pos = new Vec2(30, 0), RotDeg = drawn.Piece.RotDeg });
            Assert.True(sent is MovePiece, $"{id} takes {string.Join(", ", ((sent as Batch)?.Items ?? []).OfType<MovePiece>().Select(m => $"{m.Id} {m.Y:0.00}"))}");
        }
    }

    [Fact]
    public void A_storey_with_nothing_left_under_it_comes_down_and_nothing_hangs()
    {
        var table = Castle(3);
        var gone = table.Where(p => p.Piece.Id[1] == '0' && p.Piece.HasTilt).ToList();
        var sent = Fall(table).With(new Batch { Items = gone.ConvertAll(p => (Command)new DeletePiece { Layer = p.Layer, Id = p.Piece.Id }) });
        table.RemoveAll(gone.Contains);
        Put(table, sent);
        NothingHangs(table);
        Assert.Equal(0, table.First(p => p.Piece.Id == "f00").Piece.Y);
        Assert.Equal(Thick, table.First(p => p.Piece.Id == "l10").Piece.Y, 3);
    }

    [Fact]
    public void Cards_leaned_against_each_other_and_a_card_laid_over_them_stand_where_the_hand_let_them_go()
    {
        var table = new List<FakePiece> { Card("l", -Leaning.Shadow.Y, 0, 180, Lean) };
        FakePiece Drop(FakePiece card, double z)
        {
            var (pos, y) = On(table).Rest(card, new Vec2(0.1, z), card.Piece.RotDeg, [card]);
            (card.Piece.Pos, card.Piece.Y) = (pos, y);
            table.Add(card);
            return card;
        }
        var right = Drop(Card("r", 0, 0, 0, Lean), Leaning.Shadow.Y - 0.3);
        Assert.Equal(0, right.Piece.Y, 3);
        Assert.InRange(right.Piece.Pos.Z, Leaning.Shadow.Y - 0.05, Leaning.Shadow.Y + 0.1);
        Assert.Equal(Leaning.Rise * 2, Drop(Card("over", 0, 0), 0.4).Piece.Y, 2);
        table.RemoveAll(p => p.Piece.Id == "over");
        Drop(Card("l2", 0, 0, 180, Lean), Pitch - Leaning.Shadow.Y);
        Drop(Card("r2", 0, 0, 0, Lean), Pitch + Leaning.Shadow.Y);
        Assert.Equal(Leaning.Rise * 2, Drop(Card("bridge", 0, 0), Pitch / 2).Piece.Y, 2);
        NothingHangs(table);
    }

    [Fact]
    public void A_leaning_card_is_as_high_at_each_place_as_its_face_there()
    {
        Assert.Equal((Long * Math.Sin(Lean * Math.PI / 180) + Thick * Math.Cos(Lean * Math.PI / 180)) / 2, Leaning.Rise, 4);
        Assert.Equal((Long * Math.Cos(Lean * Math.PI / 180) + Thick * Math.Sin(Lean * Math.PI / 180)) / 2, Leaning.Shadow.Y, 4);
        var middle = Leaning.Column(default)!.Value;
        Assert.Equal(Thick / Math.Cos(Lean * Math.PI / 180), middle.High - middle.Low, 3);
        Assert.Null(Leaning.Column(new Vec2(0, Leaning.Shadow.Y + 0.1)));
    }

    [Fact]
    public void A_flat_piece_lies_on_a_card_that_slopes_gently_and_slides_off_the_face_of_a_steep_one()
    {
        foreach (var (tilt, lies) in new[] { (25.0, true), (Lean, false) })
        {
            var card = Card("card", 0, 0, 180, tilt);
            var token = new FakePiece("token", 0, 0, 1, 1);
            FakePiece[] table = [card, token];
            var footing = On(table);
            var (pos, y) = footing.Rest(token, new Vec2(0, 0), 180, [token]);
            Assert.Equal(lies, y > 0.5);
            Assert.Equal(lies, pos.Length < 0.01);
            (token.Piece.Pos, token.Piece.Y) = (pos, footing.Stored(token, pos, 180, y, [token]));
            NothingHangs([.. table]);
            Assert.Equal(lies, footing.RestsOn(token, card));
        }
    }
}
