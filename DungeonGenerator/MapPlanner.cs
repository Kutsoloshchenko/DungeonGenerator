namespace DungeonGenerator;

/// <summary>Plans a whole map: every room, corridor, door and staircase, before anything is drawn.</summary>
[Obsolete(OldWorkflow.Message)]
internal sealed class MapPlanner(long seed, GenerationSettings settings, TypeRules rules)
{
    /// <summary>What did not go as asked, such as a room that was left out.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Runs every step in order. If one fails, the error says which one.</summary>
    public MapPlan Plan()
    {
        FloorWorkflows workflows = PlanningStep.Run("Choose how rooms connect",
            () => FloorWorkflows.Choose(seed, settings, rules));

        List<PlannedRoom> rooms = PlanningStep.Run("Choose the rooms",
            () => RoomListPlanner.Plan(seed, settings, rules, workflows).Where(room => !room.IsSecret).ToList());

        PlanningStep.Run("Put the rooms on floors",
            () => new FloorPlanner(seed, settings, rules, workflows, rooms).Plan());

        PlanningStep.Run("Choose a target size for each room",
            () => SizePlanner.RollTargetSizes(seed, rules, rooms));

        PlanningStep.Run("Choose the shape of the largest floor",
            () => workflows.ChooseFloorShape(rooms, settings));

        GrowingSize size = PlanningStep.Run("Choose the size of the map",
            () => SizePlanner.ChooseMapSize(seed, settings, rules, workflows, rooms));

        MapPlan plan = PlanningStep.Run("Build the floors",
            () => new FloorBuilder(seed, settings, rules, workflows, size, Warnings).Build(rooms));

        ConnectionPlanner connections = new(seed, settings, rules, workflows, plan);
        PlanningStep.Run("Add the stairs", connections.AddStairs);
        PlanningStep.Run("Add the doors", connections.AddDoors);
        PlanningStep.Run("Shorten the corridors", connections.ShortenCorridors);
        PlanningStep.Run("Add the way in and mark the outside walls", connections.FinishOutside);

        return plan;
    }
}
