using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Hand;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static partial class CardCastleTests
{
    const string Ruler = "ruler", Person = "person";
    const float RulerWide = 3, RulerLong = 30, RulerThick = 0.1f, Overlap = 0.3f;
    static readonly double Floor = Castle().First(p => p.Id == "f00").Y + Thick;
    static readonly Vec2 Room = new(0, -Pitch / 2);

    static PieceInstance Ramp()
    {
        double lean = Math.Asin(Floor / RulerLong);
        for (int i = 0; i < 20; i++) lean = Math.Asin((Floor + Overlap * Math.Tan(lean)) / RulerLong);
        var laid = Slant.Of(90, lean * 180 / Math.PI, 0, new System.Numerics.Vector3(RulerWide, RulerThick, RulerLong));
        var foot = Formation.Turned(new Vec2(0, 1), Math.PI / 2);
        return new PieceInstance { Id = Ruler, Label = Ruler, Def = Ruler, Pos = Room + new Vec2(foot.X * (Wide / 2 - Overlap + laid.Shadow.X), 0), RotDeg = 90, TiltX = lean * 180 / Math.PI };
    }

    static Vec2 RampFoot => Room + Formation.Turned(new Vec2(0, Wide / 2 + RulerLong + 1), Math.PI / 2);

    static OfflineTable WithPerson(TestRunner r, Vec2 at, double y) => Table(r, g =>
    {
        g.Layers[U].Add(Ramp());
        g.Layers[U].Add(new PieceInstance { Id = Person, Label = Person, Def = Person, Pos = at, Y = y });
    });

    static async Task Embody(TestRunner r, OfflineTable t)
    {
        t.Table.Walk.TakeControl(Person, t.Node(Person).TablePosition());
        t.Table.BodiesArrived([new BodyOf(Person, t.S.Me.PeerId, t.S.Me.Name, AvatarPose.NoColour)]);
        await r.Seconds(0.5);
    }

    static async Task<float> WalkTo(TestRunner r, OfflineTable t, Vec2 to, double most = 14)
    {
        var walk = t.Table.Walk;
        var goal = Coords.ToWorld(to);
        float Left() => new Vector2(walk.Feet.X - goal.X, walk.Feet.Z - goal.Z).Length();
        walk.Steer = () => new Steering(Mathf.Atan2(goal.X - walk.Feet.X, goal.Z - walk.Feet.Z), 0, new Vector2(0, 1), true);
        for (double seconds = 0; seconds < most && Left() > walk.Height * 0.25f; seconds += t.Table.GetProcessDeltaTime()) await r.Frame();
        walk.Steer = () => new Steering(0, 0, Vector2.Zero, false);
        await r.Seconds(1.2);
        return Left();
    }

    static void On(OfflineTable t, string what, double level)
    {
        float feet = t.Table.Walk.Feet.Y;
        Check.That(Math.Abs(feet - level) < 0.08, $"{what}: the person's feet are at {feet:0.00} for {level:0.00}");
        Check.That(Math.Abs(Now(t, Person).Y - level) < 0.08, $"{what}: their piece is at {Now(t, Person).Y:0.00} for {level:0.00}");
    }

    [NodeTest]
    static async Task A_person_walks_up_a_ruler_onto_a_castle_s_floor_and_down_again_and_no_card_moves(TestRunner r)
    {
        var t = WithPerson(r, RampFoot, 0);
        await r.Frames(3);
        Same(t, "with a ruler leaning on it");
        await Embody(r, t);
        On(t, "at the ruler's foot", 0);
        float left = await WalkTo(r, t, Room);
        Check.That(left < 0.6f, $"they get up to the first floor ({left:0.0} short, feet at {t.Table.Walk.Feet})");
        On(t, "on the first floor", Floor);
        left = await WalkTo(r, t, Room + Formation.Turned(new Vec2(0, -2), Math.PI / 2));
        Check.That(left < 0.6f, $"they cross it ({left:0.0} short)");
        On(t, "across the floor", Floor);
        left = await WalkTo(r, t, RampFoot);
        Check.That(left < 0.6f, $"and get down again ({left:0.0} short, feet at {t.Table.Walk.Feet})");
        On(t, "back on the table", 0);
        Same(t, "walked through");
        t.Table.Walk.Leave();
    }

    [NodeTest]
    static async Task A_person_in_a_castle_goes_with_it_when_it_is_carried_and_comes_down_when_their_floor_is_taken_away(TestRunner r)
    {
        var t = WithPerson(r, Room, Floor);
        await r.Frames(3);
        await Embody(r, t);
        On(t, "on the first floor", Floor);
        t.Table.Walk.SeeAsGod(true);
        await r.Frames(3);
        t.Table.Rig.Frame(Coords.ToWorld(To), 40);
        await Carry(r, t, All, To);
        await r.Seconds(0.8);
        t.Table.Walk.SeeAsGod(false);
        Same(t, "carried with a person in it");
        On(t, "carried with the castle", Floor);
        Check.That((Now(t, Person).Pos - Now(t, "f00").Pos).Length < 0.1, $"the person is where they stood: {Now(t, Person).Pos} on {Now(t, "f00").Pos}");
        float left = await WalkTo(r, t, Now(t, "f00").Pos + new Vec2(2, 0));
        Check.That(left < 0.6f, $"and walks on in it ({left:0.0} short)");
        On(t, "walking in the carried castle", Floor);
        t.S.Do(new Batch { Items = [new DeletePiece { Layer = U, Id = "f00" }] });
        await r.Seconds(2.5);
        On(t, "with the floor gone", 0);
        t.Table.Walk.Leave();
    }
}
