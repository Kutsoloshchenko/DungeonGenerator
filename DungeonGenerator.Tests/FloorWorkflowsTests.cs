namespace DungeonGenerator.Tests;

/// <summary>Which kind of floor each floor gets, and which shapes rooms can have there.</summary>
public class FloorWorkflowsTests
{
    [Fact]
    public void Underground_floors_use_their_own_connection_type()
    {
        TypeRules rules = new() { UndergroundConnectionTypes = [ConnectionType.Corridor] };
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };

        FloorWorkflows workflows = FloorWorkflows.Choose(1, settings, rules);
        Assert.IsType<CorridorGeneratorService>(workflows.Get(-1));
        Assert.IsType<AdjacentGeneratorService>(workflows.Get(0));

        rules.UndergroundConnectionTypes = [];
        Assert.IsType<AdjacentGeneratorService>(FloorWorkflows.Choose(1, settings, rules).Get(-1));
    }

    [Fact]
    public void An_empty_list_of_connection_types_means_any_and_the_caller_wins()
    {
        IEnumerable<ConnectionType> rolled = Enumerable.Range(0, 50)
            .Select(seed => FloorWorkflows.Choose(seed, new(), new()).ConnectionType).Distinct();
        Assert.Equal([ConnectionType.Corridor, ConnectionType.Adjacent], rolled.Order());

        TypeRules rules = new() { ConnectionTypes = [ConnectionType.Adjacent] };
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Corridor };
        Assert.Equal(ConnectionType.Corridor, FloorWorkflows.Choose(1, settings, rules).ConnectionType);
    }

    [Fact]
    public void The_shapes_of_a_room_depend_on_the_kind_of_floor()
    {
        TypeRules rules = new() { UndergroundConnectionTypes = [ConnectionType.Corridor] };
        RoomRules room = TestFloors.MakeRoom("Hollow", passThrough: true, count: 1, floor: null);
        room.Shapes = [RoomShape.Rectangle, RoomShape.Cave];
        FloorWorkflows workflows = FloorWorkflows.Choose(1, new() { ConnectionType = ConnectionType.Adjacent }, rules);

        Assert.Equal([RoomShape.Rectangle, RoomShape.Cave], workflows.Get(-1).GetShapes(room));
        Assert.Equal([RoomShape.Rectangle], workflows.Get(0).GetShapes(room));
    }
}
