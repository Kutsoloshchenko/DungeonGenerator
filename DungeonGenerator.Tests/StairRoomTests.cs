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

    /// <summary>Before the rooms are placed. Later, the stairs can move.</summary>
    [Fact]
    public void The_next_stairs_start_in_the_opposite_corner() => Assert.All(Enumerable.Range(1, 40), seed =>
    {
        Dictionary<int, StairsSpot> stairs = ChooseStairs(seed, _ => { });

        Assert.Contains(0, stairs.Keys);
        Assert.All(stairs.Where(pair => stairs.ContainsKey(pair.Key + 1)),
            pair => Assert.Equal(pair.Value.Corner.Opposite, stairs[pair.Key + 1].Corner));
    });

    [Fact]
    public void Most_stairs_of_a_finished_floor_are_in_opposite_corners()
    {
        List<HouseCorner[]> pairs = Enumerable.Range(1, 40)
            .Select(seed => Plan(seed, new() { TopFloor = 2, NumberOfRooms = 12, HiddenFloors = [] }))
            .Select(plan => plan.GetStairs(1).Where(stairs => stairs.Item.StartsWith("stairs"))
                .Select(stairs => GetCorner(plan, stairs)).ToArray())
            .Where(corners => corners.Length == 2).ToList();

        // They can move to another corner if the rooms do not fit, but never to the same one.
        Assert.All(pairs, corners => Assert.NotEqual(corners[0], corners[1]));
        Assert.InRange(pairs.Count(corners => corners[0].Opposite == corners[1]), pairs.Count * 2 / 3, pairs.Count);
        Assert.NotEmpty(pairs);

        static HouseCorner GetCorner(MapPlan plan, PlannedStairs stairs)
        {
            Rectangle floor = SquareGeometry.GetBounds(plan.GetUsedSquares(stairs.Floor));
            Rectangle place = SquareGeometry.GetBounds(stairs.Squares.ToHashSet());
            return new HouseCorner(
                place.Left + place.Right > floor.Left + floor.Right, place.Top + place.Bottom > floor.Top + floor.Bottom);
        }
    }

    [Fact]
    public void Nobody_has_to_cross_a_closed_room_to_get_from_stairs_to_stairs()
    {
        int found = 0;

        for (long seed = 1; seed <= 30; seed++)
        {
            MapPlan plan = Plan(seed, new() { NumberOfRooms = 6 });
            List<PlannedRoom> closed = plan.Rooms.Where(room => !room.IsSecret && room.Purpose.EndsWith("Bedroom")).ToList();

            // With one door, no route can lead through it.
            Assert.All(closed, room => Assert.InRange(
                room.Connections.Count(door => door.LeadsTo != ConnectionTarget.Outside && door.Door != "secret_door"), 0, 1));

            // The hallway between the stairs is never shorter than it is wide.
            Assert.All(plan.Hallways.Where(hallway => !hallway.IsLanding), hallway =>
            {
                Rectangle bounds = SquareGeometry.GetBounds(hallway.Squares);
                Assert.True(Math.Min(bounds.Width, bounds.Height) >= hallway.Width);
            });
            found += closed.Count(room => plan.Rooms.Count(other => other.Floor == room.Floor && !other.IsSecret) == 1
                && plan.GetStairs(room.Floor).Count(stairs => stairs.Item.StartsWith("stairs")) == 2);
        }

        Assert.NotEqual(0, found);
    }

    /// <remarks>A few houses have no place for another double door.</remarks>
    [Fact]
    public void Most_back_doors_are_double_doors()
    {
        List<MapPlan> plans = Enumerable.Range(1, 60).Select(seed => Plan(seed, new())).ToList();
        int small = plans.Count(plan => plan.Rooms.SelectMany(room => room.Connections)
            .Concat(plan.Hallways.SelectMany(hallway => hallway.Connections))
            .Any(door => door is { LeadsTo: ConnectionTarget.Outside, Door: "door" }));

        Assert.InRange(small, 0, plans.Count / 15);
    }

    // With this shape, some stairs become a ladder after the floor beside them has its stair room.
    [Fact]
    public void Every_stair_room_has_stairs() => Assert.All(Enumerable.Range(10, 11), seed =>
    {
        MapPlan plan = Plan(seed, new() { FloorShape = FloorShape.UShape });

        Assert.All(plan.Hallways.Where(hallway => hallway.IsLanding),
            hallway => Assert.Contains(plan.GetStairsSquares(hallway.Floor), hallway.Squares.Contains));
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

    private static MapPlan Plan(long seed, GenerationSettings settings)
    {
        settings.Type = "NobleHouse";
        return new MapPlannerService(seed, settings, SettingsService.Resolve(seed, settings, RulesFolder.Shipped)).Plan();
    }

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
