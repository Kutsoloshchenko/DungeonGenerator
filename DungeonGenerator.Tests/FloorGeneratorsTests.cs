namespace DungeonGenerator.Tests;

/// <summary>Which kind of floor each floor gets, and which shapes rooms can have there.</summary>
public class FloorGeneratorsTests
{
    [Fact]
    public void Underground_floors_use_their_own_connection_type()
    {
        TypeRules rules = new() { UndergroundConnectionTypes = [ConnectionType.Corridor] };
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };

        FloorGenerators generators = FloorGenerators.Choose(1, settings, rules);
        Assert.IsType<CorridorGeneratorService>(generators.Get(-1));
        Assert.IsType<AdjacentGeneratorService>(generators.Get(0));

        rules.UndergroundConnectionTypes = [];
        Assert.IsType<AdjacentGeneratorService>(FloorGenerators.Choose(1, settings, rules).Get(-1));
    }

    [Fact]
    public void An_empty_list_of_connection_types_means_any_and_the_caller_wins()
    {
        IEnumerable<ConnectionType> rolled = Enumerable.Range(0, 50)
            .Select(seed => FloorGenerators.Choose(seed, new(), new()).ConnectionType).Distinct();
        Assert.Equal([ConnectionType.Corridor, ConnectionType.Adjacent], rolled.Order());

        TypeRules rules = new() { ConnectionTypes = [ConnectionType.Adjacent] };
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Corridor };
        Assert.Equal(ConnectionType.Corridor, FloorGenerators.Choose(1, settings, rules).ConnectionType);
    }

    [Fact]
    public void The_shapes_of_a_room_depend_on_the_kind_of_floor()
    {
        TypeRules rules = new() { UndergroundConnectionTypes = [ConnectionType.Corridor] };
        RoomRules room = TestFloors.MakeRoom("Hollow", passThrough: true, count: 1, floor: null);
        room.Shapes = [RoomShape.Rectangle, RoomShape.Cave];
        FloorGenerators generators = FloorGenerators.Choose(1, new() { ConnectionType = ConnectionType.Adjacent }, rules);

        Assert.Equal([RoomShape.Rectangle, RoomShape.Cave], generators.Get(-1).GetShapes(room));
        Assert.Equal([RoomShape.Rectangle], generators.Get(0).GetShapes(room));
    }
}
