using System.Drawing;

namespace DungeonGenerator.Tests;

public class ConnectionPlannerTests
{
    private static readonly Size[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    private static readonly string[] AllDoors = ["door", "open_doorway", "double_door", "gate"];

    [Theory]
    [InlineData(null)]
    [InlineData(5)]
    [InlineData(12)]
    public void Village_connections_follow_the_rules(int? numberOfRooms)
    {
        for (long seed = 0; seed < 500; seed++)
        {
            GenerationSettings settings = new() { Type = "Village", NumberOfRooms = numberOfRooms };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            if (TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built))
            {
                AssertConnections(seed, built!, rules);
                Assert.All(built!.Plan.Rooms.SelectMany(room => room.Connections),
                    connection => Assert.Contains(connection.Door, new[] { "door", "open_doorway" }));
            }
        }
    }

    [Theory]
    [InlineData(FloorShape.Rectangle, 0, true)]
    [InlineData(FloorShape.LShape, 1, true)]
    [InlineData(FloorShape.TShape, -1, false)]
    [InlineData(FloorShape.UShape, 0, false)]
    public void Made_up_connections_follow_the_rules(FloorShape shape, int largest, bool preferHallways)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.HallwayWidth = new IntRange { Min = 1, Max = 3 };
        rules.PreferHallways = preferHallways;
        rules.MinRoomsForHallway = 6;
        rules.LargestFloorLevel = largest;
        rules.FloorLinks = [FloorLink.Stairs, FloorLink.Ladder];
        rules.Doors = [.. AllDoors];
        rules.GetRoom("Cell").Doors = ["gate", "double_door"];
        rules.GetRoom("Chamber").Doors = ["double_door", "door"];
        int built = 0;

        for (long seed = 0; seed < 300; seed++)
        {
            GenerationSettings settings = new() { NumberOfRooms = 14, BottomFloor = -1, TopFloor = 2, FloorShape = shape };

            if (TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? floors))
            {
                AssertConnections(seed, floors!, rules);
                built++;
            }
        }

        Assert.True(built > 150, $"Only {built} maps were built.");
    }

    [Fact]
    public void A_dead_end_decides_about_its_door_and_open_rooms_need_one_both_allow()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.Doors = ["double_door"];
        rules.GetRoom("Cell").Doors = ["door"];
        rules.GetRoom("Chamber").Doors = ["open_doorway"];
        Assert.Equal(["door"], GetKinds(rules, "Chamber", "Cell"));
        Assert.Equal(["open_doorway"], GetKinds(rules, "Chamber", "Chamber"));

        // Nothing in common, and no list of its own: both use the list of the type.
        rules.GetRoom("Lobby").Doors = ["gate"];
        Assert.Equal(["double_door"], GetKinds(rules, "Chamber", "Lobby"));
        rules.GetRoom("Cell").Doors = [];
        Assert.Equal(["double_door"], GetKinds(rules, "Chamber", "Cell"));

        rules.GetRoom("Lobby").Doors = ["door", "open_doorway"];
        rules.GetRoom("Chamber").Doors = ["open_doorway", "door", "gate"];
        Assert.Equal(["door", "open_doorway"], GetKinds(rules, "Chamber", "Lobby"));
    }

    [Fact]
    public void A_door_that_is_too_long_is_replaced()
    {
        // The floor of these rooms is 3 squares wide at most, so a gate of 4 never fits.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.Rooms.ForEach(room => (room.ShortSide, room.LongSide) = (Exactly(5), Exactly(5)));
        rules.GetRoom("Cell").Doors = ["gate"];
        Assert.Equal(["door"], GetKinds(rules, "Chamber", "Cell", new Size(9, 5)));

        rules.GetRoom("Cell").Doors = ["gate", "double_door"];
        Assert.Equal(["double_door"], GetKinds(rules, "Chamber", "Cell", new Size(9, 5)));

        static IntRange Exactly(int value) => new() { Min = value, Max = value };
    }

    [Fact]
    public void The_way_in_uses_the_doors_of_the_type()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.Doors = ["gate"];
        rules.GetRoom("Chamber").Doors = ["open_doorway"];

        for (long seed = 0; seed < 100; seed++)
        {
            PlannedRoom room = Assert.Single(TestFloors.Build(rules, seed, ("Chamber", 0)).Plan.Rooms);
            PlannedConnection entrance = Assert.Single(room.Connections);
            Assert.Equal(ConnectionTarget.Outside, entrance.LeadsTo);
            Assert.Contains(entrance.Door, new[] { "gate", "door" });
        }
    }

    [Fact]
    public void Half_of_the_open_neighbors_without_a_door_get_one()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        int possible = 0;
        int extra = 0;

        for (long seed = 0; seed < 400; seed++)
        {
            List<PlannedRoom> rooms = TestFloors.Build(
                rules, seed, ("Chamber", 0), ("Chamber", 0), ("Chamber", 0), ("Chamber", 0), ("Chamber", 0)).Plan.Rooms;
            int neighbors = rooms.Sum(first => rooms.Count(second => first.Id < second.Id && ShareWall(first, second)));
            int doors = rooms.SelectMany(room => room.Connections).Count(door => door.LeadsTo == ConnectionTarget.Room) / 2;

            // Four doors are enough to connect five rooms.
            possible += neighbors - 4;
            extra += doors - 4;
        }

        Assert.InRange(extra * 100 / possible, 40, 60);
    }

    [Theory]
    [InlineData(new FloorLink[0], 0, 0)]
    [InlineData(new[] { FloorLink.Ladder }, 0, 0)]
    [InlineData(new[] { FloorLink.Stairs }, 100, 100)]
    [InlineData(new[] { FloorLink.Stairs, FloorLink.Ladder }, 40, 60)]
    public void Stairs_and_ladders_come_from_the_type(FloorLink[] links, int min, int max)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [.. links];
        int stairs = 0;

        for (long seed = 0; seed < 400; seed++)
        {
            MapPlan plan = TestFloors.Build(rules, seed, ("Chamber", 0), ("Chamber", 1)).Plan;
            stairs += plan.Stairs.Count(end => end.Item == "stairs_up");
        }

        Assert.InRange(stairs * 100 / 400, min, max);
    }

    [Theory]
    [InlineData(1, "ladder_up")]
    [InlineData(2, "stairs_up")]
    public void A_ladder_is_used_where_stairs_do_not_fit(int sharedSquares, string item)
    {
        // The upper room only overlaps the lower one in part.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [FloorLink.Stairs];
        MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 6)), (1, new Rectangle(4 - sharedSquares, 3, 6, 6)));
        plan.Rooms[1].Squares.RemoveWhere(square => square.Y > 5);

        Connect(rules, plan, largest: 0);

        Assert.Equal(item, plan.Stairs[0].Item);
    }

    [Fact]
    public void Stairs_leave_a_place_for_the_next_ones()
    {
        // The middle floor shares its only two squares with both of the others.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [FloorLink.Stairs];

        for (long seed = 0; seed < 50; seed++)
        {
            Rectangle small = new(0, 0, 4, 3);
            MapPlan plan = MakePlan((0, small), (1, small), (2, small));
            Connect(rules, plan, largest: 0, seed);

            Assert.Equal(4, plan.Stairs.Count);
            Assert.Equal(2, plan.Stairs.Where(end => end.Floor == 1).SelectMany(end => end.Squares).Distinct().Count());
        }
    }

    private static MapPlan MakePlan(params (int Floor, Rectangle Bounds)[] rooms) => new()
    {
        BottomFloor = 0,
        TopFloor = rooms.Max(room => room.Floor),
        Rooms = rooms.Select((room, index) => new PlannedRoom
        {
            Id = index + 1, Purpose = "Chamber", Floor = room.Floor, Bounds = room.Bounds,
            Squares = FloorLayout.GetSquares([room.Bounds])
        }).ToList()
    };

    private static void Connect(TypeRules rules, MapPlan plan, int largest, long seed = 1)
    {
        GenerationSettings settings = new() { LargestFloorLevel = largest, ConnectionType = ConnectionType.Adjacent };
        ConnectionPlanner connections = new(seed, settings, rules, FloorWorkflows.Choose(seed, settings, rules), plan);
        connections.AddStairs();
        connections.AddDoors();
        connections.ShortenCorridors();
        connections.FinishOutside();
    }

    /// <summary>The kinds of door between two rooms, over many seeds.</summary>
    private static List<string> GetKinds(TypeRules rules, string first, string second, Size? map = null)
    {
        HashSet<string> kinds = [];

        for (long seed = 0; seed < 100; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = "Test", NumberOfRooms = 2, BottomFloor = 0, TopFloor = 0, LargestFloorLevel = 0,
                ConnectionType = ConnectionType.Adjacent, FloorShape = FloorShape.Rectangle,
                MapHorizontalSize = map?.Width, MapVerticalSize = map?.Height
            };
            List<PlannedRoom> rooms =
                [new() { Id = 1, Purpose = first }, new() { Id = 2, Purpose = second }];
            kinds.UnionWith(TestFloors.Build(seed, settings, rules, rooms).Plan.Rooms
                .SelectMany(room => room.Connections)
                .Where(door => door.LeadsTo == ConnectionTarget.Room)
                .Select(door => door.Door));
        }

        return [.. kinds.Order()];
    }

    internal static void AssertConnections(long seed, TestFloors.Built built, TypeRules rules)
    {
        MapPlan plan = built.Plan;
        List<int> floors = plan.Rooms.Where(room => room.Squares.Count > 0).Select(room => room.Floor).Distinct().ToList();

        foreach (int floor in floors)
        {
            string where = $"Seed {seed}, floor {floor}";
            List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
            // A floor has a hallway or corridors, never both.
            HashSet<Point> passages = [.. plan.Hallways.Concat(plan.Corridors)
                .Where(passage => passage.Floor == floor).SelectMany(passage => passage.Squares)];
            HashSet<Point> used = [.. rooms.SelectMany(room => room.Squares), .. passages.SelectMany(FloorLayout.GetSquaresAround)];
            HashSet<Point> outside = GetConnectedToEdge(plan, used);
            AssertDoors(where, rules, rooms, passages, outside);
            AssertReachable(where, rules, rooms, passages.Count > 0);

            // The way in.
            List<PlannedRoom> entrances = rooms.Where(room => rules.GetRoom(room.Purpose).HasEntrance).ToList();
            List<PlannedConnection> waysIn = rooms.SelectMany(room => room.Connections)
                .Where(door => door.LeadsTo == ConnectionTarget.Outside).ToList();
            Assert.True(waysIn.Count == (floor == 0 && entrances.Count > 0 ? 1 : 0), where);
            Assert.True(waysIn.All(door => entrances.Any(room => room.Connections.Contains(door))), where);

            foreach (PlannedRoom room in rooms)
            {
                HashSet<Point> inside = FloorLayout.GetFloor(room.Squares);
                HashSet<Point> doors = [.. room.Connections.SelectMany(door => door.Squares)];
                IEnumerable<Point> expected = room.Squares.Except(inside).Except(doors)
                    .Where(wall => Directions.Any(step => inside.Contains(wall + step) && outside.Contains(wall - step)));
                Assert.True(expected.ToHashSet().SetEquals(room.OutsideWalls), where);
                Assert.True(room.OutsideWalls.Distinct().Count() == room.OutsideWalls.Count, where);
            }
        }

        AssertStairs(seed, built, rules, floors);
    }

    private static void AssertDoors(
        string where, TypeRules rules, List<PlannedRoom> rooms, HashSet<Point> passages, HashSet<Point> outside)
    {
        Dictionary<Point, string> owners = [];

        foreach (PlannedRoom room in rooms)
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            HashSet<Point> inside = FloorLayout.GetFloor(room.Squares);

            foreach (PlannedConnection door in room.Connections)
            {
                PlannedRoom? other = rooms.SingleOrDefault(other => other.Id == door.RoomId);
                RoomRules? otherRule = other is null ? null : rules.GetRoom(other.Purpose);
                Assert.True(other is not null == (door.LeadsTo == ConnectionTarget.Room), where);

                // Both rooms list the same door.
                Assert.True(other is null || other.Connections.Count(same =>
                    same.RoomId == room.Id && same.Door == door.Door && same.Squares.SequenceEqual(door.Squares)) == 1, where);

                // The floor of the one is in front of it, and the floor of the other behind it.
                HashSet<Point> behind = other is null ? passages : FloorLayout.GetFloor(other.Squares);
                Assert.True(Directions.Any(step => door.Squares.All(square => inside.Contains(square - step)
                    && (door.LeadsTo == ConnectionTarget.Outside ? outside.Contains(square + step) : behind.Contains(square + step)))), where);

                int length = door.Door == "gate" ? 4 : door.Door == "double_door" ? 2 : 1;
                Assert.True(door.Squares.Distinct().Count() == length, where);
                Assert.True(door.Squares.Max(square => square.X + square.Y) - door.Squares.Min(square => square.X + square.Y) == length - 1, where);

                // Doors never touch each other.
                string id = string.Join(" ", door.Squares);
                Assert.True(door.Squares.All(square => Directions.Append(Size.Empty)
                    .All(step => owners.GetValueOrDefault(square + step, id) == id)), where);
                door.Squares.ForEach(square => owners[square] = id);

                List<string> first = rule.Doors.Count > 0 ? rule.Doors : rules.Doors;
                List<string> second = door.LeadsTo == ConnectionTarget.Hallway ? rules.HallwayDoors : otherRule?.Doors ?? [];
                second = second.Count > 0 ? second : rules.Doors;
                bool isOtherOpen = otherRule?.PassThrough ?? true;
                List<string> shared = first.Intersect(second).ToList();
                List<string> allowed = door.LeadsTo == ConnectionTarget.Outside ? rules.Doors
                    : door.LeadsTo == ConnectionTarget.Corridor ? first
                    : !rule.PassThrough && isOtherOpen ? first
                    : rule.PassThrough && !isOtherOpen ? second
                    : shared.Count > 0 ? shared : rules.Doors;
                Assert.True(allowed.Contains(door.Door) || (door.Door == "door" && !allowed.Any(kind => kind is "door" or "open_doorway")),
                    $"{where}: {room.Purpose} has a {door.Door}.");
            }

            // Two rooms have one door between them at most, and a dead end has one in total.
            List<PlannedConnection> inner = room.Connections.Where(door => door.LeadsTo != ConnectionTarget.Outside).ToList();
            Assert.True(inner.Where(door => door.LeadsTo != ConnectionTarget.Corridor).DistinctBy(door => door.RoomId).Count()
                == inner.Count(door => door.LeadsTo != ConnectionTarget.Corridor), where);
            bool isAlone = rooms.Count == 1 && passages.Count == 0;
            Assert.True(rule.PassThrough || inner.Count == (isAlone ? 0 : 1), where);
        }
    }

    /// <summary>Walks through the doors from an open room, and never through a dead end.</summary>
    private static void AssertReachable(string where, TypeRules rules, List<PlannedRoom> rooms, bool hasPassage)
    {
        // The hallway, or all corridors together, is 0, which is not the ID of a room.
        ILookup<int, int> links = rooms
            .SelectMany(room => room.Connections
                .Where(door => door.LeadsTo != ConnectionTarget.Outside)
                .SelectMany(door => new[] { (From: room.Id, To: door.RoomId ?? 0), (From: door.RoomId ?? 0, To: room.Id) }))
            .ToLookup(link => link.From, link => link.To);
        HashSet<int> open = [0, .. rooms.Where(room => rules.GetRoom(room.Purpose).PassThrough).Select(room => room.Id)];
        int start = hasPassage ? 0 : rooms.OrderByDescending(room => open.Contains(room.Id)).First().Id;
        HashSet<int> reached = [start];
        Queue<int> next = new([start]);

        while (next.TryDequeue(out int current))
        {
            foreach (int other in links[current].Where(reached.Add).Where(open.Contains))
            {
                next.Enqueue(other);
            }
        }

        Assert.True(reached.Count == rooms.Count + (hasPassage ? 1 : 0), $"{where}: some rooms cannot be reached.");
    }

    private static void AssertStairs(long seed, TestFloors.Built built, TypeRules rules, List<int> floors)
    {
        MapPlan plan = built.Plan;
        int largest = built.Settings.LargestFloorLevel!.Value;
        List<int> lower = floors.Where(floor => floors.Contains(floor + 1)).ToList();
        Assert.Equal(lower.Count * 2, plan.Stairs.Count);

        foreach (int floor in lower)
        {
            PlannedStairs up = Assert.Single(plan.Stairs, end => end.Floor == floor && end.LeadsToFloor == floor + 1);
            PlannedStairs down = Assert.Single(plan.Stairs, end => end.Floor == floor + 1 && end.LeadsToFloor == floor);
            bool needsLadder = plan.FloorsWithLadderInAnyRoom.Contains(floor >= largest ? floor + 1 : floor);
            Assert.Equal(up.Squares, down.Squares);
            Assert.Contains((up.Item, down.Item), new[] { ("stairs_up", "stairs_down"), ("ladder_up", "ladder_down") });
            Assert.True(!needsLadder || up.Item == "ladder_up", $"Seed {seed}");
            Assert.Equal(up.Item == "stairs_up" ? 2 : 1, up.Squares.Count);
            Assert.True(up.Squares.Count == 1 || Directions.Contains(new Size(up.Squares[1]) - new Size(up.Squares[0])));
            AssertOnFloor(up, needsLadder);
            AssertOnFloor(down, needsLadder);
        }

        // Stairs up and down never share a square.
        Assert.True(plan.Stairs.GroupBy(end => end.Floor)
            .All(ends => ends.SelectMany(end => end.Squares).Distinct().Count() == ends.Sum(end => end.Squares.Count)));

        void AssertOnFloor(PlannedStairs end, bool inAnyRoom)
        {
            // Stairs can be where two corridors meet.
            bool isInPassage = end.Squares.All(plan.Hallways.Concat(plan.Corridors)
                .Where(passage => passage.Floor == end.Floor).SelectMany(passage => passage.Squares).Contains);
            List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == end.Floor).ToList();
            PlannedRoom? around = rooms.SingleOrDefault(room => end.Squares.All(FloorLayout.GetFloor(room.Squares).Contains));
            bool hasOpen = plan.Hallways.Concat(plan.Corridors).Any(passage => passage.Floor == end.Floor)
                || rooms.Any(room => rules.GetRoom(room.Purpose).PassThrough);
            Assert.True(isInPassage || around is not null, $"Seed {seed}, floor {end.Floor}: stairs in a wall.");
            Assert.True(isInPassage || inAnyRoom || !hasOpen || rules.GetRoom(around!.Purpose).PassThrough,
                $"Seed {seed}, floor {end.Floor}: stairs in a dead end.");
        }
    }

    /// <summary>The empty squares that lead to the edge of the map, and a border around the map.</summary>
    private static HashSet<Point> GetConnectedToEdge(MapPlan plan, HashSet<Point> used)
    {
        HashSet<Point> left = FloorLayout.GetSquares([new Rectangle(-1, -1, plan.Width + 2, plan.Height + 2)]);
        left.ExceptWith(used);
        HashSet<Point> reached = [];
        Stack<Point> next = new([new Point(-1, -1)]);

        while (next.TryPop(out Point square))
        {
            if (left.Remove(square))
            {
                reached.Add(square);
                Array.ForEach(Directions, step => next.Push(square + step));
            }
        }

        return reached;
    }

    private static bool ShareWall(PlannedRoom first, PlannedRoom second)
    {
        HashSet<Point> other = FloorLayout.GetFloor(second.Squares);
        return FloorLayout.GetFloor(first.Squares).Any(square => Directions.Any(step => other.Contains(square + step + step)));
    }
}
