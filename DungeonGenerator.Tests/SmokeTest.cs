namespace DungeonGenerator.Tests;

/// <summary>One map from start to finish. It is run after every change, so it stays small and fast.</summary>
public class SmokeTest
{
    [Fact]
    public void A_village_with_a_cellar_and_an_upper_floor_is_planned()
    {
        GenerationSettings settings = new() { Type = "Village", NumberOfSecretRooms = 1, NumberOfSecretPaddings = 1 };
        TypeRules rules = SettingsResolver.Resolve(21, settings, RulesFolder.Shipped);

        MapPlan plan = new SmallestFirstPlanner(21, settings, rules).Plan();

        Assert.True(plan.BottomFloor < 0 && plan.TopFloor > 0);
        Assert.Contains(plan.Rooms.SelectMany(room => room.Connections), door => door.LeadsTo == ConnectionTarget.Outside);

        for (int floor = plan.BottomFloor; floor <= plan.TopFloor; floor++)
        {
            Assert.Contains(plan.Rooms, room => room.Floor == floor && room.Squares.Count > 0);
            Assert.True(floor == plan.TopFloor
                || plan.Stairs.Exists(stairs => stairs.Floor == floor && stairs.LeadsToFloor == floor + 1));
        }
    }
}
