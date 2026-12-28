namespace DungeonGenerator;

/// <summary>
/// Plans a whole map by placing every room at its smallest size, and then letting rooms grow while the floors shrink.
/// This is the workflow in use. <see cref="OldWorkflow"/> says what is kept of the one before it.
/// </summary>
internal sealed class SmallestFirstPlanner(long seed, GenerationSettings settings, TypeRules rules)
{
    /// <summary>What did not go as asked, such as a padding that was left out.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Runs every step in order. If one fails, the error says which one.</summary>
    public MapPlan Plan()
    {
        Warnings.AddRange(rules.EnlargeSmallRooms());

        // Settings that can never work are the caller's mistake, so this error does not name a step.
        SettingsCheck.Check(settings, rules);
        settings.MaxCorridorWidth ??= rules.GetCorridorWidth(null).Max;

        FloorWorkflows workflows = PlanningStep.Run("Choose how rooms connect",
            () => FloorWorkflows.Choose(seed, settings, rules));

        RoomChooser chooser = new(seed, settings, rules, workflows, Warnings);
        PlanningStep.Run("Choose the floors and the floor shape", chooser.ChooseFloors);
        PlanningStep.Run("Choose the rooms", chooser.MakeRooms);
        PlanningStep.Run("Put the rooms on floors", chooser.PutOnFloors);
        PlanningStep.Run("Add halls", chooser.AddHalls);
        PlanningStep.Run("Choose the shape of the rooms", chooser.ChooseShapes);

        MapDraft map = PlanningStep.Run("Choose between stairs and ladders",
            () => new MapDraft(seed, settings, rules, workflows, chooser));
        DraftMaker maker = new(seed, rules, map);
        PlanningStep.Run("Choose the start size",
            new StartSizeChooser(seed, settings, rules, chooser, map, maker).Choose);
        PlanningStep.Run("Place the rooms at their smallest",
            new SmallestPlacer(settings, rules, chooser, map, maker, Warnings).Place);

        MapPlan plan = new();
        FloorStack.Placed placed = PlanningStep.Run("Grow the rooms and shrink the floors",
            () => new FloorGrower(seed, map, new CorridorGrower(seed, rules, map, maker)).GrowAndShrink(plan));
        PlanningStep.Run("Divide rooms that are too large", () => new ExtraPaddings(rules, map, placed).Add());
        PlanningStep.Run("Put the rooms and stairs in the plan", () => map.AddTo(plan, placed));

        ConnectionPlanner connections = PlanningStep.Run("Find where doors can go",
            () => new ConnectionPlanner(seed, settings, rules, workflows, plan));
        PlanningStep.Run("Add the stairs between corridor floors", connections.AddStairs);
        PlanningStep.Run("Add the doors", connections.AddDoors);
        PlanningStep.Run("Shorten the corridors", connections.ShortenCorridors);
        PlanningStep.Run("Add the way in and mark the outside walls", connections.FinishOutside);
        Warnings.AddRange(connections.Warnings);

        return plan;
    }
}
