using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>Which rooms and hallways a floor gets, and what happens if they do not fit.</summary>
public class FloorRoomsTests
{
    [Fact]
    public void Village_floors_get_a_hallway_only_if_they_need_one()
    {
        int hallways = 0;

        for (long seed = 0; seed < 500; seed++)
        {
            GenerationSettings settings = new() { Type = "Village" };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            if (!TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built))
            {
                continue;
            }

            foreach (IGrouping<int, PlannedRoom> floor in built!.Plan.Rooms.Where(room => room.Floor >= 0).GroupBy(room => room.Floor))
            {
                bool isBlocked = floor.Count() > 1 && !floor.Any(room => rules.GetRoom(room.Purpose).PassThrough);
                bool isLarge = floor.Count() >= 5 && !floor.Any(room => rules.GetRoom(room.Purpose).IsHall);
                int count = built.Plan.Hallways.Count(hallway => hallway.Floor == floor.Key);

                Assert.Equal(isBlocked || isLarge ? 1 : 0, count);
                hallways += count;
            }
        }

        Assert.True(hallways > 100);
    }

    [Theory]
    [InlineData(true, 0, 1)]
    [InlineData(false, 1, 0)]
    public void PreferHallways_decides_between_a_hallway_and_a_hall(bool preferHallways, int halls, int hallways)
    {
        TypeRules rules = BlockedFloorRules(requiredCells: 1);
        rules.HallwayWidth = new IntRange { Min = 1, Max = 1 };
        rules.PreferHallways = preferHallways;

        MapPlan plan = BuildBlockedFloor(rules).Plan;

        Assert.Equal(4, plan.Rooms.Count);
        Assert.Equal(halls, plan.Rooms.Count(room => room is { Purpose: "Lobby", Floor: 1 }));
        Assert.Equal(hallways, plan.Hallways.Count(hallway => hallway.Floor == 1));
    }

    [Fact]
    public void A_floor_gets_a_hall_if_there_are_no_hallways_and_a_hallway_if_no_room_can_become_a_hall()
    {
        TypeRules noHallways = BlockedFloorRules(requiredCells: 1);
        noHallways.PreferHallways = true;
        TypeRules noSpareRoom = BlockedFloorRules(requiredCells: 3);
        noSpareRoom.HallwayWidth = new IntRange { Min = 2, Max = 2 };

        Assert.Contains(BuildBlockedFloor(noHallways).Plan.Rooms, room => room is { Purpose: "Lobby", Floor: 1 });
        Assert.Equal(2, Assert.Single(BuildBlockedFloor(noSpareRoom).Plan.Hallways).Width);
    }

    [Fact]
    public void A_hall_can_take_the_place_of_a_room_on_a_floor_that_is_not_built_yet()
    {
        TypeRules rules = BlockedFloorRules(requiredCells: 2);
        rules.Rooms.Add(TestFloors.MakeRoom("Loft", passThrough: false, count: null, floor: 2));

        for (long seed = 0; seed < 50; seed++)
        {
            MapPlan plan = TestFloors.Build(
                rules, seed, ("Gate", 0), ("Cell", 1), ("Cell", 1), ("Loft", 2), ("Loft", 2)).Plan;

            Assert.Equal(["Cell", "Cell", "Lobby"],
                plan.Rooms.Where(room => room.Floor == 1).Select(room => room.Purpose).Order());
            Assert.Equal("Loft", Assert.Single(plan.Rooms, room => room.Floor == 2).Purpose);
        }
    }

    [Fact]
    public void Dead_ends_without_a_way_through_are_dropped_with_a_warning_or_are_an_error()
    {
        TypeRules optional = BlockedFloorRules(requiredCells: 1);
        optional.Rooms.RemoveAll(room => room.IsHall);
        TypeRules required = BlockedFloorRules(requiredCells: 3);
        required.Rooms.RemoveAll(room => room.IsHall);

        TestFloors.Built built = BuildBlockedFloor(optional);

        Assert.Single(built.Plan.Rooms, room => room.Floor == 1);
        Assert.Equal(2, built.Warnings.Count(warning => warning.Contains("left out")));
        Assert.Throws<ArgumentException>(() => BuildBlockedFloor(required));
    }

    [Fact]
    public void A_map_with_enough_area_but_the_wrong_shape_grows_on_its_shorter_side()
    {
        TypeRules rules = new() { Rooms = [TestFloors.MakeRoom("Chamber", passThrough: true, count: 3, floor: 0)] };
        rules.Rooms[0].ShortSide.Min = 5;
        rules.Rooms[0].Shapes = [RoomShape.Rectangle];

        // Three rooms of 5 x 5 have enough area here, but need 9 x 9 or 13 x 5 to fit side by side.
        TestFloors.Built built = Grow(rules, new Size(7, 12), "Chamber", "Chamber", "Chamber");

        Assert.Equal((9, 12), (built.Plan.Width, built.Plan.Height));
        Assert.Equal((9, 12), (built.Settings.MapHorizontalSize, built.Settings.MapVerticalSize));
        Assert.Equal(3, built.Plan.Rooms.Count);
    }

    [Fact]
    public void A_small_village_grows_instead_of_losing_a_room()
    {
        TypeRules rules = SettingsResolver.Resolve(1, new() { Type = "Village" }, RulesFolder.Shipped);
        TestFloors.Built built = Grow(rules, new Size(9, 9), "LivingRoom", "Kitchen", "Bedroom");

        Assert.InRange(built.Plan.Width * built.Plan.Height, 82, 100);
        Assert.Equal(3, built.Plan.Rooms.Count);
    }

    [Fact]
    public void A_floor_never_grows_past_twice_its_area_or_outside_its_limits()
    {
        GrowingSize free = new(new TypeRules(), new Size(6, 10), false, false, null);
        GrowingSize limited = new(new TypeRules(), new Size(6, 10), false, false, [new Rectangle(0, 0, 7, 11)]);
        GrowingSize set = new(new TypeRules(), new Size(6, 10), true, true, null);
        GrowingSize oneSide = new(new TypeRules(), new Size(6, 10), true, false, null);

        Assert.Equal(new Size(11, 10), GrowFully(free));
        Assert.Equal(new Size(7, 11), GrowFully(limited));
        Assert.Equal(new Size(6, 10), GrowFully(set));
        Assert.Equal(new Size(6, 20), GrowFully(oneSide));

        static Size GrowFully(GrowingSize size)
        {
            while (size.TryGrow())
            {
            }

            return size.Size;
        }
    }

    [Fact]
    public void The_longer_side_grows_if_the_shorter_one_would_break_LengthToWidth()
    {
        TypeRules rules = new() { LengthToWidth = new IntRange { Min = 2 } };
        GrowingSize size = new(rules, new Size(6, 12), false, false, null);

        Assert.True(size.TryGrow());
        Assert.Equal(new Size(6, 13), size.Size);
    }

    [Theory]
    [InlineData("Village", null, ConnectionType.Adjacent)]
    [InlineData("Village", 12, ConnectionType.Adjacent)]
    [InlineData("Default", null, ConnectionType.Adjacent)]
    [InlineData("Village", null, ConnectionType.Corridor)]
    [InlineData("Default", null, ConnectionType.Corridor)]
    public void Running_the_filled_in_settings_again_gives_the_same_floors(
        string type, int? numberOfRooms, ConnectionType connectionType)
    {
        int grown = 0;
        int ladders = 0;

        for (long seed = 0; seed < 800; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = type, NumberOfRooms = numberOfRooms, ConnectionType = connectionType
            };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            if (TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? first))
            {
                rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);
                Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? again));
                Assert.Equal(JsonConvert.SerializeObject(first!.Plan), JsonConvert.SerializeObject(again!.Plan));
                grown += first.Start != new Size(first.Plan.Width, first.Plan.Height) ? 1 : 0;
                ladders += first.Plan.FloorsWithLadderInAnyRoom.Count;
            }
        }

        // The seeds include maps that grew, and with many rooms also some that need a ladder in any room.
        Assert.True(grown > 0);
        Assert.True(ladders > 0 || numberOfRooms is null);
    }

    [Fact]
    public void Renaming_every_purpose_gives_the_same_maps()
    {
        for (long seed = 0; seed < 1000; seed++)
        {
            Assert.Equal(PlanVillage(seed, isRenamed: false), PlanVillage(seed, isRenamed: true));
        }

        // Purposes are replaced by their place in the type file, so only the names can differ.
        static string PlanVillage(long seed, bool isRenamed)
        {
            GenerationSettings settings = new() { Type = "Village" };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            for (int i = 0; isRenamed && i < rules.Rooms.Count; i++)
            {
                rules.Rooms[i].Purpose = $"Purpose{i}";
            }

            if (!TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built))
            {
                return "error";
            }

            built!.Plan.Rooms.ForEach(room => room.Purpose = $"{rules.Rooms.IndexOf(rules.GetRoom(room.Purpose))}");
            return JsonConvert.SerializeObject(built.Plan) + JsonConvert.SerializeObject(settings);
        }
    }

    [Fact]
    public void Rooms_get_a_compact_layout_before_one_is_lost()
    {
        TypeRules rules = BlockedFloorRules(requiredCells: 0);
        rules.HallwayWidth = new IntRange { Min = 1, Max = 3 };
        rules.PreferHallways = true;
        int builtWithWideRoll = 0;

        for (long seed = 0; seed < 100; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 2, BottomFloor = 0, TopFloor = 0, LargestFloorLevel = 0,
                ConnectionType = ConnectionType.Adjacent, FloorShape = FloorShape.Rectangle,
                MapHorizontalSize = 7, MapVerticalSize = 7
            };
            List<PlannedRoom> rooms = [new() { Id = 1, Purpose = "Cell" }, new() { Id = 2, Purpose = "Cell" }];
            TestFloors.Built built = TestFloors.Build(seed, settings, rules, rooms);

            // Two cells of 4 x 5 only fit beside a hallway that is 1 wide.
            Assert.Equal(2, built.Plan.Rooms.Count);
            Assert.Equal(1, Assert.Single(built.Plan.Hallways).Width);
            int rolled = SeededRandom.ForRoom(seed, GenerationStage.Hallways, 0).NextInt(1, 3);
            builtWithWideRoll += rolled > 1 ? 1 : 0;
        }

        Assert.True(builtWithWideRoll > 0);
    }

    [Fact]
    public void A_smaller_floor_does_not_keep_the_space_of_rooms_that_are_gone()
    {
        TypeRules rules = BlockedFloorRules(requiredCells: 1);
        rules.Rooms.RemoveAll(room => room.IsHall);

        for (long seed = 0; seed < 50; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 10, BottomFloor = 0, TopFloor = 1, LargestFloorLevel = 0,
                ConnectionType = ConnectionType.Adjacent, FloorShape = FloorShape.Rectangle
            };
            List<PlannedRoom> rooms = Enumerable.Range(1, 10)
                .Select(id => new PlannedRoom { Id = id, Purpose = id > 6 ? "Cell" : "Gate", Floor = id > 6 ? 1 : 0 })
                .ToList();
            PlannedRoom last = Assert.Single(
                TestFloors.Build(seed, settings, rules, rooms).Plan.Rooms, room => room.Floor == 1);

            // Four cells cannot be reached without a hallway, so three are dropped. Targets are 7 x 9 at most.
            Assert.InRange(last.Bounds.Width * last.Bounds.Height, 20, 80);
        }
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(30, 30, true)]
    [InlineData(30, null, true)]
    public void Rooms_over_their_range_only_give_a_warning_if_the_caller_set_the_size(
        int? width, int? height, bool isWarned)
    {
        int warnings = 0;

        for (long seed = 0; seed < 100; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = "Village", NumberOfRooms = 4, BottomFloor = 0, TopFloor = 0,
                MapHorizontalSize = width, MapVerticalSize = height
            };
            Assert.True(TestFloors.TryBuild(
                seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped), out TestFloors.Built? built));
            warnings += built!.Warnings.Count(warning => warning.Contains("larger than their ranges"));
        }

        Assert.Equal(isWarned, warnings > 0);
    }

    [Fact]
    public void Rooms_that_do_not_fit_move_to_a_floor_that_is_not_built_yet()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.Rooms[0].Count.Min = 2;
        int moved = 0;

        for (long seed = 0; seed < 100; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 8, BottomFloor = 0, TopFloor = 1, FloorShape = FloorShape.Rectangle,
                MapHorizontalSize = 9, MapVerticalSize = 9
            };
            List<PlannedRoom> rooms = TestFloors.PlanRooms(seed, settings, rules);
            Dictionary<int, int> before = rooms.ToDictionary(room => room.Id, room => room.Floor);
            FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
            SizePlanner.RollTargetSizes(seed, rules, rooms);
            workflows.ChooseFloorShape(rooms, settings);
            GrowingSize size = SizePlanner.ChooseMapSize(seed, settings, rules, workflows, rooms);
            MapPlan plan = new FloorBuilder(seed, settings, rules, workflows, size, []).Build(rooms);

            moved += plan.Rooms.Count(room => before[room.Id] == 0 && room.Floor == 1);
            Assert.DoesNotContain(plan.Rooms, room => before[room.Id] == 1 && room.Floor == 0);
            Assert.Contains(plan.Rooms, room => room.Floor == 0 && rules.GetRoom(room.Purpose).HasEntrance);
        }

        Assert.True(moved > 0);
    }

    [Fact]
    public void A_map_too_small_for_the_required_rooms_is_an_error()
    {
        GenerationSettings settings = new() { Type = "Village", MapHorizontalSize = 7, MapVerticalSize = 7 };
        TypeRules rules = SettingsResolver.Resolve(1, settings, RulesFolder.Shipped);

        Assert.False(TestFloors.TryBuild(1, settings, rules, out _));
    }

    /// <summary>Floor 1 is the largest and has three dead ends. Floor 0 has the way in.</summary>
    private static TestFloors.Built BuildBlockedFloor(TypeRules rules) =>
        TestFloors.Build(rules, 1, ("Gate", 0), ("Cell", 1), ("Cell", 1), ("Cell", 1));

    private static TypeRules BlockedFloorRules(int requiredCells) => new()
    {
        Rooms =
        [
            TestFloors.MakeRoom("Gate", passThrough: true, count: 1, floor: 0),
            TestFloors.MakeRoom("Cell", passThrough: false, count: requiredCells, floor: 1),
            TestFloors.MakeHall()
        ]
    };

    /// <summary>Builds floor 0 with these rooms on a map that starts with this size.</summary>
    private static TestFloors.Built Grow(TypeRules rules, Size start, params string[] purposes)
    {
        GenerationSettings settings = new()
        {
            NumberOfRooms = purposes.Length, BottomFloor = 0, TopFloor = 0, LargestFloorLevel = 0,
            ConnectionType = ConnectionType.Adjacent, FloorShape = FloorShape.Rectangle
        };
        return TestFloors.Build(1, settings, rules, purposes
            .Select((purpose, index) => new PlannedRoom { Id = index + 1, Purpose = purpose })
            .ToList(), start);
    }
}
