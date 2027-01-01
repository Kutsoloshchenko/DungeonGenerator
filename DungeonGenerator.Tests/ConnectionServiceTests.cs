using System.Drawing;

namespace DungeonGenerator.Tests;

public class ConnectionServiceTests
{
    [Theory]
    [InlineData(1, "ladder_up")]
    [InlineData(2, "stairs_up")]
    public void A_ladder_is_used_where_stairs_do_not_fit(int sharedSquares, string item)
    {
        // The upper room only overlaps the lower one in part.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [new FloorLinkEntry { Item = FloorLink.Stairs }];
        MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 6)), (1, new Rectangle(4 - sharedSquares, 3, 6, 6)));
        plan.Rooms[1].Squares.RemoveWhere(square => square.Y > 5);

        Connect(rules, plan, largest: 0);

        Assert.Equal(item, plan.Stairs[0].Item);
    }

    [Fact]
    public void Stairs_leave_a_place_for_the_next_ones()
    {
        // The middle floor shares its only squares with both of the others. Stairs need all of them for their open squares.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [new FloorLinkEntry { Item = FloorLink.Stairs }];

        for (long seed = 0; seed < 50; seed++)
        {
            Rectangle small = new(0, 0, 5, 3);
            MapPlan plan = MakePlan((0, small), (1, small), (2, small));
            Connect(rules, plan, largest: 0, seed);

            Assert.Equal(4, plan.Stairs.Count);
            Assert.Equal(2, plan.Stairs.Where(end => end.Floor == 1).SelectMany(end => end.Squares).Distinct().Count());
        }
    }

    [Fact]
    public void Another_room_gets_the_way_in_with_a_warning()
    {
        // The only room is a hall that is not meant for it.
        TypeRules rules = TestFloors.MadeUpRules();
        MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 6)));
        plan.Rooms[0].Purpose = "Lobby";

        string warning = Assert.Single(Connect(rules, plan, largest: 0));

        Assert.Equal("No room with HasEntrance can have the way in on floor 0, so Lobby got it.", warning);
        Assert.Contains(plan.Rooms[0].Connections, door => door.LeadsTo == ConnectionTarget.Outside);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)] // There are only three rooms, so some are missing.
    public void Extra_ways_in_are_in_other_rooms_and_on_other_sides(int extra)
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.ExtraEntrances = new IntRange { Min = extra, Max = extra };
        rules.GetRoom("Chamber").CanHaveExtraEntrance = true;

        for (long seed = 0; seed < 50; seed++)
        {
            MapPlan plan = MakePlan((0, new Rectangle(0, 0, 9, 5)), (0, new Rectangle(0, 4, 5, 5)), (0, new Rectangle(4, 4, 5, 5)));
            List<string> warnings = Connect(rules, plan, largest: 0, seed);

            // The house is a full rectangle, so a door that is not in a corner has one square beside it that is outside.
            HashSet<Point> used = [.. plan.Rooms.SelectMany(room => room.Squares)];
            List<Size> sides = plan.Rooms.SelectMany(room => room.Connections)
                .Where(door => door.LeadsTo == ConnectionTarget.Outside)
                .Select(door => Assert.Single(SquareGeometry.Directions, step => !used.Contains(door.Squares[0] + step))).ToList();

            Assert.InRange(sides.Count, 2, 3);
            Assert.Equal(sides.Count, sides.Distinct().Count());
            Assert.All(plan.Rooms, room => Assert.True(room.Connections.Count(door => door.LeadsTo == ConnectionTarget.Outside) <= 1));
            Assert.Equal(extra == 1 ? []
                : [$"Floor 0 has {sides.Count - 1} instead of 4 extra ways in, because there is no place for more."], warnings);
        }
    }

    [Fact]
    public void Only_a_room_that_allows_it_gets_an_extra_way_in()
    {
        TypeRules rules = TestFloors.MadeUpRules();
        rules.ExtraEntrances = new IntRange { Min = 1, Max = 1 };
        MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 6)), (0, new Rectangle(5, 0, 6, 6)));

        Assert.Equal(["Floor 0 has 0 instead of 1 extra ways in, because there is no place for more."], Connect(rules, plan, largest: 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Open_rooms_and_hallways_sometimes_get_an_extra_door_for_a_loop(bool hasHallway)
    {
        // Each one shares a wall with both others. Two doors are enough to connect them.
        IEnumerable<int> doors = Enumerable.Range(0, 50).Select(seed =>
        {
            MapPlan plan = MakePlan((0, new Rectangle(0, 0, 9, 5)), (0, new Rectangle(0, 4, 5, 5)), (0, new Rectangle(4, 4, 5, 5)));

            if (hasHallway)
            {
                plan.Rooms.RemoveAt(2);
                plan.Hallways.Add(new PlannedCorridor { Width = 3, Squares = SquareGeometry.GetSquares([new Rectangle(5, 5, 3, 3)]) });
            }

            Connect(TestFloors.MadeUpRules(), plan, largest: 0, seed);

            // Both sides list the door between them.
            return plan.GetRoomsAndHallways().SelectMany(space => space.Connections)
                .Count(door => door.LeadsTo != ConnectionTarget.Outside) / 2;
        });

        Assert.Equal([2, 3], doors.Distinct().Order());
    }

    [Fact]
    public void A_door_is_only_in_a_corner_without_another_place()
    {
        // The long wall between the first two rooms is 7 squares, corners included. The third room only touches a corner.
        for (long seed = 0; seed < 50; seed++)
        {
            MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 8)), (0, new Rectangle(5, 0, 6, 8)), (0, new Rectangle(9, 7, 6, 6)));
            Connect(TestFloors.MadeUpRules(), plan, largest: 0, seed);

            Assert.All(GetDoors(plan.Rooms[0], to: 2), square => Assert.InRange(square.Y, 1, 5));
            Assert.Equal([new Point(9, 6)], GetDoors(plan.Rooms[1], to: 3));
        }

        static List<Point> GetDoors(PlannedRoom room, int to) =>
            Assert.Single(room.Connections, door => door.RoomId == to).Squares;
    }

    [Fact]
    public void A_door_is_only_beside_a_ladder_without_another_place()
    {
        for (long seed = 0; seed < 50; seed++)
        {
            MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 8)), (0, new Rectangle(5, 0, 6, 8)));
            plan.Stairs.Add(new PlannedStairs { Item = "ladder_up", Floor = 0, LeadsToFloor = 1, Squares = [new Point(5, 3)] });
            Connect(TestFloors.MadeUpRules(), plan, largest: 0, seed);

            Point door = Assert.Single(plan.Rooms[0].Connections, door => door.RoomId == 2).Squares[0];
            Assert.True(door.Y is 1 or 5);
        }
    }

    /// <summary>Neighbors share a wall, as they do before the walls are split.</summary>
    private static MapPlan MakePlan(params (int Floor, Rectangle Bounds)[] rooms) => new()
    {
        BottomFloor = 0,
        TopFloor = rooms.Max(room => room.Floor),
        Rooms = rooms.Select((room, index) =>
        {
            PlannedRoom planned = new() { Id = index + 1, Purpose = "Chamber", Floor = room.Floor };
            RoomPlace.FromPieces([room.Bounds]).Fill(planned);
            return planned;
        }).ToList()
    };

    /// <returns>The warnings.</returns>
    private static List<string> Connect(TypeRules rules, MapPlan plan, int largest, long seed = 1)
    {
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };
        new StairsService(seed, largest, rules, plan).AddStairs();
        WallSplitter.Split(plan);
        ConnectionService connections = new(seed, rules, FloorGenerators.Choose(seed, settings, rules), plan);
        connections.AddDoors();
        connections.ShortenCorridors();
        connections.FinishOutside();
        return connections.Warnings;
    }
}
