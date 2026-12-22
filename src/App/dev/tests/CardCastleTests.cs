using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Hand;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static partial class CardCastleTests
{
    const string U = Layers.Umpire, Card = "card", Book = "book";
    const float Wide = 6.3f, Long = 8.8f, Thick = 0.12f;
    const double Lean = 62, Pitch = Long - 0.01, Near = 0.01, Level = 0.02;
    const int Frames = 3;

    static readonly Slant Leaning = Slant.Of(180, Lean, 0, new System.Numerics.Vector3(Wide, Thick, Long));
    static readonly Vec2 To = new(45, 10), OnBook = new(90, 0);

    static PieceInstance Laid(string id, double z, double y, double rot = 180, double tilt = 0) => new() { Id = id, Label = id, Def = Card, Pos = new Vec2(0, z), Y = y, RotDeg = rot, TiltX = tilt };

    static List<PieceInstance> Castle()
    {
        double storey = Leaning.Rise * 2 + Thick;
        var cards = new List<PieceInstance>();
        for (int up = 0; up < Frames; up++)
        {
            double from = -(Frames - 1 - up) * Pitch / 2, y = up * storey;
            for (int i = 0; i < Frames - up; i++)
            {
                cards.Add(Laid($"l{up}{i}", from + i * Pitch - Leaning.Shadow.Y, y, 180, Lean));
                cards.Add(Laid($"r{up}{i}", from + i * Pitch + Leaning.Shadow.Y, y, 0, Lean));
            }
            for (int i = 0; i < Frames - up - 1; i++) cards.Add(Laid($"f{up}{i}", from + (i + 0.5) * Pitch, y + Leaning.Rise * 2));
        }
        cards.Add(Laid("roof", 0, Frames * storey - Thick));
        return cards;
    }

    static OfflineTable Table(TestRunner r, Action<GameState>? also = null)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: s =>
        {
            var pack = new PackManifest { Id = "test", Name = "Test" };
            s.RegisterDef(pack, new PieceDef { Id = Card, Name = "Card", Kind = "flat", Shape = "rounded", Size = new Size2(Wide, Long), Thickness = Thick });
            s.RegisterDef(pack, new PieceDef { Id = Book, Name = "Book", Kind = "flat", Size = new Size2(20, 14), Thickness = 0.6 });
            s.RegisterDef(pack, new PieceDef { Id = Ruler, Name = "Ruler", Kind = "flat", Size = new Size2(RulerWide, RulerLong), Thickness = RulerThick });
            s.RegisterDef(pack, new PieceDef { Id = Person, Name = "Person", Kind = "flat", Shape = "circle", Size = new Size2(0.5, 0.5), Thickness = AvatarPose.Usual });
        }, arrange: g =>
        {
            g.Layers[U] = Castle();
            g.Layers[U].Add(new PieceInstance { Id = Book, Def = Book, Pos = OnBook + new Vec2(0, 12) });
            also?.Invoke(g);
        });
        t.Table.Rig.Frame(Coords.ToWorld(To), 40);
        return t;
    }

    static PieceInstance Now(OfflineTable t, string id) => t.S.View.Layers[U].Last(p => p.Label == id);

    static void Stands(OfflineTable t, string what)
    {
        var footing = new Footing<PieceNode>(t.Table.Pieces.Grid.Around, _ => false, () => t.S.Ground);
        foreach (var p in t.S.View.Layers[U].Where(p => p.Y > 0))
        {
            double y = footing.Settled(t.Node(p.Id), p.Pos, p.RotDeg, p.Y, []);
            Check.That(Math.Abs(p.Y - y) < Level, $"{what}: {p.Label} hangs at {p.Y:0.00} over {y:0.00}");
        }
    }

    static void Drawn(OfflineTable t, string what)
    {
        foreach (var p in t.S.View.Layers[U].Where(p => (p.HasTilt || p.Y > 0) && p.Id != t.Table.Walk.BodyPiece))
        {
            var n = t.Node(p.Id);
            float low = n.RestBox.Origin.Y - (n.Leans(p.RotDeg)?.Rise ?? n.Thickness / 2), wanted = n.BaseY(p);
            Check.That(Mathf.Abs(low - wanted) < Level, $"{what}: {p.Label} is drawn at {low:0.00} for {wanted:0.00}");
        }
    }

    static void Same(OfflineTable t, string what)
    {
        var built = Castle();
        var (was, foot) = (built[0], Now(t, built[0].Id));
        double turned = foot.RotDeg - was.RotDeg;
        foreach (var p in built)
        {
            var at = Now(t, p.Id);
            var place = foot.Pos + Formation.Turned(p.Pos - was.Pos, turned * Math.PI / 180);
            Check.That((at.Pos - place).Length < Near && Math.Abs(at.Y - p.Y) < Level, $"{what}: {p.Id} is at {at.Pos} y {at.Y:0.00} for {place} y {p.Y:0.00}");
            Check.That(Math.Abs(Mathf.Wrap((float)(at.RotDeg - p.RotDeg - turned), -180, 180)) < 0.5 && at.TiltX == p.TiltX, $"{what}: {p.Id} keeps its turn and its lean");
        }
        Stands(t, what);
        Drawn(t, what);
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    static async Task Carry(TestRunner r, OfflineTable t, IEnumerable<string> ids, Vec2 to, double viewsPerSecond = 0, double turn = 0)
    {
        const double Swing = 0.15;
        t.Table.Selection.Set(ids);
        double speed = viewsPerSecond * t.Table.Rig.ViewSpanAt(Coords.ToWorld(to));
        t.Table.Hand.Start(default);
        if (turn != 0) t.Table.Hand.Rotate(turn);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < Swing)
        {
            await r.Frame();
            t.Table.Hand.Move(new Vec2(to.X - speed * Math.Max(0, Swing - watch.Elapsed.TotalSeconds), to.Z));
        }
        if (speed == 0) await r.Seconds(0.25);
        var held = Castle().Where(p => t.Table.Hand.HeldIds.Contains(p.Id)).ToList();
        foreach (var p in held)
        {
            float high = Low(t, p.Id) - Low(t, held[0].Id);
            Check.That(held.Count < Castle().Count || Math.Abs(high - p.Y) < Level, $"{p.Id} is seen in the hand at {high:0.00} over the lowest for {p.Y:0.00}");
        }
        t.Table.Hand.Drop();
        watch.Restart();
        while (watch.Elapsed.TotalSeconds < 4 && t.Table.Pieces.Nodes.Any(n => n.Placed)) await r.Frame();
        await r.Seconds(0.5);
    }

    static float Low(OfflineTable t, string id) => t.Node(id).RestBox.Origin.Y - (t.Node(id).Leans(0)?.Rise ?? Thick / 2);

    static IEnumerable<string> All => Castle().Select(p => p.Id);

    [NodeTest]
    static async Task A_card_castle_stays_the_castle_it_was_however_it_is_carried(TestRunner r)
    {
        foreach (var (what, speed, turn) in new[] { ("carried", 0, 0.0), ("carried and turned", 0, 35.0), ("let go on the move", 1, 0.0), ("thrown", 2.5, 0.0) })
        {
            var t = Table(r);
            await r.Frames(3);
            Same(t, "built");
            await Carry(r, t, All, To, speed, turn);
            Check.That((Now(t, "l00").Pos - Castle()[0].Pos).Length > 10, $"{what}: the castle went somewhere, {Now(t, "l00").Pos}");
            Same(t, what);
            t.S.UndoLast();
            await r.Frames(3);
            Same(t, what + " and taken back");
            t.Table.QueueFree();
            await r.Frames(2);
        }
    }

    [NodeTest]
    static async Task A_card_castle_stays_the_castle_it_was_turned_by_the_wheel_nudged_and_pasted(TestRunner r)
    {
        var t = Table(r);
        await r.Frames(3);
        t.Table.Selection.Set(All);
        for (int i = 0; i < 7; i++) t.Table.Poses.Turn(All.Select(t.Node).ToList(), 10);
        t.Table.Poses.Flush();
        await r.Frames(3);
        Same(t, "turned by the wheel");
        t.Table.Poses.Nudge(new Vec2(3, 1));
        t.Table.Poses.Flush();
        await r.Frames(3);
        Same(t, "nudged");
        t.Table.Clip.Copy();
        t.Table.Clip.Paste(To);
        await r.Frames(3);
        Check.That(Now(t, "roof").Id != "roof", "the castle looked at is the copy");
        Same(t, "pasted");
        t.S.UndoLast();
        await r.Frames(3);
        t.Table.Clip.Paste(OnBook + new Vec2(10, 12));
        await r.Frames(3);
        Stands(t, "pasted half on a book");
        Drawn(t, "pasted half on a book");
        Check.That(Castle().Where(p => p.HasTilt).Select(p => Now(t, p.Id).Y).Count(y => Math.Abs(y - 0.6) < Level) is > 0 and < 6, "some of its feet are on the book and some on the table");
    }

    [NodeTest]
    static async Task A_card_castle_set_down_half_on_a_book_has_nothing_in_the_air(TestRunner r)
    {
        var t = Table(r);
        await r.Frames(3);
        await Carry(r, t, All, OnBook, turn: 0);
        Stands(t, "set down half on a book");
        Drawn(t, "set down half on a book");
        await Carry(r, t, All, To - OnBook);
        Same(t, "and put back on the table");
    }

    [NodeTest]
    static async Task A_card_castle_set_down_across_a_hill_has_nothing_in_the_air_and_comes_back_as_it_was(TestRunner r)
    {
        const double Side = 60, Rise = 0.05, Waves = 3;
        var at = new Vec2(70, 0);
        var t = Table(r, g => g.Layers[U].RemoveAll(p => p.Id == Book));
        await r.Frames(2);
        var hill = ReliefGrid.Flat(Side, Side);
        for (int i = 0; i < hill.H.Length; i++)
            hill.H[i] = (float)(Rise * (1 + Math.Sin(i / hill.Cols * Waves * Math.Tau / hill.Rows)) * (1 + i % hill.Cols / (double)hill.Cols) / 2);
        var (sha, _) = ReliefImport.Save(hill, t.S.Store.Root);
        t.S.Relief.Remember(sha, hill);
        t.S.Do(new AddSheet { Sheet = new SheetDef { Id = "hill", Name = "Hill", Image = "", Package = UploadAsset.ReliefPackage, Pos = at, Size = new Size2(Side, Side), Relief = sha, Height = 1 } });
        await r.Frames(8);
        Same(t, "built beside the hill");
        foreach (double turn in new[] { 0.0, 35, 90 })
        {
            await Carry(r, t, All, at, turn: turn);
            Check.That(All.Select(id => t.S.Ground.At(Now(t, id).Pos)).Distinct().Count() > 3, "the ground under it is uneven");
            Stands(t, $"set down on the hill, turned {turn}");
            Drawn(t, $"set down on the hill, turned {turn}");
            t.S.UndoLast();
            await r.Frames(3);
            Same(t, $"and taken back from the hill, turned {turn}");
        }
    }

    [NodeTest]
    static async Task A_card_drawn_out_of_a_castle_leaves_the_rest_standing_and_a_ridge_taken_away_brings_down_only_what_it_held(TestRunner r)
    {
        var t = Table(r);
        await r.Frames(3);
        await Carry(r, t, ["r01"], To);
        Check.Equal("r01", string.Join(" ", Castle().Where(p => (Now(t, p.Id).Pos - p.Pos).Length > Near || Math.Abs(Now(t, p.Id).Y - p.Y) > Level).Select(p => p.Id)), "only the card drawn out went");
        t.S.UndoLast();
        await r.Frames(3);
        Same(t, "put back");
        t.S.Do(new Batch { Items = Castle().Where(p => p.Id[1] == '0' && p.HasTilt).Select(p => (Command)new DeletePiece { Layer = U, Id = p.Id }).ToList() });
        await r.Frames(5);
        Stands(t, "with the lowest storey gone");
        Drawn(t, "with the lowest storey gone");
        Check.Equal(0.0, Now(t, "f00").Y, "the first floor lies on the table");
    }

    [NodeTest]
    static async Task What_lies_on_a_storey_of_a_castle_goes_with_it_when_the_floor_under_it_is_carried_off(TestRunner r)
    {
        double floor = Castle().First(p => p.Id == "f00").Y;
        var t = Table(r, g => g.Layers[U].Add(new PieceInstance { Id = "man", Label = "man", Def = "x", Pos = new Vec2(2, -Pitch / 2), Y = floor + Thick }));
        await r.Frames(3);
        Same(t, "with a piece on its first floor");
        await Carry(r, t, All, To);
        Same(t, "carried with a piece on its first floor");
        Check.That((Now(t, "man").Pos - (Now(t, "f00").Pos + new Vec2(2, 0))).Length < Near && Math.Abs(Now(t, "man").Y - floor - Thick) < Level, $"the piece on it came along: {Now(t, "man").Pos} y {Now(t, "man").Y:0.00}");
    }

    static PieceInstance Coin(double x, double z) => new() { Id = "coin", Label = "coin", Def = "x", Pos = new Vec2(x, z) };

    static async Task Toss(TestRunner r, OfflineTable t, Vec2 to, Vec2 way, double viewsPerSecond)
    {
        const double Swing = 0.12;
        t.Table.Rig.Frame(Coords.ToWorld(default), 30);
        t.Table.Selection.Set(["coin"]);
        double speed = viewsPerSecond * t.Table.Rig.ViewSpanAt(Vector3.Zero);
        t.Table.Hand.Start(Now(t, "coin").Pos);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < Swing)
        {
            await r.Frame();
            double back = speed * Math.Max(0, Swing - watch.Elapsed.TotalSeconds);
            t.Table.Hand.Move(new Vec2(to.X - way.X * back, to.Z - way.Z * back));
        }
        t.Table.Hand.Drop();
        await r.Seconds(0.3);
        watch.Restart();
        while (watch.Elapsed.TotalSeconds < 4 && t.Table.Pieces.Nodes.Any(n => n.Placed)) await r.Frame();
        await r.Seconds(0.4);
    }

    [NodeTest]
    static async Task A_piece_tossed_at_a_castle_leaves_it_standing_and_one_thrown_hard_leaves_nothing_in_the_air(TestRunner r)
    {
        foreach (var (speed, stands) in new[] { (0.5, true), (6.0, false) })
        {
            var t = Table(r, g => g.Layers[U].Add(Coin(0, -30)));
            await r.Frames(3);
            await Toss(r, t, new Vec2(0, -18), new Vec2(0, 1), speed);
            Check.That((Now(t, "coin").Pos - new Vec2(0, -30)).Length > 1, $"the piece was let go at {Now(t, "coin").Pos}");
            int moved = Castle().Count(p => (Now(t, p.Id).Pos - p.Pos).Length > Near || Math.Abs(Now(t, p.Id).Y - p.Y) > Level);
            GD.Print($"[probe] tossed at {speed}: coin at {Now(t, "coin").Pos} y {Now(t, "coin").Y:0.00}, {moved} of {Castle().Count} cards moved");
            if (stands) Same(t, "a piece tossed at it");
            Stands(t, $"a piece thrown at {speed}");
            Drawn(t, $"a piece thrown at {speed}");
            t.Table.QueueFree();
            await r.Frames(2);
        }
    }

    [NodeTest]
    static async Task A_card_castle_resized_is_the_same_castle_larger_or_smaller(TestRunner r)
    {
        foreach (double by in new[] { 1.5, 0.5 })
        {
            var t = Table(r);
            await r.Frames(3);
            t.Table.Selection.Set(All);
            t.Table.Poses.ScaleSmooth(by);
            await r.Frames(2);
            var built = Castle();
            foreach (var p in built.Where(p => p.HasTilt || p.Y > 0))
            {
                var n = t.Node(p.Id);
                float high = (n.Transform * new Vector3(0, Thick / 2, 0)).Y - (t.Node("l00").Transform * new Vector3(0, Thick / 2, 0)).Y;
                double wanted = (p.Y + (p.HasTilt ? Leaning.Rise : Thick / 2) - Leaning.Rise) * by;
                Check.That(Math.Abs(high - wanted) < Level * 3, $"{p.Id} is seen at {high:0.00} for {wanted:0.00} while the castle is resized by {by}");
            }
            t.Table.Poses.Flush();
            await r.Frames(3);
            var middle = new Vec2(built.Average(p => p.Pos.X), built.Average(p => p.Pos.Z));
            foreach (var p in built)
            {
                var (at, off) = (Now(t, p.Id), p.Pos - middle);
                Check.That((at.Pos - (middle + new Vec2(off.X * by, off.Z * by))).Length < Near && Math.Abs(at.Y - p.Y * by) < Level && Math.Abs(at.Scale - by) < Near, $"resized by {by}: {p.Id} is at {at.Pos} y {at.Y:0.00} for y {p.Y * by:0.00}");
            }
            Stands(t, $"resized by {by}");
            Drawn(t, $"resized by {by}");
            t.S.UndoLast();
            await r.Frames(3);
            Same(t, "and back");
            t.Table.QueueFree();
            await r.Frames(2);
        }
    }

    [NodeTest]
    static async Task What_stands_on_a_piece_stays_on_it_when_that_is_resized_stretched_or_tilted(TestRunner r)
    {
        var t = Table(r, g => g.Layers[U] =
        [
            new PieceInstance { Id = Book, Label = Book, Def = Book, Pos = default },
            new PieceInstance { Id = "a", Label = "a", Def = "x", Pos = new Vec2(1, 1), Y = 0.6 },
            new PieceInstance { Id = "b", Label = "b", Def = "x", Pos = new Vec2(1.2, 1), Y = 0.6 + Thin },
        ]);
        await r.Frames(3);
        t.Table.Selection.Set([Book]);
        async Task On(string what, double top)
        {
            t.Table.Poses.Flush();
            await r.Frames(3);
            Check.Equal($"{top:0.00} {top + Thin:0.00}", $"{Now(t, "a").Y:0.00} {Now(t, "b").Y:0.00}", $"what stands on a piece {what}");
        }
        t.Table.Poses.ScaleSmooth(2);
        await On("made twice as large", 1.2);
        t.Table.Poses.ScaleSmooth(0.25);
        await On("made four times smaller", 0.3);
        t.Table.Poses.StretchSelectionTo(null, null, 1);
        await On("stretched to 1 tall", 1);
        t.Table.Poses.TiltSelectionTo(20, null);
        await r.Frames(3);
        Check.That(Now(t, "a").Y > 1, $"tilted, it bears what stands on it higher up, {Now(t, "a").Y:0.00}");
        Stands(t, "on a tilted book");
        t.S.UndoLast();
        await On("after one undo", 1);
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    static readonly double Thin = new PieceDef { Id = "x", Name = "Block" }.Thickness;
}
