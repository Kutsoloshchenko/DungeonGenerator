using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

public class FloorPlannerTests
{
    private const int Seeds = 2000;

    [Fact]
    public void Village_follows_its_type_file()
    {
        for (long seed = 0; seed < Seeds; seed++)
        {
            (GenerationSettings settings, TypeRules rules, List<PlannedRoom> rooms) = Plan(seed, new() { Type = "Village" });

            Assert.InRange(settings.BottomFloor!.Value, -1, 0);
            Assert.InRange(settings.TopFloor!.Value, 0, 2);
            Assert.Equal(ConnectionType.Adjacent, settings.ConnectionType);
            Assert.Equal(settings.NumberOfRooms, rooms.Count);
            AssertFloorsFollowTheRules(settings, rules, rooms);
        }
    }

    [Fact]
    public void All_floor_ranges_are_used()
    {
        HashSet<(int?, int?)> ranges = [];

        for (long seed = 0; seed < Seeds; seed++)
        {
            GenerationSettings settings = Plan(seed, new() { Type = "Village" }).Settings;
            ranges.Add((settings.BottomFloor, settings.TopFloor));
        }

        Assert.Equal(6, ranges.Count);
    }

    [Fact]
    public void Running_the_filled_in_settings_again_gives_the_same_rooms()
    {
        GenerationSettings[] examples =
        [
            new() { Type = "Village" },
            new() { Type = "Village", TopFloor = 2 },
            new() { Type = "Village", BottomFloor = -1 },
            new() { Type = "Default", BottomFloor = -2 },
            new() { Type = "Default", LargestFloorLevel = 2 },
            new() { Type = "Village", LargestFloorLevel = -1 }
        ];

        foreach (GenerationSettings example in examples)
        {
            for (long seed = 0; seed < Seeds; seed++)
            {
                GenerationSettings settings = JsonConvert.DeserializeObject<GenerationSettings>(
                    JsonConvert.SerializeObject(example))!;

                string first = JsonConvert.SerializeObject(Plan(seed, settings).Rooms);
                string filledIn = JsonConvert.SerializeObject(settings);
                string again = JsonConvert.SerializeObject(Plan(seed, settings).Rooms);

                Assert.Equal(first, again);
                Assert.Equal(filledIn, JsonConvert.SerializeObject(settings));
            }
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(-3, 5)]
    public void Floors_set_by_the_caller_win_and_all_have_a_room(int bottom, int top)
    {
        for (long seed = 0; seed < 300; seed++)
        {
            (GenerationSettings settings, TypeRules rules, List<PlannedRoom> rooms) =
                Plan(seed, new() { Type = "Village", BottomFloor = bottom, TopFloor = top });

            Assert.Equal((bottom, top), (settings.BottomFloor, settings.TopFloor));
            AssertFloorsFollowTheRules(settings, rules, rooms);
        }
    }

    [Fact]
    public void Too_few_rooms_for_the_floors_is_an_error()
    {
        GenerationSettings settings = new() { Type = "Village", NumberOfRooms = 3, BottomFloor = -1, TopFloor = 1 };

        Assert.Contains("floor -1", Assert.Throws<ArgumentException>(() => Plan(1, settings)).Message);
    }

    [Fact]
    public void Floor_0_keeps_a_room_that_can_have_the_entrance()
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Gatehouse", Count = Exactly(1), HasEntrance = true },
            new RoomRules { Purpose = "Cell" });

        for (long seed = 0; seed < 200; seed++)
        {
            List<PlannedRoom> rooms = PlanRooms(seed, new() { NumberOfRooms = 5, BottomFloor = -1, TopFloor = 1 }, rules);

            Assert.Equal(0, rooms.Single(room => room.Purpose == "Gatehouse").Floor);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public void The_largest_floor_has_the_most_rooms_and_floor_0_keeps_the_way_in(int level)
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Gate", Count = Exactly(1), HasEntrance = true },
            new RoomRules { Purpose = "Cell", PassThrough = true });
        rules.LargestFloorLevel = level;

        for (long seed = 0; seed < 300; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 12, BottomFloor = -1, TopFloor = 2 };
            List<PlannedRoom> rooms = PlanRooms(seed, settings, rules);
            Dictionary<int, int> counts = rooms.CountBy(room => room.Floor).ToDictionary();

            Assert.Equal(level, settings.LargestFloorLevel);
            Assert.Equal(counts.Values.Max(), counts[level]);
            Assert.Equal(0, rooms.Single(room => room.Purpose == "Gate").Floor);
        }
    }

    [Theory]
    [InlineData(5, 2)]
    [InlineData(-4, -1)]
    [InlineData(1, 1)]
    public void The_closest_floor_is_the_largest_if_the_map_does_not_have_the_one_in_the_type_file(int level, int used)
    {
        TypeRules rules = MadeUpRules(new RoomRules { Purpose = "Cell", HasEntrance = true, PassThrough = true });
        rules.LargestFloorLevel = level;
        GenerationSettings settings = new() { NumberOfRooms = 6, BottomFloor = -1, TopFloor = 2 };

        PlanRooms(1, settings, rules);

        Assert.Equal(used, settings.LargestFloorLevel);
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(0)]
    [InlineData(5)]
    public void A_level_set_by_the_caller_wins_and_is_always_on_the_map(int level)
    {
        for (long seed = 0; seed < 300; seed++)
        {
            GenerationSettings settings = new() { Type = "Default", LargestFloorLevel = level };
            (_, _, List<PlannedRoom> rooms) = Plan(seed, settings);

            Assert.Equal(level, settings.LargestFloorLevel);
            Assert.InRange(level, settings.BottomFloor!.Value, settings.TopFloor!.Value);
            Assert.Contains(rooms, room => room.Floor == level);
        }
    }

    [Fact]
    public void Limits_per_floor_are_kept()
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Chapel", Weight = 5, MaxPerFloor = 1 },
            new RoomRules { Purpose = "Cell" });

        for (long seed = 0; seed < 200; seed++)
        {
            List<PlannedRoom> rooms = PlanRooms(seed, new() { NumberOfRooms = 8, BottomFloor = -2, TopFloor = 1 }, rules);

            Assert.All(rooms.Where(room => room.Purpose == "Chapel").CountBy(room => room.Floor),
                floor => Assert.Equal(1, floor.Value));
        }
    }

    [Fact]
    public void Underground_floors_use_their_own_connection_type()
    {
        TypeRules rules = new() { UndergroundConnectionTypes = [ConnectionType.Corridor] };
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };

        FloorWorkflows workflows = FloorWorkflows.Choose(1, settings, rules);
        Assert.IsType<CorridorWorkflow>(workflows.Get(-1));
        Assert.IsType<AdjacentWorkflow>(workflows.Get(0));

        rules.UndergroundConnectionTypes = [];
        Assert.IsType<AdjacentWorkflow>(FloorWorkflows.Choose(1, settings, rules).Get(-1));
    }

    [Fact]
    public void An_empty_list_of_connection_types_means_any_and_the_caller_wins()
    {
        HashSet<ConnectionType> rolled = [];

        for (long seed = 0; seed < 50; seed++)
        {
            rolled.Add(Plan(seed, new() { Type = "Default" }).Settings.ConnectionType);
        }

        Assert.Equal([ConnectionType.Corridor, ConnectionType.Adjacent], rolled.Order());
        Assert.Equal(ConnectionType.Corridor,
            Plan(1, new() { Type = "Village", ConnectionType = ConnectionType.Corridor }).Settings.ConnectionType);
    }

    private static void AssertFloorsFollowTheRules(
        GenerationSettings settings, TypeRules rules, List<PlannedRoom> rooms)
    {
        int floors = settings.TopFloor!.Value - settings.BottomFloor!.Value + 1;
        Assert.Equal(Enumerable.Range(settings.BottomFloor.Value, floors), rooms.Select(room => room.Floor).Distinct().Order());

        foreach (PlannedRoom room in rooms)
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            Assert.InRange(room.Floor, rule.OnFloors.Min ?? int.MinValue, rule.OnFloors.Max ?? int.MaxValue);
            Assert.True(!rule.TopFloorOnly || room.Floor == settings.TopFloor);
        }

        foreach (RoomRules rule in rules.Rooms.Where(rule => !rule.IsSecret))
        {
            int count = rooms.Count(room => room.Purpose == rule.Purpose);
            Assert.InRange(count, rule.Count.Min ?? 0, rule.Count.Max ?? int.MaxValue);
        }
    }

    private static (GenerationSettings Settings, TypeRules Rules, List<PlannedRoom> Rooms) Plan(
        long seed, GenerationSettings settings)
    {
        TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);
        return (settings, rules, PlanRooms(seed, settings, rules));
    }

    /// <summary>The normal rooms, with their floors.</summary>
    private static List<PlannedRoom> PlanRooms(long seed, GenerationSettings settings, TypeRules rules)
    {
        FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
        List<PlannedRoom> rooms = RoomListPlanner.Plan(seed, settings, rules, workflows).Where(room => !room.IsSecret).ToList();
        new FloorPlanner(seed, settings, rules, workflows, rooms).Plan();
        return rooms.Where(room => !room.IsSecret).ToList();
    }

    private static TypeRules MadeUpRules(params RoomRules[] rooms) => new() { Rooms = [.. rooms] };

    private static IntRange Exactly(int value) => new() { Min = value, Max = value };
}
