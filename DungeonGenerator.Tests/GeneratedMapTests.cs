using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>The map that the generator returns to the caller.</summary>
public class GeneratedMapTests
{
    private static readonly Lazy<GenerationResult> Village = new(() =>
        RoomGenerator.Generate(21, new GenerationSettings { Type = "Village" }, RulesFolder.Shipped));

    private static GeneratedMap Map => Village.Value.Map;

    private static MapPlan Plan => Village.Value.Plan!;

    [Fact]
    public void Every_floor_has_all_eight_layers()
    {
        Assert.Equal((Plan.Width, Plan.Height), (Map.Width, Map.Height));
        Assert.Equal(Enumerable.Range(Plan.BottomFloor, Plan.TopFloor - Plan.BottomFloor + 1), Map.Floors.Keys.Order());
        Assert.All(Map.Floors.Values, floor => Assert.Equal(
            [
                ObjectLayer.Architecture, ObjectLayer.Stairs, ObjectLayer.Secrets, ObjectLayer.Rugs, ObjectLayer.WallItems,
                ObjectLayer.Furniture, ObjectLayer.Clutter, ObjectLayer.Lighting
            ],
            floor.Layers.Keys.Order()));
    }

    [Fact]
    public void Every_step_adds_its_items() => Assert.All(
        [ObjectLayer.Architecture, ObjectLayer.Stairs, ObjectLayer.WallItems, ObjectLayer.Furniture, ObjectLayer.Lighting],
        layer => Assert.Contains(Map.Floors.Values, floor => floor.Layers[layer].Count > 0));

    [Fact]
    public void A_door_replaces_the_wall_and_a_window_is_above_it()
    {
        List<(int Floor, string Item, Point Square)> doors =
        [
            .. from room in Plan.Rooms
               from door in room.Connections
               from square in door.Squares
               select (room.Floor, door.Door, square)
        ];
        List<(int Floor, string Item, Point Square)> windows =
        [
            .. from room in Plan.Rooms
               from window in room.Windows
               from square in window.Squares
               select (room.Floor, window.Item, square)
        ];

        Assert.NotEmpty(doors);
        Assert.NotEmpty(windows);
        Assert.All(doors, door => Assert.Equal(
            door.Item, Map.Floors[door.Floor].Layers[ObjectLayer.Architecture][door.Square]));
        Assert.All(windows, window =>
        {
            Assert.Equal(window.Item, Map.Floors[window.Floor].Layers[ObjectLayer.WallItems][window.Square]);
            Assert.Equal("outside_wall", Map.Floors[window.Floor].Layers[ObjectLayer.Architecture][window.Square]);
        });
    }

    [Fact]
    public void Stairs_and_ladders_are_above_the_wall_or_floor()
    {
        List<TestHouse> houses = TestHouse.LoadAll();
        Assert.Contains(houses, house => house.Plan.Stairs.Count > 0);

        Assert.All(houses, house =>
        {
            GeneratedMap map = house.GetMap();

            Assert.All(house.Plan.Stairs, stairs =>
            {
                HashSet<Point> outside = SquareGeometry.GetOutside(house.Plan.GetUsedSquares(stairs.Floor));
                HashSet<Point> walls = [.. house.Plan.GetRoomsAndHallways()
                    .Where(space => space.Floor == stairs.Floor).SelectMany(space => space.WallSquares)];

                Assert.All(stairs.Squares, square =>
                {
                    string part = stairs.Entrance.Count == 0 ? "" : stairs.Entrance.Contains(square) ? "_entrance" : "_middle";
                    string below = !walls.Contains(square) ? "solid_floor"
                        : SquareGeometry.Directions.Any(step => outside.Contains(square + step)) ? "outside_wall" : "inside_wall";
                    Assert.Equal(stairs.Item + part, map.Floors[stairs.Floor].Layers[ObjectLayer.Stairs][square]);
                    Assert.Equal(below, map.Floors[stairs.Floor].Layers[ObjectLayer.Architecture][square]);
                });
            });
        });
    }

    [Fact]
    public void A_wall_is_outside_if_the_empty_space_around_the_floor_is_beside_it()
    {
        // Two rooms side by side, and a third one below that leaves a corner of the map empty.
        MapPlan plan = new() { Width = 10, Height = 10 };
        plan.Rooms.AddRange([
            TestRooms.MakeRoom(new Rectangle(0, 0, 5, 5)), TestRooms.MakeRoom(new Rectangle(5, 0, 5, 5)),
            TestRooms.MakeRoom(new Rectangle(0, 5, 5, 5))
        ]);
        LayerFillingService layers = new(plan, RuleLoader.LoadObjects(RulesFolder.Shipped));
        layers.AddPlan();
        IReadOnlyDictionary<Point, string> architecture = layers.GetMap().Floors[0].Layers[ObjectLayer.Architecture];

        Assert.All(new Point[] { new(0, 0), new(2, 0), new(0, 4), new(9, 4), new(7, 4), new(4, 7) },
            square => Assert.Equal("outside_wall", architecture[square]));

        // The last one only touches the empty corner diagonally.
        Assert.All(new Point[] { new(4, 2), new(5, 2), new(2, 4), new(2, 5), new(4, 4) },
            square => Assert.Equal("inside_wall", architecture[square]));
        Assert.Equal("solid_floor", architecture[new Point(2, 2)]);
        Assert.DoesNotContain(new Point(7, 7), architecture.Keys);
    }

    [Fact]
    public void Every_room_and_hallway_is_listed_with_its_squares()
    {
        List<TestHouse> houses = TestHouse.LoadAll();
        Assert.Contains(houses, house => house.Plan.Hallways.Count > 0);

        Assert.All(houses, house =>
        {
            GeneratedMap map = house.GetMap();
            List<(int Floor, string Name, HashSet<Point> Squares)> planned =
            [
                .. house.Plan.Rooms.Select(room => (room.Floor, room.Name, room.Squares)),
                .. house.Plan.Hallways.Select(hallway => (hallway.Floor, hallway.Name, hallway.Squares))
            ];

            Assert.Equal(planned.Count, map.Floors.Values.Sum(floor => floor.Rooms.Count));
            Assert.All(planned, place =>
            {
                GeneratedRoom room = Assert.Single(map.Floors[place.Floor].Rooms, room => room.Name == place.Name);
                Assert.True(room.Squares.SetEquals(place.Squares));
            });
        });
    }

    /// <summary>The tests can use internal types too, so the compiler does not check this for them.</summary>
    [Theory]
    [InlineData(typeof(GenerationResult), "Map")]
    [InlineData(typeof(GeneratedMap), "Width", "Height", "Floors")]
    [InlineData(typeof(GeneratedFloor), "Layers", "Rooms")]
    [InlineData(typeof(GeneratedRoom), "Name", "Squares")]
    public void The_map_can_be_read_with_public_types_only(Type type, params string[] properties)
    {
        Assert.True(type.IsPublic);

        // This only finds public properties, and the compiler makes sure that their types are public too.
        Assert.All(properties, property => Assert.NotNull(type.GetProperty(property)));
    }
}
