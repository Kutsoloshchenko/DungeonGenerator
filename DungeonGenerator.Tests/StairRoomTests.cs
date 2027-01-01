using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>Stairs in rooms of their own. NobleHouse is the type that has them.</summary>
public class StairRoomTests
{
    [Fact]
    public void Stairs_are_in_a_closed_room_in_a_corner() => Assert.All(Enumerable.Range(1, 40), seed =>
    {
        (GenerationSettings settings, TypeRules rules) = Resolve(seed);
        MapPlan plan = new MapPlannerService(seed, settings, rules).Plan();

        foreach (PlannedStairs stairs in plan.Stairs.Where(stairs => stairs.Item.StartsWith("stairs")))
        {
            PlannedCorridor room = Assert.Single(plan.Hallways,
                hallway => hallway.Floor == stairs.Floor && stairs.Squares.All(hallway.Squares.Contains));
            Assert.True(room.IsLanding);
            Assert.NotEmpty(room.Connections);
            Assert.Subset(room.Squares, stairs.InFront.ToHashSet());

            // The largest floor can have another shape, and then the other floors are only over a part of it.
            if (stairs.Floor != settings.LargestFloorLevel)
            {
                Rectangle floor = SquareGeometry.GetBounds(plan.GetUsedSquares(stairs.Floor));
                Assert.Contains(HouseCorner.All, corner => room.Squares.Contains(corner.GetSquare(floor)));
            }
        }
    });

    [Fact]
    public void The_next_stairs_start_in_the_opposite_corner() => Assert.All(Enumerable.Range(1, 40), seed =>
    {
        Dictionary<int, StairsSpot> stairs = ChooseStairs(seed, _ => { });

        Assert.Contains(0, stairs.Keys);
        Assert.All(stairs.Where(pair => stairs.ContainsKey(pair.Key + 1)),
            pair => Assert.Equal(pair.Value.Corner.Opposite, stairs[pair.Key + 1].Corner));
    });

    [Fact]
    public void A_floor_with_only_rooms_that_prefer_a_ladder_has_no_stairs_to_it() => Assert.All(Enumerable.Range(1, 10), seed =>
    {
        Assert.Empty(ChooseStairs(seed, rules => rules.Rooms.ForEach(room => room.PrefersLadder = true)));

        // One other room is enough for stairs. Every house has bedrooms on its normal upper floors, so an attic above them and the
        // floor below floor 0 are left.
        Dictionary<int, StairsSpot> stairs = ChooseStairs(seed, rules =>
            rules.Rooms.ForEach(room =>
                room.PrefersLadder = room.TopFloorOnly || room.Purpose == "ServantBedroom" || room.OnFloors.Max < 0));
        Assert.Contains(0, stairs.Keys);
        Assert.DoesNotContain(-1, stairs.Keys);
        Assert.DoesNotContain(2, stairs.Keys);
    });

    private static (GenerationSettings, TypeRules) Resolve(long seed)
    {
        GenerationSettings settings = new() { Type = "NobleHouse", BottomFloor = -1, TopFloor = 2, NumberOfRooms = 12, HiddenFloors = [] };
        return (settings, SettingsService.Resolve(seed, settings, RulesFolder.Shipped));
    }

    /// <summary>The stairs of a house before its rooms are placed, by the number of the lower floor.</summary>
    private static Dictionary<int, StairsSpot> ChooseStairs(long seed, Action<TypeRules> change)
    {
        (GenerationSettings settings, TypeRules rules) = Resolve(seed);
        change(rules);
        FloorGenerators generators = FloorGenerators.Choose(seed, settings, rules);
        StandardObjects.AddSecrets(rules, generators);
        MapRooms rooms = new RoomChoiceService(seed, settings, rules, generators, []).ChooseRooms();
        MapDraft map = new(seed, rules, generators, rooms);
        new StairsPlanner(seed, rules, map).Choose();
        return map.Stairs;
    }
}
