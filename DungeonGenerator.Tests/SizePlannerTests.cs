using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

public class SizePlannerTests
{
    [Theory]
    [InlineData("Village")]
    [InlineData("Default")]
    public void Target_sizes_are_within_the_ranges_of_the_type_file(string type)
    {
        for (long seed = 0; seed < 1000; seed++)
        {
            Planned map = Plan(seed, new() { Type = type });

            Assert.All(map.Rooms, room =>
            {
                RoomRules rule = map.Rules.GetRoom(room.Purpose);
                Assert.InRange(room.Bounds.Width, rule.ShortSide.Min!.Value, rule.ShortSide.Max!.Value);
                Assert.InRange(room.Bounds.Height, rule.LongSide.Min!.Value, rule.LongSide.Max!.Value);
                Assert.True(room.Bounds.Width <= room.Bounds.Height);
            });
        }
    }

    [Theory]
    [InlineData(FloorShape.Rectangle, 100)]
    [InlineData(FloorShape.LShape, 75)]
    [InlineData(FloorShape.TShape, 70)]
    [InlineData(FloorShape.UShape, 75)]
    public void An_adjacent_map_has_the_area_of_its_rooms_and_what_the_shape_leaves_out(FloorShape shape, int percent)
    {
        for (long seed = 0; seed < 300; seed++)
        {
            Planned map = PlanSizes(
                seed, new() { NumberOfRooms = 6, FloorShape = shape }, MadeUpRules(ConnectionType.Adjacent));

            // Rounding a side up adds less than one row of squares.
            int needed = map.Rooms.Sum(room => (room.Bounds.Width - 1) * (room.Bounds.Height - 1)) * 100 / percent;
            int longSide = Math.Max(map.Width, map.Height);
            Assert.InRange((map.Width - 1) * (map.Height - 1), needed, needed + longSide);
        }
    }

    [Fact]
    public void Village_maps_vary_and_are_at_most_twice_as_long_as_wide()
    {
        HashSet<(int, int)> sizes = [];
        int wide = 0;

        for (long seed = 0; seed < 1000; seed++)
        {
            Planned map = Plan(seed, new() { Type = "Village" });

            Assert.True(Math.Max(map.Width, map.Height) <= 2 * Math.Min(map.Width, map.Height));
            sizes.Add((map.Width, map.Height));
            wide += map.Width > map.Height ? 1 : 0;
        }

        Assert.True(sizes.Count > 50);
        Assert.InRange(wide, 350, 650);
    }

    [Fact]
    public void A_type_can_have_long_narrow_maps()
    {
        TypeRules rules = MadeUpRules(ConnectionType.Adjacent);
        rules.LengthToWidth = new IntRange { Min = 3 };

        for (long seed = 0; seed < 300; seed++)
        {
            Planned map = PlanSizes(seed, new() { NumberOfRooms = 8 }, rules);

            Assert.True(Math.Max(map.Width, map.Height) >= 3 * Math.Min(map.Width, map.Height));
        }
    }

    [Fact]
    public void The_closest_proportions_are_used_if_the_rooms_are_too_wide()
    {
        TypeRules rules = MadeUpRules(ConnectionType.Adjacent);
        rules.LengthToWidth = new IntRange { Min = 3 };

        for (long seed = 0; seed < 100; seed++)
        {
            // One room of 5 to 8 squares can never be three times longer than wide.
            Planned map = PlanSizes(seed, new() { NumberOfRooms = 1 }, rules);

            Assert.Equal(5, Math.Min(map.Width, map.Height));
        }
    }

    [Theory]
    [InlineData(5, 15)]
    [InlineData(20, 30)]
    [InlineData(40, 55)]
    public void Rooms_cover_as_much_of_a_corridor_map_as_the_type_says(int lowest, int highest)
    {
        TypeRules rules = MadeUpRules(ConnectionType.Corridor);
        rules.LengthToWidth = new IntRange { Max = 2 };
        rules.RoomCoverage = new IntRange { Min = lowest, Max = highest };

        for (long seed = 0; seed < 300; seed++)
        {
            // Rounding a side up can lower the coverage a little.
            Assert.InRange(GetCoverage(PlanSizes(seed, new() { NumberOfRooms = 6 }, rules)), lowest - 3, highest);
        }
    }

    [Fact]
    public void A_coverage_without_a_Min_uses_its_Max_and_a_Min_of_0_is_the_same()
    {
        TypeRules missing = MadeUpRules(ConnectionType.Corridor);
        missing.RoomCoverage = new IntRange { Max = 30 };
        TypeRules zero = MadeUpRules(ConnectionType.Corridor);
        zero.RoomCoverage = new IntRange { Min = 0, Max = 30 };

        for (long seed = 0; seed < 100; seed++)
        {
            Planned map = PlanSizes(seed, new() { NumberOfRooms = 6 }, missing);
            Planned same = PlanSizes(seed, new() { NumberOfRooms = 6 }, zero);

            Assert.InRange(GetCoverage(map), 27, 30);
            Assert.Equal((map.Width, map.Height), (same.Width, same.Height));
        }
    }

    [Theory]
    [InlineData(null, null, null, 1)]
    [InlineData(2, null, null, 2)]
    [InlineData(1, 3, null, 3)]
    [InlineData(1, 3, 2, 2)]
    [InlineData(3, 4, 2, 2)]
    [InlineData(1, 3, 5, 5)]
    public void Without_a_coverage_each_room_has_space_for_the_widest_corridor(
        int? min, int? max, int? maxFromSettings, int widest)
    {
        TypeRules rules = MadeUpRules(ConnectionType.Corridor);
        rules.CorridorWidth = new IntRange { Min = min, Max = max };
        Assert.Equal((Math.Min(min ?? 1, widest), widest), rules.GetCorridorWidth(maxFromSettings));

        for (long seed = 0; seed < 300; seed++)
        {
            Planned map = PlanSizes(
                seed, new() { NumberOfRooms = 6, MaxCorridorWidth = maxFromSettings }, rules);

            int needed = map.Rooms.Sum(room => (room.Bounds.Width + widest) * (room.Bounds.Height + widest));
            Assert.InRange(map.Width * map.Height, needed, needed + Math.Max(map.Width, map.Height));
        }
    }

    [Theory]
    [InlineData(18, 14)]
    [InlineData(20, null)]
    [InlineData(null, 11)]
    [InlineData(80, 80)]
    public void Sides_set_by_the_caller_are_kept_and_a_missing_one_matches(int? width, int? height)
    {
        for (long seed = 0; seed < 200; seed++)
        {
            Planned map = Plan(seed, new()
            {
                Type = "Village", FloorShape = FloorShape.Rectangle, MapHorizontalSize = width, MapVerticalSize = height
            });

            Assert.Equal(width ?? map.Width, map.Width);
            Assert.Equal(height ?? map.Height, map.Height);

            if (width is null || height is null)
            {
                int needed = map.Rooms.Where(room => room.Floor == 0)
                    .Sum(room => (room.Bounds.Width - 1) * (room.Bounds.Height - 1));
                Assert.True((map.Width - 1) * (map.Height - 1) >= needed);
            }
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void The_map_size_comes_from_the_largest_floor(int level)
    {
        TypeRules rules = MadeUpRules(ConnectionType.Adjacent);
        rules.LargestFloorLevel = level;

        for (long seed = 0; seed < 200; seed++)
        {
            Planned map = PlanSizes(seed,
                new() { NumberOfRooms = 9, BottomFloor = -1, TopFloor = 1, FloorShape = FloorShape.Rectangle }, rules);

            int needed = map.Rooms.Where(room => room.Floor == level)
                .Sum(room => (room.Bounds.Width - 1) * (room.Bounds.Height - 1));
            Assert.InRange((map.Width - 1) * (map.Height - 1), needed, needed + Math.Max(map.Width, map.Height));
        }
    }

    [Fact]
    public void Floor_shapes_come_from_the_type_file_and_the_caller_wins()
    {
        HashSet<FloorShape> village = [];
        HashSet<FloorShape> any = [];

        for (long seed = 0; seed < 300; seed++)
        {
            village.Add(Plan(seed, new() { Type = "Village" }).Settings.FloorShape);
            any.Add(Plan(seed, new() { Type = "Default", ConnectionType = ConnectionType.Adjacent }).Settings.FloorShape);

            GenerationSettings set = new() { Type = "Village", FloorShape = FloorShape.TShape };
            Assert.Equal(FloorShape.TShape, Plan(seed, set).Settings.FloorShape);
        }

        Assert.Equal([FloorShape.Rectangle, FloorShape.LShape], village.Order());
        Assert.Equal(4, any.Count);
    }

    [Theory]
    [InlineData(1, FloorShape.LShape)]
    [InlineData(1, FloorShape.TShape)]
    [InlineData(2, FloorShape.UShape)]
    public void A_floor_shape_needs_enough_rooms_that_can_be_passed_through(int openRooms, FloorShape shape)
    {
        TypeRules rules = MadeUpRules(ConnectionType.Adjacent);
        rules.Rooms[0].Count = new IntRange { Min = openRooms, Max = openRooms };
        rules.Rooms.Add(MadeUpRoom("Cell", passThrough: false));

        Assert.Throws<ArgumentException>(() => PlanSizes(1, new() { NumberOfRooms = 6, FloorShape = shape }, rules));

        for (long seed = 0; seed < 100; seed++)
        {
            Assert.NotEqual(shape, PlanSizes(seed, new() { NumberOfRooms = 6 }, rules).Settings.FloorShape);
        }
    }

    [Fact]
    public void Running_the_filled_in_settings_again_gives_the_same_sizes()
    {
        for (long seed = 0; seed < 500; seed++)
        {
            GenerationSettings settings = new() { Type = seed % 2 == 0 ? "Village" : "Default" };

            string first = JsonConvert.SerializeObject(Plan(seed, settings));
            string again = JsonConvert.SerializeObject(Plan(seed, settings));

            Assert.Equal(first, again);
        }
    }

    private static double GetCoverage(Planned map) =>
        100.0 * map.Rooms.Sum(room => room.Bounds.Width * room.Bounds.Height) / (map.Width * map.Height);

    private static Planned Plan(long seed, GenerationSettings settings) =>
        PlanSizes(seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));

    private static Planned PlanSizes(long seed, GenerationSettings settings, TypeRules rules)
    {
        FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
        List<PlannedRoom> rooms = RoomListPlanner.Plan(seed, settings, rules, workflows).Where(room => !room.IsSecret).ToList();
        new FloorPlanner(seed, settings, rules, workflows, rooms).Plan();
        SizePlanner.RollTargetSizes(seed, rules, rooms);
        workflows.ChooseFloorShape(rooms, settings);
        SizePlanner.ChooseMapSize(seed, settings, rules, workflows, rooms);
        return new Planned(settings, rules, rooms);
    }

    private static TypeRules MadeUpRules(ConnectionType connection) => new()
    {
        ConnectionTypes = [connection],
        Rooms = [MadeUpRoom("Chamber", passThrough: true)]
    };

    private static RoomRules MadeUpRoom(string purpose, bool passThrough) => new()
    {
        Purpose = purpose,
        HasEntrance = passThrough,
        PassThrough = passThrough,
        ShortSide = new IntRange { Min = 5, Max = 8 },
        LongSide = new IntRange { Min = 5, Max = 8 }
    };

    private sealed record Planned(GenerationSettings Settings, TypeRules Rules, List<PlannedRoom> Rooms)
    {
        public int Width => Settings.MapHorizontalSize!.Value;

        public int Height => Settings.MapVerticalSize!.Value;
    }
}
