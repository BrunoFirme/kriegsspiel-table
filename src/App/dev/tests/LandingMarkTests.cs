using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class LandingMarkTests
{
    const string U = Layers.Umpire;
    const float Clear = 0.02f, Dark = 0.4f;

    internal static void Shapes(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "shapes", "assets");
        Directory.CreateDirectory(dir);
        var corners = new (double x, double z)[] { (0, 0), (2, 0), (2, 0.5), (0.5, 0.5), (0.5, 2), (0, 2) };
        var lines = corners.Select(c => FormattableString.Invariant($"v {c.x} 0 {c.z}")).Concat(corners.Select(c => FormattableString.Invariant($"v {c.x} 0.2 {c.z}"))).ToList();
        for (int i = 2; i < corners.Length; i++)
        {
            lines.Add($"f 1 {i + 1} {i}");
            lines.Add($"f 7 {i + 6} {i + 7}");
        }
        File.WriteAllLines(Path.Combine(dir, "ell.obj"), lines);
        var pack = new PackManifest { Id = "shapes", Name = "Shapes" };
        pack.Assets["ell"] = new AssetEntry { File = "assets/ell.obj", Kind = "mesh" };
        store.RegisterDef(pack, new PieceDef { Id = "ell", Name = "Ell", Kind = "model", Mesh = "ell", Size = new Size2(2, 2), Thickness = 0.2, Shape = "box" });
        store.RegisterDef(pack, new PieceDef { Id = "disc", Name = "Disc", Size = new Size2(1, 1), Shape = "circle" });
    }

    static float Alpha((Image image, Rect2 area) shadow, Vector2 local)
    {
        var (img, area) = shadow;
        var at = (local - area.Position) / area.Size * new Vector2(img.GetWidth(), img.GetHeight());
        return img.GetPixel(Mathf.Clamp((int)at.X, 0, img.GetWidth() - 1), Mathf.Clamp((int)at.Y, 0, img.GetHeight() - 1)).A;
    }

    static float Texel((Image image, Rect2 area) shadow) => shadow.area.Size.X / shadow.image.GetWidth();

    static async Task<OfflineTable> Table(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1, prepare: Shapes, arrange: g => g.Layers[U].AddRange(new[]
        {
            new PieceInstance { Id = "ell", Def = "ell", Pos = new Vec2(-4, 0) },
            new PieceInstance { Id = "down", Def = "ell", Pos = new Vec2(-4, 4), FaceDown = true },
            new PieceInstance { Id = "disc", Def = "disc", Pos = new Vec2(4, 0) },
        }));
        for (int i = 0; i < 120 && (t.Node("ell").Model?.Mesh == null || t.Node("down").Model?.Mesh == null); i++) await r.Frame();
        await r.Frames(2);
        return t;
    }

    [NodeTest]
    static async Task A_block_s_mark_is_its_footprint_filled_evenly_with_a_crisp_darker_edge(TestRunner r)
    {
        var t = await Table(r);
        var n = t.Node("p1");
        var shadow = TopShadow.Painted(n);
        float half = n.Footprint.X / 2, texel = Texel(shadow);
        Check.That(shadow.area.HasPoint(-n.Footprint / 2) && shadow.area.HasPoint(n.Footprint / 2 - Vector2.One * 0.001f), $"the mark covers the footprint {n.Footprint}: {shadow.area}");
        float middle = Alpha(shadow, Vector2.Zero);
        Check.That(middle > Dark * 0.9f && middle < 0.7f, $"the middle is an even shade: {middle}");
        float rim = Alpha(shadow, new Vector2(half - texel * 0.5f, 0));
        Check.That(rim > middle * 1.3f, $"the edge is drawn darker than the fill: {rim} against {middle}");
        Check.That(Alpha(shadow, new Vector2(half - texel * 3, 0)) > Dark, "three texels inside the edge is full shade");
        Check.That(Alpha(shadow, new Vector2(half + texel * 1.5f, 0)) < Clear, "a texel and a half outside it is clear");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_round_piece_throws_a_round_mark(TestRunner r)
    {
        var t = await Table(r);
        var shadow = TopShadow.Painted(t.Node("disc"));
        Check.That(Alpha(shadow, Vector2.Zero) > Dark, "the middle of the disc is dark");
        Check.That(Alpha(shadow, new Vector2(0.45f, 0.45f)) < Clear, "the corner of its square footprint is clear");
        Check.That(Alpha(shadow, new Vector2(0.45f, 0)) > Dark, "inside its rim is dark");
    }

    [NodeTest]
    static async Task A_model_throws_its_own_shape_seen_from_straight_above_mirrored_when_face_down(TestRunner r)
    {
        var t = await Table(r);
        foreach (var id in new[] { "ell", "down" })
        {
            var piece = t.Node(id);
            var shadow = TopShadow.Painted(piece);
            Vector2 Below(Vector3 inMesh)
            {
                var flat = new Basis(Vector3.Up, piece.Heading).Inverse() * (piece.Model!.GlobalTransform * inMesh - piece.GlobalPosition) / piece.Scale.X;
                return new Vector2(flat.X, flat.Z);
            }
            Check.That(Alpha(shadow, Below(new Vector3(1.75f, 0.1f, 0.25f))) > Dark && Alpha(shadow, Below(new Vector3(0.25f, 0.1f, 1.75f))) > Dark,
                $"{id}: the ground straight below both drawn arms of the L is dark");
            Check.That(Alpha(shadow, Below(new Vector3(1.5f, 0.1f, 1.5f))) < Clear, $"{id}: below the corner between them it is clear");
        }
        var up = TopShadow.Painted(t.Node("ell"));
        var down = TopShadow.Painted(t.Node("down"));
        Check.That(Alpha(up, new Vector2(-1.5f, -0.25f)) > Dark && Alpha(down, new Vector2(-1.5f, -0.25f)) < Clear, "turned face down, the L lies the other way round");

        t.Table.Selection.Set(new[] { "ell" });
        t.Table.Hand.Start(new Vec2(-4, 0));
        t.Table.Hand.Move(new Vec2(-4, 2));
        await r.Frames(3);
        var n = t.Node("ell");
        var mark = n.GetChildren().OfType<LandingMark>().SingleOrDefault() ?? throw new TestFailure("the held model has no mark");
        Check.That(mark.TextureAlbedo != null && mark.Area.IsEqualApprox(up.area), $"the mark under the held model is its shadow from above: {mark.Area} against {up.area}");
        Check.That(Mathf.IsEqualApprox(mark.Size.X, up.area.Size.X * n.Scale.X) && Mathf.IsEqualApprox(mark.Size.Z, up.area.Size.Y * n.Scale.X), $"at its size: {mark.Size}");
        t.Table.Hand.Drop();
        await r.Frames(5);
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const int Alike = 24;
    const float Near = 2e-3f, Turned = 1e-3f;

    [NodeTest]
    static async Task Pieces_alike_lifted_together_wear_one_shadow_painted_once(TestRunner r)
    {
        var ids = Enumerable.Range(0, Alike).Select(i => "like" + i).ToArray();
        var t = OfflineTable.Make(r, pieces: 1, prepare: Shapes, arrange: g => g.Layers[U].AddRange(
            ids.Select((id, i) => new PieceInstance { Id = id, Def = "ell", Pos = new Vec2(-30 + i * 3, 8) })));
        for (int i = 0; i < 120 && ids.Any(id => t.Node(id).Model?.Mesh == null); i++) await r.Frame();
        await r.Frames(2);
        List<LandingMark> Lifted()
        {
            t.Table.Selection.Set(ids);
            t.Table.Hand.Start(new Vec2(-30, 8));
            t.Table.Hand.Move(new Vec2(-30, 10));
            return ids.Select(id => t.Node(id).GetChildren().OfType<LandingMark>().SingleOrDefault() ?? throw new TestFailure($"{id} has no mark in the hand")).ToList();
        }

        int before = TopShadow.Gathered;
        var marks = Lifted();
        await r.Frames(3);
        Check.That(TopShadow.Gathered - before <= 1, $"{Alike} pieces of one look had their shadow gathered {TopShadow.Gathered - before} times");
        Check.That(marks[0].TextureAlbedo != null && marks.All(m => m.TextureAlbedo == marks[0].TextureAlbedo), "they all wear the same shadow");
        t.Table.Hand.Drop();
        await r.Seconds(0.6);

        before = TopShadow.Gathered;
        Lifted();
        await r.Frames(3);
        Check.Equal(0, TopShadow.Gathered - before, "lifted again, nothing is gathered anew");
        t.Table.Hand.Drop();
        await r.Frames(5);
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    static LandingMark MarkOf(PieceNode n) =>
        n.GetChildren().OfType<LandingMark>().SingleOrDefault(m => !m.IsQueuedForDeletion()) ?? throw new TestFailure($"{n.Piece.Id} has no mark");

    static void LiesLevelUnder(PieceNode n, string when)
    {
        var mark = MarkOf(n);
        float k = n.Scale.X, reach = LandingMark.Reach + (float)n.Piece.Aloft;
        var turn = new Basis(Vector3.Up, n.Heading);
        var middle = mark.Area.GetCenter();
        var under = n.GlobalPosition - Vector3.Up * n.LiftY + turn * new Vector3(middle.X * k, 0, middle.Y * k);
        var at = mark.GlobalTransform;
        float off = Enumerable.Range(0, 3).Max(i => (at.Basis[i] - turn[i]).Length());
        Check.That(off < Turned, $"{when}: the mark of {n.Piece.Id} lies level and turned as the piece is, off by {off}");
        float away = at.Origin.DistanceTo(under - Vector3.Up * (reach / 2 + LandingMark.Gap));
        Check.That(away < Near, $"{when}: the mark of {n.Piece.Id} sits under it, off by {away}");
        var size = new Vector3(mark.Area.Size.X * k, reach, mark.Area.Size.Y * k);
        Check.That((mark.Size - size).Length() < Near, $"{when}: the mark of {n.Piece.Id} is the piece's size and reaches the ground: {mark.Size} against {size}");
    }

    [NodeTest]
    static async Task A_mark_keeps_level_under_a_piece_moved_and_turned_in_the_hand_without_being_aimed_again(TestRunner r)
    {
        var t = await Table(r);
        t.S.Do(new TiltPiece { Layer = U, Id = "disc", X = 25, Z = 10 });
        await r.Frames(3);
        var held = new[] { "ell", "down", "disc" };
        t.Table.Selection.Set(held);
        t.Table.Hand.Start(new Vec2(-4, 0));
        t.Table.Hand.Move(new Vec2(-4, 2));
        await r.Frames(3);
        foreach (var id in held)
        {
            LiesLevelUnder(t.Node(id), "lifted");
            Check.That(!MarkOf(t.Node(id)).IsProcessing(), $"the mark of {id} does no work of its own each frame");
        }
        Check.That(t.Node("disc").Piece.HasTilt && t.Node("down").Piece.FaceDown, "one of them is tilted and one lies face down");

        int aimed = LandingMark.Fits;
        for (int i = 1; i <= 5; i++)
        {
            t.Table.Hand.Move(new Vec2(-4 + i * 1.3, 2 + i * 0.7));
            await r.Frame();
            foreach (var id in held) LiesLevelUnder(t.Node(id), $"moved {i}");
        }
        Check.Equal(aimed, LandingMark.Fits, "moved by the hand, no mark is aimed again");

        t.Table.Hand.Rotate(37);
        await r.Frames(2);
        foreach (var id in held) LiesLevelUnder(t.Node(id), "turned in the hand");
        Check.Equal(aimed, LandingMark.Fits, "turned by the hand, no mark is aimed again");

        t.Table.Hand.Drop();
        await r.Seconds(0.6);
        Check.That(held.All(id => !t.Node(id).GetChildren().OfType<LandingMark>().Any(m => !m.IsQueuedForDeletion())), "set down, the marks are gone");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    [NodeTest]
    static async Task A_flying_piece_s_mark_keeps_under_it_when_it_is_moved_turned_sized_and_sent_higher(TestRunner r)
    {
        var t = await Table(r);
        t.S.Do(new SetPieceOption { Layer = U, Id = "ell", Name = PieceOptions.Flies, Value = true });
        await r.Frames(3);
        LiesLevelUnder(t.Node("ell"), "flying");

        t.S.Do(new MovePiece { Layer = U, Id = "ell", Pos = new Vec2(-7, 3), RotDeg = 250 });
        await r.Seconds(GlideSettles);
        LiesLevelUnder(t.Node("ell"), "moved and turned on the table");

        t.S.Do(new SetAltitude { Layer = U, Id = "ell", Value = 12 });
        await r.Frames(3);
        LiesLevelUnder(t.Node("ell"), "sent higher");
        Check.That(MarkOf(t.Node("ell")).Size.Y > 12, "its mark reaches down the whole of its height");

        t.Table.Selection.Set(new[] { "ell" });
        t.Table.Poses.ScaleSmooth(1.5);
        await r.Frame();
        Check.That(Mathf.Abs(t.Node("ell").Scale.X - 1.5f) < Near, $"it shows half as large again before the size is sent: {t.Node("ell").Scale}");
        LiesLevelUnder(t.Node("ell"), "shown larger");
        await r.Seconds(SizeSettles);
        LiesLevelUnder(t.Node("ell"), "made larger");
        Check.Equal(1.5, t.S.View.Find(U, "ell")!.Scale, "the size was sent");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }

    const double GlideSettles = 2, SizeSettles = 1.5;
}
