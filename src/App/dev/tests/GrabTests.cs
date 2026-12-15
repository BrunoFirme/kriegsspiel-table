using System.Linq;
using System.Threading.Tasks;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class GrabTests
{
    const string U = Layers.Umpire;
    const double OnTop = 0.17;

    static int Moves(OfflineTable t) =>
        t.Server.Log.SelectMany(c => c is Batch b ? b.Items : new() { c }).Count(c => c is MovePiece);

    [NodeTest]
    static async Task A_pressed_piece_lifts_at_once_and_a_click_sets_it_back_where_it_lay(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1);
        await r.Frames(3);
        var node = t.Node("p1");
        var at = t.S.View.Find(U, "p1")!.Pos;
        float restY = node.Position.Y;
        int moves = Moves(t);
        t.Table.Selection.Set(new[] { "p1" });
        t.Table.Hand.Lift(at);
        await r.Frames(2);
        Check.That(t.Table.Hand.Holding, "the press takes the piece in hand");
        Check.That(node.Position.Y > restY + 1, $"lifted before any move: {node.Position.Y} over {restY}");
        t.Table.Hand.Drop();
        await r.Seconds(0.5);
        Check.That(!t.Table.Hand.Holding, "the release lets it go");
        Check.Equal(at, t.S.View.Find(U, "p1")!.Pos, "a click leaves the piece where it lay");
        Check.That(System.Math.Abs(node.Position.Y - restY) < 0.01f, $"set back down: {node.Position.Y} vs {restY}");
        Check.Equal(moves, Moves(t), "a click sends no move");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_marker_carried_with_the_piece_under_it_in_one_selection_lands_on_top_of_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 2);
        await r.Frame();
        t.S.Do(new MovePiece { Layer = U, Id = "p2", Pos = new Vec2(1, 0), Stack = 1, Y = OnTop });
        await r.Frames(5);
        t.Table.Selection.Set(new[] { "p2", "p1" });
        t.Table.Hand.Start(new Vec2(1, 0));
        t.Table.Hand.Move(new Vec2(1, 4));
        await r.Seconds(0.25);
        t.Table.Hand.Drop();
        await r.Frames(10);
        var top = t.S.View.Find(U, "p2")!;
        Check.That((top.Pos - new Vec2(1, 4)).Length < 0.3, $"the marker came along: {top.Pos}");
        Check.That(System.Math.Abs(top.Y - OnTop) < 0.05, $"the marker still sits on top: y {top.Y}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const double SlabThickness = 0.5, Snug = 0.05;

    static void Slabs(PackageStore store) =>
        store.RegisterDef(new PackManifest { Id = "slabs", Name = "Slabs" }, new PieceDef { Id = "slab", Name = "Slab", Size = new Size2(2, 2), Thickness = SlabThickness });

    static double MiddleSurface(OfflineTable t, PieceNode n)
    {
        var p = n.Piece;
        double rad = p.RotDeg * System.Math.PI / 180, w = n.Footprint.X, d = n.Footprint.Y;
        var along = new Vec2(-System.Math.Cos(rad), System.Math.Sin(rad));
        var back = new Vec2(-System.Math.Sin(rad), -System.Math.Cos(rad));
        var middle = n.MiddleAt(p.Pos, p.RotDeg);
        var above = t.S.View.Layer(U).Where(o => o.Y > p.Y + Snug).Select(o => t.Node(o.Id)).ToHashSet();
        double top = 0;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                top = System.Math.Max(top, t.Table.Hand.SurfaceY(middle + new Vec2(along.X * i * w * 0.25 + back.X * j * d * 0.25, along.Z * i * w * 0.25 + back.Z * j * d * 0.25), U, n, above));
        return top;
    }

    [NodeTest]
    static async Task A_flicked_piece_and_the_ones_it_shoves_rest_on_what_is_under_their_middles(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1, prepare: Slabs, arrange: g => g.Layers[U].AddRange(Enumerable.Range(0, 6)
            .Select(i => new PieceInstance { Id = "s" + i, Def = "slab", Pos = new Vec2(4 + i * 2.05, i % 2 * 0.9) })));
        await r.Frames(3);
        t.Table.Selection.Set(new[] { "p1" });
        const double FlickSpeed = 20, FlickFor = 0.06;
        double from = Godot.Time.GetTicksMsec() / 1000.0, gone;
        int moves = 0;
        t.Table.Hand.Start(new Vec2(1, 0));
        do
        {
            await r.Frame();
            gone = Godot.Time.GetTicksMsec() / 1000.0 - from;
            t.Table.Hand.Move(new Vec2(1 + FlickSpeed * gone, 0));
            moves++;
        } while (gone < FlickFor || moves < 3);
        t.Table.Hand.Drop();
        await r.Seconds(2.5);
        var flicked = t.S.View.Find(U, "p1")!;
        Check.That(flicked.Pos.X > 3, $"the flick carried the piece on: {flicked.Pos}");
        foreach (var p in t.S.View.Layer(U))
        {
            var n = t.Node(p.Id);
            Check.That(System.Math.Abs(p.Y - MiddleSurface(t, n)) < Snug, $"{p.Id} at y {p.Y} rests on what is under its middle, {MiddleSurface(t, n)}");
            Check.That(System.Math.Abs(n.Position.Y - n.BaseY(p)) < 0.01f, $"{p.Id} is drawn where it lies: {n.Position.Y} against {n.BaseY(p)}");
        }
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const int InHand = 6;

    [NodeTest]
    static async Task Pieces_held_still_are_not_placed_again_and_one_knocked_aside_is_put_back(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: InHand);
        await r.Frames(3);
        t.Table.Selection.Set(Enumerable.Range(1, InHand).Select(i => "p" + i));
        t.Table.Hand.Start(new Vec2(1, 0));
        t.Table.Hand.Move(new Vec2(1, 3));
        await r.Frames(3);
        Check.Equal(InHand, t.Table.Hand.Count, "all of them are in the hand");

        int placed = t.Table.Hand.PlacesWritten;
        await r.Frames(10);
        Check.Equal(placed, t.Table.Hand.PlacesWritten, "held still, no piece is placed again");

        var n = t.Node("p3");
        var hung = n.Position;
        n.Position += new Godot.Vector3(0.5f, 0.2f, 0);
        n.Scale *= 1.3f;
        await r.Frames(2);
        Check.That(n.Position.IsEqualApprox(hung) && n.Scale.IsEqualApprox(Godot.Vector3.One), $"a piece knocked aside in the hand is put back where the hand has it: {n.Position} against {hung}, size {n.Scale}");
        Check.Equal(placed + 1, t.Table.Hand.PlacesWritten, "and only that one is placed again");

        t.Table.Hand.Move(new Vec2(2, 3));
        await r.Frames(2);
        Check.Equal(placed + 1 + InHand, t.Table.Hand.PlacesWritten, "a move of the hand places each held piece once");
        Check.That(System.Math.Abs(n.Position.X - (hung.X + 1)) < 0.01f, $"and they went with it: {n.Position.X} from {hung.X}");
        int animating = r.GetTree().GetProcessedTweens().Count;
        float held = n.Position.Y;
        t.Table.Hand.Drop();
        Check.Equal(animating, r.GetTree().GetProcessedTweens().Count, "let go together, the pieces fall on the hand's one clock, not on an animation each");
        await r.Frames(2);
        Check.That(n.Position.Y < held + 0.001f, $"they are on their way down: {n.Position.Y} from {held}");
        await r.Seconds(0.5);
        Check.That(System.Math.Abs(n.Position.Y - n.BaseY(n.Piece)) < 0.01f && !n.Placed, $"and come to rest on the table: {n.Position.Y} against {n.BaseY(n.Piece)}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_piece_taken_off_the_table_or_made_anew_is_filed_by_place_at_once(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 3);
        await r.Frames(3);
        var gone = t.Node("p2");
        var at = gone.Piece.Pos;
        t.S.Do(new DeletePiece { Layer = U, Id = "p2" });
        Check.That(Godot.GodotObject.IsInstanceValid(gone), "the deleted piece's node lives to the end of the frame");
        Check.That(!t.Table.Near(at).Contains(gone), "yet it is no longer found near its place");

        var small = t.Node("p3");
        t.S.Do(new SetScale { Layer = U, Id = "p3", Scale = 2 });
        var near = t.Table.Near(small.Piece.Pos).Where(o => o.Piece.Id == "p3").ToList();
        Check.That(near.Count == 1 && near[0] != small && near[0] == t.Node("p3"), $"a piece made anew at another size is found once, as its new self: {near.Count}");
        await r.Frames(3);
        Check.That(!t.Table.Near(at).Any(o => o.Piece.Id == "p2") && t.Table.Near(small.Piece.Pos).Count(o => o.Piece.Id == "p3") == 1, "and so it stays once the old nodes are freed");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const int Crowd = 1500, Across = 40;
    const long SeatingAtMost = 24 * 1024;

    [NodeTest]
    static async Task Many_pieces_moved_at_once_are_seated_without_copying_the_whole_move_for_each(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1, arrange: g => g.Layers[U].AddRange(Enumerable.Range(0, Crowd)
            .Select(i => new PieceInstance { Id = "c" + i, Def = "x", Pos = new Vec2(10 + i % Across * 2, 10 + i / Across * 2) })));
        await r.Frames(3);
        var nodes = Enumerable.Range(0, Crowd).Select(i => t.Node("c" + i)).ToList();
        var moving = nodes.ToHashSet();
        t.Table.Hand.SeatedY(nodes[0], nodes[0].Piece.Pos, 180, moving);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        foreach (var n in nodes) t.Table.Hand.SeatedY(n, n.Piece.Pos + new Vec2(0.25, 0), 180, moving);
        long each = (System.GC.GetAllocatedBytesForCurrentThread() - before) / Crowd;
        Check.That(each < SeatingAtMost, $"seating each of {Crowd} pieces moved together took {each / 1024} KB: the whole move was copied for every piece");
        Check.Equal(Crowd, moving.Count, "the move is left as it was given");

        t.S.Do(new MovePiece { Layer = U, Id = "p1", Pos = nodes[0].Piece.Pos, Stack = 1, Y = OnTop });
        await r.Frames(5);
        var alone = new System.Collections.Generic.HashSet<PieceNode> { nodes[0] };
        double y = t.Table.Hand.SeatedY(nodes[0], nodes[0].Piece.Pos + new Vec2(0.25, 0), 180, alone);
        Check.That(alone.Count == 1 && alone.Contains(nodes[0]), "a piece with another riding on it is seated without the rider joining the move it was given");
        Check.Equal(0.0, y, "and it still rests on the ground, not on its own rider");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const int Marching = 1200, Piles = 40;
    const double OnSlab = SlabThickness - 0.03, Far = 200, Apart = 3;
    const long LettingGoAtMost = 200L * 1024 * 1024;

    [NodeTest]
    static async Task Many_pieces_carried_far_and_let_go_leave_stacked_pieces_that_stay_alone_and_bring_down_one_left_in_the_air(TestRunner r)
    {
        void Packs(PackageStore store)
        {
            Slabs(store);
            LandingMarkTests.Shapes(store);
        }
        var t = OfflineTable.Make(r, pieces: 1, prepare: Packs, arrange: g =>
        {
            g.Layers[U].AddRange(Enumerable.Range(0, Marching).Select(i => new PieceInstance { Id = "m" + i, Def = "ell", Pos = new Vec2(10 + i % Across * Apart, 10 + i / Across * Apart) }));
            for (int i = 0; i < Piles; i++)
            {
                g.Layers[U].Add(new PieceInstance { Id = "under" + i, Def = "slab", Pos = new Vec2(10 + i * 3, 0) });
                g.Layers[U].Add(new PieceInstance { Id = "top" + i, Def = "x", Pos = new Vec2(10 + i * 3, 0), Y = OnSlab });
            }
            g.Layers[U].Add(new PieceInstance { Id = "carrier", Def = "slab", Pos = new Vec2(4, 10), NotSticky = true });
            g.Layers[U].Add(new PieceInstance { Id = "left", Def = "x", Pos = new Vec2(4, 10), Y = OnSlab });
        });
        for (int i = 0; i < 240 && !(t.Node("m0").Model?.Mesh is { } mesh && MeshTops.Known(mesh) != null); i++) await r.Frame();
        await r.Frames(3);
        Check.That(t.Node($"m{Marching - 1}").Model?.Mesh != null, "the carried models are drawn");
        var carried = Enumerable.Range(0, Marching).Select(i => "m" + i).Append("carrier").ToList();
        t.Table.Selection.Set(carried);
        t.Table.Hand.Start(new Vec2(10, 10));
        t.Table.Hand.Move(new Vec2(10 + Far, 10));
        await r.Frames(2);
        Check.Equal(carried.Count, t.Table.Hand.Count, "the pieces picked are in the hand, and the one on the carrier is not");

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        t.Table.Hand.Drop();
        long spent = System.GC.GetAllocatedBytesForCurrentThread() - before;
        await r.Seconds(0.8);
        Check.That(spent < LettingGoAtMost, $"letting go of {carried.Count} pieces took {spent / (1024 * 1024)} MB: every stacked piece on the table was looked at for every piece set down");
        Check.That(System.Math.Abs(t.S.View.Find(U, "m7")!.Pos.X - (10 + 7 * Apart + Far)) < 0.01, $"they were set down where they were carried: {t.S.View.Find(U, "m7")!.Pos}");
        for (int i = 0; i < Piles; i++) Check.Equal(OnSlab, t.S.View.Find(U, "top" + i)!.Y, $"top{i} stays on the slab that stayed");
        Check.Equal(0.0, t.S.View.Find(U, "left")!.Y, "the piece left in the air where the carrier stood comes down to the table");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }
}
