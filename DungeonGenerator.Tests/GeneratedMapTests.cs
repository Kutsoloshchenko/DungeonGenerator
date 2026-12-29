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
    public void Every_floor_has_all_four_layers()
    {
        Assert.Equal((Plan.Width, Plan.Height), (Map.Width, Map.Height));
        Assert.Equal(Enumerable.Range(Plan.BottomFloor, Plan.TopFloor - Plan.BottomFloor + 1), Map.Floors.Keys.Order());
        Assert.All(Map.Floors.Values, floor => Assert.Equal(
            [ObjectLayer.Architecture, ObjectLayer.Furniture, ObjectLayer.Clutter, ObjectLayer.Lighting],
            floor.Layers.Keys.Order()));
    }

    [Fact]
    public void Every_step_adds_its_items() => Assert.All(
        [ObjectLayer.Architecture, ObjectLayer.Furniture, ObjectLayer.Lighting],
        layer => Assert.Contains(Map.Floors.Values, floor => floor.Layers[layer].Count > 0));

    [Fact]
    public void A_door_or_window_replaces_the_wall()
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
        Assert.All(doors.Concat(windows), placed => Assert.Equal(
            placed.Item, Map.Floors[placed.Floor].Layers[ObjectLayer.Architecture][placed.Square]));
    }

    [Fact]
    public void Every_room_is_listed_with_its_squares()
    {
        Assert.Equal(Plan.Rooms.Count, Map.Floors.Values.Sum(floor => floor.Rooms.Count));
        Assert.All(Plan.Rooms, planned =>
        {
            GeneratedRoom room = Assert.Single(Map.Floors[planned.Floor].Rooms, room => room.Name == planned.Name);
            Assert.True(room.Squares.SetEquals(planned.Squares));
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
