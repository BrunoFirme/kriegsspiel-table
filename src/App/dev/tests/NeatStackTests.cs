using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class NeatStackTests
{
    const string U = Layers.Umpire;
    const double Near = 0.01, Level = 0.02;

    static readonly Vec2 To = new(8, 6), OverAnother = new(20, 0);

    static PieceInstance At(string id, string def, double x, double y, double rot = 0) => new() { Id = id, Label = id, Def = def, Pos = new Vec2(x, 0), Y = y, RotDeg = rot };

    static IEnumerable<(string Name, List<PieceInstance> Pieces)> Stacks()
    {
        yield return ("a leaning tower", Enumerable.Range(0, 5).Select(i => At("s" + i, "block", i * 0.3, i * 0.3, i * 10)).ToList());
        yield return ("a bridge", [At("s0", "small", -1.2, 0), At("s1", "small", 1.2, 0), At("s2", "board", 0, 0.3), At("s3", "block", 0, 0.5)]);
        yield return ("a wall", [At("s0", "block", 0, 0), At("s1", "block", 1, 0), At("s2", "block", 2, 0), At("s3", "block", 0.5, 0.3), At("s4", "block", 1.5, 0.3), At("s5", "block", 1, 0.6)]);
    }

    static void Kinds(PackageStore store)
    {
        var pack = new PackManifest { Id = "test", Name = "Test" };
        void Kind(string id, double wide, double thick) => store.RegisterDef(pack, new PieceDef { Id = id, Name = id, Kind = "flat", Size = new Size2(wide, Math.Min(wide, 1)), Thickness = thick });
        Kind("block", 1, 0.3);
        Kind("small", 0.5, 0.3);
        Kind("board", 3, 0.2);
    }

    static double Off(OfflineTable t, PieceInstance p)
    {
        var footing = new KTable.Client.Hand.Footing<PieceNode>(t.Table.Pieces.Grid.Around, _ => false, () => t.S.Ground);
        return p.Y <= 0 ? 0 : p.Y - footing.Settled(t.Node(p.Id), p.Pos, p.RotDeg, p.Y, []);
    }

    static async Task EachStays(TestRunner r, string what, Func<OfflineTable, List<PieceInstance>, Task> move, bool copied = false, bool uneven = false)
    {
        foreach (var (name, laid) in Stacks())
        {
            var t = OfflineTable.Make(r, pieces: 0, prepare: Kinds, arrange: g => g.Layers[U] = laid.Select(p => p.Clone()).Append(At("other", "block", OverAnother.X + 0.5, 0)).ToList());
            await r.Frames(3);
            t.Table.Rig.Frame(Coords.ToWorld(To), 10);
            t.Table.Selection.Set(laid.Select(p => p.Id));
            await move(t, laid);
            var now = laid.ToDictionary(p => p.Id, p => t.S.View.Layers[U].Last(x => x.Label == p.Id));
            Check.That(copied != laid.All(p => now[p.Id].Id == p.Id), $"{name} {what}: the pieces looked at are the {(copied ? "copies" : "pieces themselves")}");
            var (was, foot) = (laid[0], now["s0"]);
            Check.That(copied || (foot.Pos - was.Pos).Length + Math.Abs(foot.RotDeg - was.RotDeg) > 1, $"{name} {what} moved");
            double turned = (foot.RotDeg - was.RotDeg) * Math.PI / 180;
            foreach (var p in laid)
            {
                var (at, off) = (now[p.Id], p.Pos - was.Pos);
                var place = foot.Pos + KTable.Client.Hand.Formation.Turned(off, turned);
                Check.That((at.Pos - place).Length < Near && (uneven ? Math.Abs(Off(t, at)) < Level : Math.Abs(at.Y - foot.Y - p.Y) < Level), $"{name} {what}: {p.Id} is at {at.Pos} y {at.Y:0.00} for {place} y {foot.Y + p.Y:0.00}");
                Check.That(Math.Abs(Mathf.Wrap((float)(at.RotDeg - p.RotDeg - foot.RotDeg + was.RotDeg), -180, 180)) < 0.5, $"{name} {what}: {p.Id} keeps its turn, {at.RotDeg:0.0}");
            }
            Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
            t.Table.QueueFree();
            await r.Frames(2);
        }
    }

    static async Task Carry(TestRunner r, OfflineTable t, List<PieceInstance> laid, Vec2 to, double viewsPerSecond = 0, double turn = 0)
    {
        const double Swing = 0.15;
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
        foreach (var p in laid)
            Check.That(Math.Abs(t.Node(p.Id).Position.Y - t.Node("s0").Position.Y - p.Y) < Level, $"{p.Id} is seen in the hand at its height in the stack: {t.Node(p.Id).Position.Y - t.Node("s0").Position.Y:0.00} for {p.Y:0.00}");
        t.Table.Hand.Drop();
        watch.Restart();
        while (watch.Elapsed.TotalSeconds < 4 && (t.S.View.Find(U, "s0")!.Pos - laid[0].Pos).Length < Near) await r.Frame();
        await r.Frames(3);
    }

    [NodeTest]
    static Task A_stack_picked_up_as_a_selection_is_set_down_as_it_was(TestRunner r) => EachStays(r, "set down", (t, laid) => Carry(r, t, laid, To));

    [NodeTest]
    static Task A_stack_let_go_on_the_move_slides_as_one(TestRunner r) => EachStays(r, "let go on the move", (t, laid) => Carry(r, t, laid, To, viewsPerSecond: 1));

    [NodeTest]
    static Task A_thrown_stack_lands_as_it_was(TestRunner r) => EachStays(r, "thrown", (t, laid) => Carry(r, t, laid, To, viewsPerSecond: 2.5));

    [NodeTest]
    static Task A_stack_turned_in_the_hand_and_set_down_partly_on_another_piece_stays_as_it_was(TestRunner r) =>
        EachStays(r, "turned and set down on another", (t, laid) => Carry(r, t, laid, OverAnother, turn: 90), uneven: true);

    [NodeTest]
    static Task A_picked_stack_turned_with_the_wheel_and_nudged_stays_as_it_was(TestRunner r) => EachStays(r, "turned and nudged", async (t, laid) =>
    {
        for (int i = 0; i < 9; i++) t.Table.Poses.Turn(laid.Select(p => t.Node(p.Id)).ToList(), 10);
        t.Table.Poses.Flush();
        await r.Frames(3);
        t.Table.Poses.Nudge(new Vec2(4, 1));
        t.Table.Poses.Flush();
        await r.Frames(3);
    });

    [NodeTest]
    static Task A_copied_stack_is_pasted_as_it_was(TestRunner r) => EachStays(r, "pasted", async (t, _) =>
    {
        t.Table.Clip.Copy();
        t.Table.Clip.Paste(To);
        await r.Frames(3);
        t.S.UndoLast();
        await r.Frames(3);
        t.Table.Clip.Paste(OverAnother);
        await r.Frames(3);
    }, copied: true, uneven: true);

    [NodeTest]
    static async Task The_upper_part_of_a_stack_put_somewhere_with_another_piece_comes_down_to_what_is_there(TestRunner r)
    {
        var laid = Enumerable.Range(0, 4).Select(i => At("s" + i, "block", i * 0.1, i * 0.3)).Append(At("loose", "block", 5, 0)).ToList();
        foreach (var way in new[] { "carried", "nudged", "pasted" })
        {
            var t = OfflineTable.Make(r, pieces: 0, prepare: Kinds, arrange: g => g.Layers[U] = laid.Select(p => p.Clone()).ToList());
            await r.Frames(3);
            t.Table.Selection.Set(["loose", "s2", "s3"]);
            if (way == "carried")
            {
                t.Table.Hand.Start(default);
                t.Table.Hand.Move(To);
                await r.Seconds(0.25);
                t.Table.Hand.Drop();
            }
            else if (way == "nudged")
            {
                t.Table.Poses.Nudge(To);
                t.Table.Poses.Flush();
            }
            else
            {
                t.Table.Clip.Copy();
                t.Table.Clip.Paste(To);
            }
            await r.Frames(3);
            var now = laid.ToDictionary(p => p.Id, p => Math.Round(t.S.View.Layers[U].Last(x => x.Label == p.Id).Y, 2));
            Check.Equal("0 0 0.3", FormattableString.Invariant($"{now["loose"]} {now["s2"]} {now["s3"]}"), $"{way}: the pieces taken without what they stood on");
            Check.Equal("0 0.3", FormattableString.Invariant($"{now["s0"]} {now["s1"]}"), $"{way}: the ones left behind");
            Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
            t.Table.QueueFree();
            await r.Frames(2);
        }
    }
}
