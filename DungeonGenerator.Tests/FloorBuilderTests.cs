using System.Drawing;

namespace DungeonGenerator.Tests;

public class FloorBuilderTests
{
    private static readonly Size[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    [Theory]
    [InlineData(FloorShape.None, null)]
    [InlineData(FloorShape.Rectangle, null)]
    [InlineData(FloorShape.LShape, null)]
    [InlineData(FloorShape.None, 12)]
    public void Village_floors_follow_the_layout_rules(FloorShape shape, int? numberOfRooms)
    {
        int errors = 0;

        for (long seed = 0; seed < 500; seed++)
        {
            GenerationSettings settings = new() { Type = "Village", FloorShape = shape, NumberOfRooms = numberOfRooms };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            if (!TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built))
            {
                errors++;
                continue;
            }

            AssertFloors(seed, built!, rules);
        }

        // Now and then the required rooms of an upper floor do not fit above a small house, whatever is tried.
        Assert.InRange(errors, 0, 3);
    }

    [Theory]
    [InlineData(FloorShape.Rectangle)]
    [InlineData(FloorShape.LShape)]
    [InlineData(FloorShape.TShape)]
    [InlineData(FloorShape.UShape)]
    public void Made_up_floors_follow_the_layout_rules_in_every_floor_shape(FloorShape shape)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.HallwayWidth = new IntRange { Min = 1, Max = 3 };
        rules.PreferHallways = true;
        rules.MinRoomsForHallway = 6;
        int built = 0;

        for (long seed = 0; seed < 300; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 14, BottomFloor = -1, TopFloor = 1, FloorShape = shape
            };

            // Asking for a shape is an error if the largest floor has too few open rooms.
            if (TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? floors))
            {
                AssertFloors(seed, floors!, rules);
                built++;
            }
        }

        Assert.True(built > 200, $"Only {built} maps were built.");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Any_floor_can_be_the_largest(int level)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.LargestFloorLevel = level;

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 14, BottomFloor = -1, TopFloor = 2 };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");
            AssertFloors(seed, built!, rules);
        }
    }

    [Theory]
    [InlineData(14, 12)]
    [InlineData(9, null)]
    [InlineData(null, 10)]
    public void Sides_set_by_the_caller_never_grow_and_rooms_that_do_not_fit_are_dropped(int? width, int? height)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        int dropped = 0;

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 12, BottomFloor = 0, TopFloor = 0, FloorShape = FloorShape.Rectangle,
                MapHorizontalSize = width, MapVerticalSize = height
            };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");

            Assert.Equal(width ?? built!.Plan.Width, built!.Plan.Width);
            Assert.Equal(height ?? built.Plan.Height, built.Plan.Height);
            AssertFloors(seed, built, rules);
            Assert.Equal(12 - built.Plan.Rooms.Count, built.Warnings.Count(warning => warning.Contains("left out")));
            dropped += 12 - built.Plan.Rooms.Count;
        }

        Assert.True(dropped > 0 || width is null || height is null);
    }

    [Theory]
    [InlineData(FloorShape.Rectangle, 100, 1)]
    [InlineData(FloorShape.LShape, 75, 2)]
    [InlineData(FloorShape.TShape, 70, 2)]
    [InlineData(FloorShape.UShape, 75, 3)]
    public void A_floor_shape_covers_its_share_of_the_map(FloorShape shape, int percent, int parts)
    {
        for (long seed = 0; seed < 300; seed++)
        {
            Size map = new(41, 31);
            FloorOutline outline = FloorOutline.Make(new SeededRandom(seed), shape, map);
            Assert.Equal(parts, outline.Parts.Count);
            Assert.Equal(new Rectangle(Point.Empty, map), outline.Parts.Aggregate(Rectangle.Union));

            // Rounding the walls to whole squares changes the share a little.
            int covered = outline.Parts.Sum(part => (part.Width - 1) * (part.Height - 1)) * 100 / (40 * 30);
            Assert.InRange(covered, percent - 4, percent + 4);

            HashSet<Point> squares = FloorLayout.GetSquares(outline.Parts);
            Assert.All(outline.FloorSpaces, space => Assert.Subset(squares, FloorLayout.GetSquares([space])));
        }
    }

    internal static void AssertFloors(long seed, TestFloors.Built built, TypeRules rules)
    {
        MapPlan plan = built.Plan;
        int largest = built.Settings.LargestFloorLevel!.Value;
        List<int> floors = plan.Rooms.Where(room => room.Squares.Count > 0).Select(room => room.Floor).Distinct().ToList();
        Dictionary<int, HashSet<Point>> outlines = [];
        Dictionary<int, HashSet<Point>> stairs = [];
        Dictionary<int, HashSet<Point>> ladders = [];

        foreach (int floor in floors)
        {
            List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
            PlannedCorridor? hallway = plan.Hallways.SingleOrDefault(hallway => hallway.Floor == floor);
            Dictionary<Point, int> owners = [];
            HashSet<Point> outline = [];

            foreach (PlannedRoom room in rooms)
            {
                RoomRules rule = rules.GetRoom(room.Purpose);
                Assert.True(Math.Min(room.Bounds.Width, room.Bounds.Height) >= rule.ShortSide.Min, $"Seed {seed}");
                Assert.True(Math.Max(room.Bounds.Width, room.Bounds.Height) >= rule.LongSide.Min, $"Seed {seed}");
                outline.UnionWith(room.Squares);

                foreach (Point square in FloorOf(room.Squares))
                {
                    Assert.True(owners.TryAdd(square, room.Id), $"Seed {seed}, floor {floor}: rooms overlap.");
                }
            }

            if (hallway is not null)
            {
                Assert.InRange(hallway.Width, rules.HallwayWidth.Min!.Value, rules.HallwayWidth.Max!.Value);
                int width = hallway.Squares.Max(square => square.X) - hallway.Squares.Min(square => square.X) + 1;
                int height = hallway.Squares.Max(square => square.Y) - hallway.Squares.Min(square => square.Y) + 1;
                Assert.Equal(hallway.Squares.Count, width * height);
                Assert.Contains(hallway.Width, new[] { width, height });

                foreach (Point square in hallway.Squares)
                {
                    Assert.True(owners.TryAdd(square, 0), $"Seed {seed}, floor {floor}: the hallway overlaps a room.");
                    outline.UnionWith(Around(square));
                }
            }

            foreach (Point square in plan.Corridors.Where(corridor => corridor.Floor == floor).SelectMany(corridor => corridor.Squares))
            {
                Assert.True(owners.TryAdd(square, 0), $"Seed {seed}, floor {floor}: a corridor overlaps something.");
                outline.UnionWith(Around(square));
            }

            // Walls are never on the floor of another room.
            Assert.True(rooms.All(room => !room.Squares.Except(FloorOf(room.Squares)).Any(owners.ContainsKey)), $"Seed {seed}, floor {floor}");
            Assert.True(outline.All(new Rectangle(0, 0, plan.Width, plan.Height).Contains));

            HashSet<int> open = [0, .. rooms.Where(room => rules.GetRoom(room.Purpose).PassThrough).Select(room => room.Id)];
            AssertReachable(seed, floor, owners, open);

            if (floor == 0 && rooms.Any(room => rules.GetRoom(room.Purpose).HasEntrance))
            {
                Assert.Contains(rooms.Where(room => rules.GetRoom(room.Purpose).HasEntrance), room =>
                    FloorOf(room.Squares).Any(square => Directions.Any(step => !outline.Contains(square + step + step))));
            }

            outlines[floor] = outline;
            bool hasOpen = owners.ContainsValue(0) || rooms.Any(room => open.Contains(room.Id));
            stairs[floor] = [.. owners.Where(pair => !hasOpen || open.Contains(pair.Value)).Select(pair => pair.Key)];
            ladders[floor] = [.. owners.Keys];
        }

        foreach (int floor in floors.Where(floor => floor != largest && floors.Contains(largest)))
        {
            // With corridors, the largest floor has gaps, and the other floors can use the whole map.
            bool hasCorridors = plan.Corridors.Any(corridor => corridor.Floor == largest);
            Assert.True(hasCorridors || outlines[floor].IsSubsetOf(outlines[largest]), $"Seed {seed}, floor {floor}");
        }

        // Each pair of neighbors shares a place for a ladder, and a floor between two others has a different one for each.
        foreach (int floor in floors.Where(floor => floors.Contains(floor + 1)))
        {
            HashSet<Point> up = GetShared(floor);
            Assert.True(up.Count > 0, $"Seed {seed}: floors {floor} and {floor + 1} have no place for a ladder.");

            if (floors.Contains(floor - 1))
            {
                Assert.True(up.Union(GetShared(floor - 1)).Count() > 1, $"Seed {seed}, floor {floor}");
            }
        }

        // The places a floor shares with the one above it.
        HashSet<Point> GetShared(int floor)
        {
            int outerFloor = floor >= largest ? floor + 1 : floor;
            Dictionary<int, HashSet<Point>> places = plan.FloorsWithLadderInAnyRoom.Contains(outerFloor) ? ladders : stairs;
            return [.. places[floor].Intersect(places[floor + 1])];
        }
    }

    /// <summary>Walks through doors from an open room, and checks that dead ends are never walked through.</summary>
    private static void AssertReachable(long seed, int floor, Dictionary<Point, int> owners, HashSet<int> open)
    {
        ILookup<int, int> links = owners
            .SelectMany(pair => Directions
                .Where(step => !owners.ContainsKey(pair.Key + step))
                .Select(step => (From: pair.Value, To: owners.GetValueOrDefault(pair.Key + step + step, -1))))
            .Where(link => link.To != -1 && link.To != link.From)
            .Distinct()
            .ToLookup(link => link.From, link => link.To);
        List<int> all = owners.Values.Distinct().ToList();
        int start = all.Any(open.Contains) ? all.First(open.Contains) : all[0];
        HashSet<int> reached = [start];
        Queue<int> next = new([start]);

        while (next.TryDequeue(out int current))
        {
            foreach (int other in links[current].Where(reached.Add))
            {
                if (open.Contains(other))
                {
                    next.Enqueue(other);
                }
            }
        }

        Assert.True(reached.Count == all.Count, $"Seed {seed}, floor {floor}: {all.Count - reached.Count} rooms cannot be reached.");
    }

    private static HashSet<Point> FloorOf(HashSet<Point> squares) =>
        [.. squares.Where(square => Around(square).All(squares.Contains))];

    private static IEnumerable<Point> Around(Point square) =>
        from y in Enumerable.Range(square.Y - 1, 3)
        from x in Enumerable.Range(square.X - 1, 3)
        select new Point(x, y);
}
