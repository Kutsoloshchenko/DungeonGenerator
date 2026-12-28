using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>Which shapes rooms can have on each kind of floor, and how round rooms and caves look.</summary>
public class RoomShapeTests
{
    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 12)]
    [InlineData(10, 8)]
    [InlineData(15, 15)]
    [InlineData(120, 8)]
    public void Round_rooms_are_symmetric_and_reach_every_side(int width, int height)
    {
        Rectangle bounds = new(3, 5, width, height);
        RoomPlace place = RoomPlace.MakeRound(bounds);

        AssertCurved(place, bounds);
        Assert.True(place.Squares.Count < bounds.Width * bounds.Height);
        Assert.True(place.Floor.SetEquals(place.Floor.Select(square => square with { X = bounds.Left + bounds.Right - 1 - square.X })));
        Assert.True(place.Floor.SetEquals(place.Floor.Select(square => square with { Y = bounds.Top + bounds.Bottom - 1 - square.Y })));
        Assert.Equal(Rectangle.Inflate(bounds, -1, -1), FloorLayout.GetBounds(place.Floor));
        Assert.DoesNotContain(new Point(bounds.X + 1, bounds.Y + 1), place.Floor);
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 12)]
    [InlineData(9, 9)]
    [InlineData(20, 15)]
    public void Caves_are_in_one_piece_without_holes_and_reach_the_corridor(int width, int height)
    {
        Rectangle bounds = new(3, 5, width, height);
        Rectangle inside = Rectangle.Inflate(bounds, -1, -1);
        List<double> shares = [];
        HashSet<string> different = [];

        for (long seed = 0; seed < 1000; seed++)
        {
            Size side = seed % 5 == 4 ? Size.Empty : FloorLayout.Directions[seed % 5];
            RoomPlace place = RoomPlace.MakeCave(new SeededRandom(seed), bounds, side);

            AssertCurved(place, bounds);
            Assert.Contains(place.Floor, square => side.IsEmpty || !inside.Contains(square + side));
            shares.Add(100.0 * place.Floor.Count / (inside.Width * inside.Height));
            different.Add(string.Join(" ", place.Floor.OrderBy(square => square.Y).ThenBy(square => square.X)));
        }

        Assert.True(shares.Min() >= 65);
        Assert.True(shares.Average() < 80, $"Caves fill {shares.Average():0}% on average.");
        Assert.True(different.Count > 500);

        // Now and then, filling the gaps of a very small cave leaves nothing out.
        Assert.InRange(shares.Count(share => share == 100), 0, 10);
    }

    [Fact]
    public void Corridor_floors_use_every_shape_and_adjacent_floors_only_those_without_gaps()
    {
        TypeRules rules = CurvedRules(RoomShape.Rectangle, RoomShape.LShape, RoomShape.Round, RoomShape.Cave);

        Assert.Equal([RoomShape.Rectangle, RoomShape.LShape, RoomShape.Round, RoomShape.Cave],
            GetShapes(rules, ConnectionType.Corridor));
        Assert.Equal([RoomShape.Rectangle, RoomShape.LShape], GetShapes(rules, ConnectionType.Adjacent));
        Assert.Equal([RoomShape.Round], GetShapes(CurvedRules(RoomShape.Round), ConnectionType.Corridor));
    }

    [Fact]
    public void Round_rooms_and_caves_that_are_too_small_become_another_shape()
    {
        TypeRules rules = CurvedRules(RoomShape.Round, RoomShape.Cave);
        rules.Rooms[0].ShortSide = new IntRange { Min = 6, Max = 6 };
        Assert.Equal([RoomShape.Rectangle], GetShapes(rules, ConnectionType.Corridor));

        rules.Rooms[0].Shapes = [RoomShape.LShape, RoomShape.Round];
        rules.Rooms[0].LongSide = new IntRange { Min = 8, Max = 8 };
        Assert.Equal([RoomShape.LShape], GetShapes(rules, ConnectionType.Corridor));
    }

    [Fact]
    public void Rooms_without_a_possible_shape_stay_off_adjacent_floors()
    {
        // Floor 0 is adjacent, and the floor below it has corridors.
        TypeRules rules = CurvedRules(RoomShape.Rectangle);
        rules.ConnectionTypes = [ConnectionType.Adjacent];
        rules.UndergroundConnectionTypes = [ConnectionType.Corridor];
        RoomRules grotto = TestFloors.MakeRoom("Grotto", passThrough: true, count: 1, floor: null);
        grotto.Shapes = [RoomShape.Cave];
        grotto.HasEntrance = false;
        rules.Rooms.Add(grotto);

        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings deep = new() { NumberOfRooms = 8, BottomFloor = -1, TopFloor = 1 };
            Assert.True(TestFloors.TryBuild(seed, deep, rules, out TestFloors.Built? built), $"Seed {seed}");
            Assert.All(built!.Plan.Rooms.Where(room => room.Purpose == "Grotto"), room => Assert.Equal(-1, room.Floor));
            Assert.Contains(built.Plan.Rooms, room => room.Purpose == "Grotto");

            // Without a floor for it, it is not picked, even if the type file requires one.
            GenerationSettings flat = new() { NumberOfRooms = 8, BottomFloor = 0, TopFloor = 1 };
            Assert.DoesNotContain(TestFloors.PlanRooms(seed, flat, rules), room => room.Purpose == "Grotto");
        }
    }

    [Fact]
    public void A_room_that_moves_gets_its_shapes_again()
    {
        TypeRules rules = CurvedRules(RoomShape.Rectangle, RoomShape.Cave);
        rules.UndergroundConnectionTypes = [ConnectionType.Corridor];
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };
        FloorWorkflows workflows = FloorWorkflows.Choose(1, settings, rules);
        PlannedRoom room = new() { Purpose = rules.Rooms[0].Purpose };

        workflows.PutOnFloor(room, -1);
        Assert.Equal([RoomShape.Rectangle, RoomShape.Cave], room.Shapes);

        workflows.PutOnFloor(room, 0);
        Assert.Equal([RoomShape.Rectangle], room.Shapes);
    }

    [Fact]
    public void Compact_floors_only_have_rectangles()
    {
        TypeRules rules = CurvedRules(RoomShape.Cave, RoomShape.Round);
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Corridor };
        PlannedRoom room = new() { Purpose = rules.Rooms[0].Purpose, Bounds = new Rectangle(0, 0, 9, 9) };
        FloorWorkflows.Choose(1, settings, rules).PutOnFloor(room, 0);

        FloorLayout? layout = CorridorCutter.Cut(
            new SeededRandom(1), rules, [room], new Rectangle(0, 0, 12, 12), (1, 1), isCompact: true);

        Assert.Equal(RoomShape.Rectangle, layout!.Rooms[room].Shape);
    }

    private static List<RoomShape> GetShapes(TypeRules rules, ConnectionType connection)
    {
        HashSet<RoomShape> shapes = [];

        for (long seed = 0; seed < 100; seed++)
        {
            GenerationSettings settings = new()
            {
                NumberOfRooms = 6, BottomFloor = 0, TopFloor = 0, ConnectionType = connection
            };
            Assert.True(TestFloors.TryBuild(seed, settings, rules, out TestFloors.Built? built), $"Seed {seed}");
            FloorBuilderTests.AssertFloors(seed, built!, rules);
            ConnectionPlannerTests.AssertConnections(seed, built!, rules);

            foreach (PlannedRoom room in built!.Plan.Rooms)
            {
                shapes.Add(room.Shape);

                if (room.Shape is RoomShape.Round or RoomShape.Cave)
                {
                    AssertCurved(new RoomPlace(room.Shape, room.Bounds, room.Squares), room.Bounds);
                    Assert.Contains(room.Connections, door => door.LeadsTo == ConnectionTarget.Corridor);
                }
            }
        }

        return [.. shapes.Order()];
    }

    private static void AssertCurved(RoomPlace place, Rectangle bounds)
    {
        Assert.True(place.Squares.All(bounds.Contains));
        Assert.True(place.Floor.SelectMany(FloorLayout.GetSquaresAround).ToHashSet().SetEquals(place.Squares));
        Assert.Equal(place.Floor.Count, CorridorFloorTests.CountConnected(place.Floor));

        // Everything around the floor is linked to the outside, so there is no hole.
        Rectangle around = Rectangle.Inflate(FloorLayout.GetBounds(place.Floor), 1, 1);
        Assert.Equal(around.Width * around.Height, FloorLayout.GetOutside(place.Floor).Count + place.Floor.Count);
    }

    private static TypeRules CurvedRules(params RoomShape[] shapes)
    {
        TypeRules rules = new() { Rooms = [TestFloors.MakeRoom("Hollow", passThrough: true, count: 1, floor: null)] };
        rules.Rooms[0].Shapes = [.. shapes];
        rules.Rooms[0].ShortSide = new IntRange { Min = 7, Max = 9 };
        rules.Rooms[0].LongSide = new IntRange { Min = 7, Max = 11 };
        return rules;
    }
}
