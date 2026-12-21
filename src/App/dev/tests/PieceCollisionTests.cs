using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.App;

static class PieceCollisionTests
{
    const int Side = 64;
    const float Thick = 0.5f;

    static void DiamondToken(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "test.diamond", "assets");
        Directory.CreateDirectory(dir);
        var img = Image.CreateEmpty(Side, Side, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);
        for (int x = 0; x < Side; x++)
            for (int y = 0; y < Side; y++)
                if (Mathf.Abs(x + 0.5f - Side / 2f) + Mathf.Abs(y + 0.5f - Side / 2f) <= Side / 2f) img.SetPixel(x, y, Colors.Blue);
        img.SavePng(Path.Combine(dir, "diamond.png"));
        var pack = new PackManifest { Id = "test.diamond", Name = "Diamond" };
        pack.Assets["diamond"] = new AssetEntry { File = "assets/diamond.png", Kind = "image" };
        store.RegisterDef(pack, new PieceDef { Id = "diamond", Name = "Diamond token", Shape = "alpha", Size = new Size2(2, 2), Thickness = Thick, Image = "diamond" });
    }

    [NodeTest]
    static async Task A_cut_out_token_is_met_by_its_picture_from_the_side_never_by_the_box_around_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: DiamondToken, arrange: g => g.Layers[Layers.Umpire] = new List<PieceInstance> { new() { Id = "d", Def = "diamond", Pos = new Vec2(0, 0) } });
        var n = t.Node("d");
        for (int i = 0; i < 300 && n.Contains(new Vec2(0.9, 0.9)); i++) await r.Frame();
        Check.That(!n.Contains(new Vec2(0.9, 0.9)) && n.Contains(new Vec2(0, 0)), "the token's picture is read as its shape");
        float h = Thick / 2;
        Vector3 At(float x, float z) => n.ToGlobal(new Vector3(x, h, z));
        var corner = At(2.5f, -0.6f);
        Check.That(PieceLayer.RayMeets(n, corner, (At(-1.5f, 3.4f) - corner).Normalized()) == null, "a ray through the empty corner of its picture passes it by");
        var side = At(3, 3);
        var inward = (At(0, 0) - side).Normalized();
        var met = PieceLayer.RayMeets(n, side, inward) ?? throw new TestFailure("a ray from the side at the picture misses it");
        float edge = (At(0.5f, 0.5f) - side).Length(), box = (At(1, 1) - side).Length();
        Check.That(Mathf.Abs(met - edge) < 0.1f,$"it meets the picture's edge at {edge:0.00}, not the box at {box:0.00}: met at {met:0.00}");
        var above = n.ToGlobal(new Vector3(0, 3, 0));
        Check.That(PieceLayer.RayMeets(n, above, Vector3.Down) is { } top && top > 0 && top < 3,"a ray from above meets its top face");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    static void Marker(PackageStore store) =>
        store.RegisterDef(new PackManifest { Id = "test.marker", Name = "Marker" }, new PieceDef { Id = "marker", Name = "Marker", Shape = "circle", Size = new Size2(0.6, 0.6), Thickness = 0.05 });

    static async Task Carry(TestRunner r, OfflineTable t, string[] ids, Vec2 from, Vec2 to)
    {
        t.Table.Selection.Set(ids);
        t.Table.Hand.Start(from);
        t.Table.Hand.Move(to);
        await r.Seconds(0.25);
        t.Table.Hand.Drop();
        await r.Seconds(0.8);
    }

    [NodeTest]
    static async Task A_marker_set_on_a_cut_out_piece_off_its_middle_stays_on_it_alone_and_carried_with_it(TestRunner r)
    {
        const float Snug = 0.1f;
        void Both(PackageStore store)
        {
            DiamondToken(store);
            Marker(store);
        }
        var t = OfflineTable.Make(r, pieces: 0, prepare: Both, arrange: g => g.Layers[Layers.Umpire] = new List<PieceInstance>
        {
            new() { Id = "banner", Def = "diamond", Pos = new Vec2(0, 0) },
            new() { Id = "marker", Def = "marker", Pos = new Vec2(5, 0) },
        });
        var banner = t.Node("banner");
        for (int i = 0; i < 300 && banner.Contains(new Vec2(0.9, 0.9)); i++) await r.Frame();
        var edge = new Vec2(0.62, 0.62);
        Check.That(!banner.Contains(edge), "the marker's middle will lie off the banner's picture");
        await Carry(r, t, new[] { "marker" }, new Vec2(5, 0), edge);
        var marker = t.Node("marker");
        Check.That(marker.Piece.Y > Thick - Snug, $"set down over the banner's edge the marker rests on it: y {marker.Piece.Y}");
        Check.That(marker.Position.Y > banner.TopY - Snug, $"it is drawn on the banner, not on the table under it: {marker.Position.Y} against the banner's top {banner.TopY}");
        await Carry(r, t, new[] { "banner", "marker" }, new Vec2(0, 0), new Vec2(0, 6));
        marker = t.Node("marker");
        Check.That((marker.Piece.Pos - new Vec2(0.62, 6.62)).Length < Snug, $"carried with the banner it comes along: {marker.Piece.Pos}");
        Check.That(marker.Piece.Y > Thick - Snug && marker.Position.Y > t.Node("banner").TopY - Snug, $"it still lies on top: y {marker.Piece.Y}, drawn {marker.Position.Y}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task A_piece_turned_where_it_lies_on_another_stays_on_it_and_one_moved_onto_another_climbs_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, arrange: g => g.Layers[Layers.Umpire] = new List<PieceInstance>
        {
            new() { Id = "base", Def = "x", Pos = new Vec2(0, 0) },
            new() { Id = "top", Def = "x", Pos = new Vec2(0, 0), Y = 0.25 },
            new() { Id = "loose", Def = "x", Pos = new Vec2(4, 0) },
        });
        await r.Frames(2);
        var top = t.Node("top");
        t.Table.Poses.Turn(new[] { top }, 30);
        t.Table.Poses.Flush();
        await r.Frames(1);
        Check.That(Mathf.IsEqualApprox((float)top.Piece.Y, 0.25f) && Mathf.IsEqualApprox((float)top.Piece.RotDeg, 30), $"turned where it lies it keeps its height: y {top.Piece.Y}, turned to {top.Piece.RotDeg}");
        var loose = t.Node("loose");
        t.Table.Poses.Set(loose, new Vec2(0.1, 0), loose.Piece.RotDeg, loose.Piece.Scale);
        t.Table.Poses.Flush();
        await r.Frames(1);
        Check.That(loose.Piece.Y > 0.15, $"moved onto another it climbs it: y {loose.Piece.Y}");
        t.Table.Poses.Set(loose, new Vec2(6, 0), loose.Piece.RotDeg, loose.Piece.Scale);
        t.Table.Poses.Flush();
        await r.Frames(1);
        Check.That(loose.Piece.Y == 0, $"moved off onto the bare table it comes down: y {loose.Piece.Y}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    const float BoardThick = 0.1f, BlockThick = 0.6f, Felt = 0.03f, Close = 0.02f;
    const int LandingFrames = 60;

    static void Stackable(PackageStore store)
    {
        var pack = new PackManifest { Id = "test.stack", Name = "Stack" };
        store.RegisterDef(pack, new PieceDef { Id = "board", Name = "Board", Size = new Size2(5, 3), Thickness = BoardThick });
        store.RegisterDef(pack, new PieceDef { Id = "block", Name = "Block", Size = new Size2(1, 1), Thickness = BlockThick });
        store.RegisterDef(pack, new PieceDef { Id = "chit", Name = "Chit", Size = new Size2(0.6, 0.6), Thickness = 0.05 });
    }

    static void LiesOn(OfflineTable t, string over, string under, string when)
    {
        float drawn = t.Node(over).Position.Y, top = t.Node(under).TopY;
        Check.That(Mathf.Abs(drawn - top) < Close, $"{when} the {over} is drawn on the {under}: at {drawn:0.###}, the {under}'s top is {top:0.###}");
    }

    [NodeTest]
    static async Task A_piece_resting_on_a_thick_piece_by_its_edge_is_drawn_on_it_not_on_the_board_under_its_middle(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: Stackable, arrange: g => g.Layers[Layers.Umpire] = new List<PieceInstance>
        {
            new() { Id = "chit", Def = "chit", Pos = new Vec2(10, 0) },
            new() { Id = "board", Def = "board", Pos = new Vec2(0, 0) },
            new() { Id = "block", Def = "block", Pos = new Vec2(20, 0) },
        });
        await r.Frames(2);
        await Carry(r, t, new[] { "chit" }, new Vec2(10, 0), new Vec2(20.56, 0));
        Check.That(Mathf.Abs((float)t.Node("chit").Piece.Y - BlockThick) < Close, $"set over the block's edge the chit rests on it: y {t.Node("chit").Piece.Y}");
        LiesOn(t, "chit", "block", "with the bare table under its middle");
        await Carry(r, t, new[] { "block" }, new Vec2(20, 0), new Vec2(0, 0));
        Check.That(Mathf.Abs((float)t.Node("chit").Piece.Y - BlockThick - BoardThick) < Close, $"the chit rode the block onto the board: y {t.Node("chit").Piece.Y}");
        LiesOn(t, "block", "board", "carried onto the board");
        LiesOn(t, "chit", "block", "with the board under its middle");
        t.Table.Rebuild();
        await r.Frames(3);
        LiesOn(t, "chit", "block", "after the table is drawn afresh, as a load does,");
        await Carry(r, t, new[] { "chit" }, new Vec2(0.56, 0), new Vec2(10, 0));
        await Carry(r, t, new[] { "chit" }, new Vec2(10, 0), new Vec2(0.56, 0));
        LiesOn(t, "chit", "block", "set down there by hand");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }

    [NodeTest]
    static async Task Pieces_lying_on_a_piece_carried_a_short_way_or_set_down_where_it_was_come_down_with_it(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: Stackable, arrange: g => g.Layers[Layers.Umpire] = new List<PieceInstance>
        {
            new() { Id = "board", Def = "board", Pos = new Vec2(0, 0) },
            new() { Id = "block", Def = "block", Pos = new Vec2(0.5, 0.2), Y = BoardThick },
            new() { Id = "chit", Def = "chit", Pos = new Vec2(0.5, 0.2), Y = BoardThick + BlockThick },
        });
        await r.Frames(2);
        await Carry(r, t, new[] { "board" }, new Vec2(-2, 1), new Vec2(-1.6, 1));
        Check.That(Mathf.Abs((float)t.Node("block").Piece.Pos.X - 0.9f) < Close, $"the block rode the board: at {t.Node("block").Piece.Pos}");
        Check.That(Mathf.Abs(t.Node("board").Position.Y - Felt) < Close, $"the board is back on the table: {t.Node("board").Position.Y}");
        LiesOn(t, "block", "board", "carried a short way");
        LiesOn(t, "chit", "block", "carried a short way");
        t.Table.Selection.Set(new[] { "board" });
        t.Table.Hand.Lift(new Vec2(-1.6, 1));
        await r.Seconds(0.25);
        Check.That(t.Node("block").Position.Y > 1, $"lifted with the board the block hangs in the hand: {t.Node("block").Position.Y}");
        t.Table.Hand.Drop();
        await r.Seconds(0.8);
        LiesOn(t, "block", "board", "set down where it was");
        LiesOn(t, "chit", "block", "set down where it was");
        await Carry(r, t, new[] { "board" }, new Vec2(-1.6, 1), new Vec2(8, 1));
        LiesOn(t, "block", "board", "carried far");
        LiesOn(t, "chit", "block", "carried far");
        var from = t.Node("block").Piece.Pos;
        t.Table.Selection.Set(new[] { "block" });
        t.Table.Hand.Start(from);
        t.Table.Hand.Move(new Vec2(from.X + 9, from.Z));
        await r.Seconds(0.25);
        t.Table.Hand.Drop();
        float sunk = 0;
        for (int i = 0; i < LandingFrames; i++)
        {
            await r.Frame();
            sunk = Mathf.Max(sunk, t.Node("block").TopY - t.Node("chit").Position.Y);
        }
        Check.That(sunk < Close, $"coming down far away the chit never sinks into the block it rides: by {sunk:0.###}");
        Check.That(Mathf.Abs(t.Node("block").Position.Y - Felt) < Close, $"the block came down on the bare table: {t.Node("block").Position.Y}");
        LiesOn(t, "chit", "block", "carried off the board");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }
}
