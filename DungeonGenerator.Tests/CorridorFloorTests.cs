using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>Floors where corridors link the rooms.</summary>
public class CorridorFloorTests
{
    private static readonly Size[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    [Theory]
    [InlineData("Village", null, ConnectionType.Corridor)]
    [InlineData("Village", 12, ConnectionType.Corridor)]
    [InlineData("Village", 12, ConnectionType.None)]
    [InlineData("Default", null, ConnectionType.Corridor)]
    [InlineData("Default", 15, ConnectionType.Corridor)]
    public void Corridor_floors_follow_the_rules(string type, int? numberOfRooms, ConnectionType connectionType)
    {
        int errors = 0;
        int corridors = 0;

        for (long seed = 0; seed < 400; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = type, NumberOfRooms = numberOfRooms, ConnectionType = connectionType
            };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            if (!TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built))
            {
                errors++;
                continue;
            }

            AssertCorridorFloors(seed, built!, rules);
            corridors += built!.Plan.Corridors.Count;
        }

        Assert.InRange(errors, 0, 3);
        Assert.True(corridors > 100);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    public void Made_up_corridor_floors_follow_the_rules(int largest)
    {
        TypeRules rules = CorridorRules();
        rules.LargestFloorLevel = largest;
        rules.CorridorWidth = new IntRange { Min = 2, Max = 5 };
        rules.FloorLinks = [FloorLink.Stairs, FloorLink.Ladder];
        rules.Doors = ["double_door", "open_doorway"];
        rules.GetRoom("Cell").Doors = ["gate", "door"];

        for (long seed = 0; seed < 300; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 14, BottomFloor = -1, TopFloor = 2 };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");
            AssertCorridorFloors(seed, built!, rules);
        }
    }

    [Fact]
    public void Corridor_and_adjacent_floors_can_be_on_one_map()
    {
        TypeRules rules = CorridorRules();
        rules.ConnectionTypes = [ConnectionType.Corridor];
        rules.UndergroundConnectionTypes = [ConnectionType.Adjacent];

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 12, BottomFloor = -1, TopFloor = 0 };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");
            Assert.All(built!.Plan.Corridors, corridor => Assert.Equal(0, corridor.Floor));
            AssertCorridorFloors(seed, built, rules);
        }
    }

    [Theory]
    [InlineData(null, 2, 4)]
    [InlineData(3, 2, 3)]
    [InlineData(1, 1, 1)]
    public void Corridor_widths_come_from_the_type_and_the_caller_can_limit_them(int? maxFromSettings, int min, int max)
    {
        TypeRules rules = CorridorRules();
        rules.CorridorWidth = new IntRange { Min = 2, Max = 4 };
        HashSet<int> widths = [];

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 8, BottomFloor = 0, TopFloor = 0, MaxCorridorWidth = maxFromSettings
            };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built));
            widths.UnionWith(built!.Plan.Corridors.Select(corridor => corridor.Width));
        }

        Assert.Equal(Enumerable.Range(min, max - min + 1), widths.Order());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void L_shapes_have_arms_that_are_wide_enough(int minArmWidth)
    {
        TypeRules rules = CorridorRules();
        rules.Rooms.ForEach(room => room.MinArmWidth = minArmWidth);
        HashSet<int> narrowest = [];

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 8, BottomFloor = 0, TopFloor = 0 };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built));

            foreach (PlannedRoom room in built!.Plan.Rooms.Where(room => room.Shape == RoomShape.LShape))
            {
                Assert.True(room.Squares.Count < room.Bounds.Width * room.Bounds.Height);
                HashSet<Point> inside = FloorLayout.GetFloor(room.Squares);
                narrowest.Add(Math.Min(
                    inside.CountBy(square => square.X).Min(column => column.Value),
                    inside.CountBy(square => square.Y).Min(row => row.Value)));
            }
        }

        Assert.Equal(minArmWidth, narrowest.Min());
    }

    [Fact]
    public void Some_floors_have_loops_and_some_do_not()
    {
        int withLoop = 0;

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 14, BottomFloor = 0, TopFloor = 0 };
            Assert.True(TestFloors.TryBuild(seed, settings, CorridorRules(), out TestFloors.Built? built));
            List<PlannedCorridor> corridors = built!.Plan.Corridors;
            int links = corridors.Sum(first => corridors.Count(second =>
                corridors.IndexOf(first) < corridors.IndexOf(second) && AreLinked(first, second)));

            // Without a loop there is always one link less than there are corridors.
            Assert.True(links >= corridors.Count - 1);
            withLoop += links >= corridors.Count ? 1 : 0;
        }

        Assert.InRange(withLoop, 20, 180);
    }

    [Fact]
    public void A_floor_with_one_room_has_no_corridor()
    {
        TypeRules rules = CorridorRules();
        GenerationSettings settings = new()
        {
            NumberOfRooms = 1, BottomFloor = 0, TopFloor = 0, LargestFloorLevel = 0, ConnectionType = ConnectionType.Corridor
        };

        MapPlan plan = TestFloors.Build(1, settings, rules, [new() { Id = 1, Purpose = "Chamber" }]).Plan;

        Assert.Empty(plan.Corridors);
        Assert.Equal(ConnectionTarget.Outside, Assert.Single(Assert.Single(plan.Rooms).Connections).LeadsTo);
    }

    [Theory]
    [InlineData(30, 8)]
    [InlineData(8, 30)]
    public void Rooms_that_do_not_fit_on_both_sides_of_a_corridor_go_in_one_row(int width, int height)
    {
        TypeRules rules = CorridorRules();
        rules.CorridorWidth = new IntRange { Min = 1, Max = 3 };

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 6, BottomFloor = 0, TopFloor = 0, MapHorizontalSize = width, MapVerticalSize = height
            };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");
            AssertCorridorFloors(seed, built!, rules);

            PlannedCorridor corridor = Assert.Single(built!.Plan.Corridors);
            Assert.Equal((1, width > height), (corridor.Width, corridor.IsHorizontal));
            Assert.Equal(6, built.Plan.Rooms.Count);
            Assert.All(built.Plan.Rooms, room => Assert.Equal(RoomShape.Rectangle, room.Shape));
        }
    }

    [Fact]
    public void A_row_lies_across_the_space_if_it_does_not_fit_along_it()
    {
        // Two rooms of 4 x 5 next to each other need 8 x 5 or 10 x 4, and beside them a corridor and its wall.
        TypeRules rules = CorridorRules();
        List<PlannedRoom> rooms = Enumerable.Range(1, 2)
            .Select(id => new PlannedRoom { Id = id, Purpose = "Chamber", Bounds = new Rectangle(0, 0, 4, 5) })
            .ToList();

        Assert.True(CutRow(8, 7)!.Corridors[0].IsHorizontal);
        Assert.False(CutRow(7, 8)!.Corridors[0].IsHorizontal);
        Assert.False(CutRow(9, 10)!.Corridors[0].IsHorizontal);
        Assert.Null(CutRow(7, 9, width: 2));
        Assert.False(CutRow(9, 8, width: 3)!.Corridors[0].IsHorizontal);
        Assert.Null(CutRow(7, 7));
        Assert.Null(CorridorCutter.CutRow(new SeededRandom(1), rules, rooms[..1], new Rectangle(0, 0, 20, 20), 1));

        FloorLayout? CutRow(int across, int down, int width = 1) =>
            CorridorCutter.CutRow(new SeededRandom(1), rules, rooms, new Rectangle(2, 3, across, down), width);
    }

    [Fact]
    public void A_closed_gap_is_not_outside()
    {
        // A ring of walls with an empty middle.
        HashSet<Point> ring = FloorLayout.GetSquares([new Rectangle(0, 0, 5, 5)]);
        ring.ExceptWith(FloorLayout.GetSquares([new Rectangle(1, 1, 3, 3)]));

        HashSet<Point> outside = FloorLayout.GetOutside(ring);

        Assert.DoesNotContain(new Point(2, 2), outside);
        Assert.Contains(new Point(2, -1), outside);
        Assert.Contains(new Point(5, 5), outside);
    }

    private static TypeRules CorridorRules()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.ConnectionTypes = [ConnectionType.Corridor];
        return rules;
    }

    private static void AssertCorridorFloors(long seed, TestFloors.Built built, TypeRules rules)
    {
        FloorBuilderTests.AssertFloors(seed, built, rules);
        ConnectionPlannerTests.AssertConnections(seed, built, rules);
        MapPlan plan = built.Plan;
        FloorWorkflows workflows = FloorWorkflows.Choose(seed, built.Settings, rules);
        (int min, int max) = rules.GetCorridorWidth(built.Settings.MaxCorridorWidth);

        foreach (IGrouping<int, PlannedRoom> floor in plan.Rooms.GroupBy(room => room.Floor))
        {
            string where = $"Seed {seed}, floor {floor.Key}";

            if (workflows.Get(floor.Key) is AdjacentWorkflow)
            {
                Assert.DoesNotContain(plan.Corridors, corridor => corridor.Floor == floor.Key);
                continue;
            }

            List<PlannedCorridor> corridors = plan.Corridors.Where(corridor => corridor.Floor == floor.Key).ToList();
            HashSet<Point> all = [.. corridors.SelectMany(corridor => corridor.Squares)];
            Assert.DoesNotContain(plan.Hallways, hallway => hallway.Floor == floor.Key);
            Assert.True(corridors.Count > 0 == floor.Count() > 1, where);
            Assert.True(all.Count == corridors.Sum(corridor => corridor.Squares.Count), $"{where}: corridors overlap.");
            Assert.True(corridors.Count == 0 || CountConnected(all) == all.Count, $"{where}: corridors are not connected.");

            // Rooms are never larger than their range here, because they do not have to fill the space.
            Assert.All(floor, room =>
            {
                Assert.True(Math.Min(room.Bounds.Width, room.Bounds.Height) <= rules.GetRoom(room.Purpose).ShortSide.Max, where);
                Assert.True(Math.Max(room.Bounds.Width, room.Bounds.Height) <= rules.GetRoom(room.Purpose).LongSide.Max, where);
            });

            HashSet<Point> doors = [.. floor.SelectMany(room => room.Connections).SelectMany(door => door.Squares)];
            HashSet<Point> stairs = [.. plan.Stairs.Where(end => end.Floor == floor.Key).SelectMany(end => end.Squares)];

            foreach (PlannedCorridor corridor in corridors)
            {
                Rectangle bounds = Rectangle.FromLTRB(
                    corridor.Squares.Min(square => square.X), corridor.Squares.Min(square => square.Y),
                    corridor.Squares.Max(square => square.X) + 1, corridor.Squares.Max(square => square.Y) + 1);
                Assert.InRange(corridor.Width, min, max);
                Assert.True(corridor.Squares.SetEquals(FloorLayout.GetSquares([bounds])), where);
                Assert.True((corridor.IsHorizontal ? bounds.Height : bounds.Width) == corridor.Width, where);

                // Both ends lead somewhere.
                foreach (int end in new[] { 0, 1 })
                {
                    IEnumerable<Point> squares = corridor.Squares.Where(square => corridor.IsHorizontal
                        ? square.X == (end == 0 ? bounds.Left : bounds.Right - 1)
                        : square.Y == (end == 0 ? bounds.Top : bounds.Bottom - 1));
                    Assert.True(squares.Any(square => stairs.Contains(square) || Directions.Any(step =>
                        doors.Contains(square + step) || (all.Contains(square + step) && !corridor.Squares.Contains(square + step)))),
                        $"{where}: a corridor leads nowhere.");
                }
            }
        }
    }

    internal static int CountConnected(HashSet<Point> squares)
    {
        HashSet<Point> left = [.. squares];
        Stack<Point> next = new([squares.First()]);

        while (next.TryPop(out Point square))
        {
            if (left.Remove(square))
            {
                Array.ForEach(Directions, step => next.Push(square + step));
            }
        }

        return squares.Count - left.Count;
    }

    private static bool AreLinked(PlannedCorridor first, PlannedCorridor second) =>
        first.Squares.Any(square => Directions.Any(step => second.Squares.Contains(square + step)));
}
