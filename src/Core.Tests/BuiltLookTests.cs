using KTable.Core.Model;

namespace KTable.Core.Tests;

public class BuiltLookTests
{
    static BuiltThing Town() => new()
    {
        Kind = BuiltKinds.Settlement,
        Parts = { BuiltSite.Block("house", new Spot(10, 10), new Spot(1, 0), 4, 2), BuiltSite.Block("barn", new Spot(20, 10), new Spot(1, 0), 6, 3) },
    };

    [Fact]
    public void A_building_moved_turned_sized_or_reshaped_keeps_the_look_of_where_it_first_stood()
    {
        var town = Town();
        var first = town.Parts[0].At.Take(2).ToList();
        Assert.Null(town.Parts[0].Look);
        var moved = BuiltThings.WithPartMoved(town, 0, 700, -300);
        Assert.Equal(first, moved.Parts[0].Look);
        Assert.NotEqual(first, moved.Parts[0].At.Take(2).ToList());
        Assert.Null(moved.Parts[1].Look);
        Assert.Null(town.Parts[0].Look);
        var again = BuiltThings.WithPartSized(BuiltThings.WithPartTurned(BuiltThings.WithPartMoved(moved, 0, 50, 50), 0, 1.1), 0, 1.3);
        Assert.Equal(first, again.Parts[0].Look);
        Assert.Equal(first, BuiltThings.WithPartStretched(town, 0, 6, 3).Parts[0].Look);
        Assert.Equal(first, PartHandles.WithPulled(town, 0, 1, new Spot(15, 10), 0.1).Parts[0].Look);
        Assert.Equal(first, again.Clone().Parts[0].Look);
    }

    [Fact]
    public void A_lone_building_keeps_its_look_when_the_whole_of_it_is_moved_or_turned_and_a_town_does_not_pin_its_houses()
    {
        var house = new BuiltThing { Kind = BuiltKinds.Building, Outline = BuiltGeometry.Flat([new Spot(10, 10).Stored, new Spot(12, 10).Stored]) };
        house.Parts.Add(BuiltSite.Block("house", new Spot(10, 10), new Spot(1, 0), 4, 2));
        var first = house.Parts[0].At.Take(2).ToList();
        Assert.Equal(first, BuiltGeometry.Moved(house, 400, 400).Parts[0].Look);
        Assert.Equal(first, BuiltThings.Turned(house, 0.5).Parts[0].Look);
        Assert.Null(BuiltGeometry.Moved(Town(), 400, 400).Parts[0].Look);
        Assert.Null(BuiltThings.Turned(Town(), 0.5).Parts[0].Look);
    }

    [Fact]
    public void The_look_is_saved_with_the_part_and_left_out_of_a_part_that_has_none()
    {
        var town = BuiltThings.WithPartMoved(Town(), 0, 700, -300);
        string saved = Json.Serialize(town);
        var back = Json.Deserialize<BuiltThing>(saved)!;
        Assert.Equal(town.Parts[0].Look, back.Parts[0].Look);
        Assert.Null(back.Parts[1].Look);
        Assert.Equal(1, saved.Split("\"look\"").Length - 1);
    }
}
