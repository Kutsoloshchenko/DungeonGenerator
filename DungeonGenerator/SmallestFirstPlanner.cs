namespace DungeonGenerator;

/// <summary>
/// Plans a whole map by placing every room at its smallest size, and then letting rooms grow while the floors shrink.
/// It runs the steps that concern all floors. What is different for each kind of floor is in its
/// <see cref="FloorWorkflow"/>: <see cref="AdjacentGeneratorService"/> or <see cref="CorridorWorkflow"/>.
/// </summary>
internal sealed class SmallestFirstPlanner(long seed, GenerationSettings settings, TypeRules rules)
{
    /// <summary>What did not go as asked, such as a padding that was left out.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>
    /// Runs every step in order. If one fails, the error says which one. The settings that are not set are filled in once
    /// the map is done.
    /// </summary>
    public MapPlan Plan()
    {
        Warnings.AddRange(rules.EnlargeSmallRooms());

        // Settings that can never work are the caller's mistake, so this error does not name a step.
        SettingsCheck.Check(settings, rules);

        FloorWorkflows workflows = PlanningStep.Run("Choose how rooms connect",
            () => FloorWorkflows.Choose(seed, settings, rules));
        MapRooms rooms = ChooseRooms(workflows);
        MapPlan plan = new();
        MapDraft map = PlaceRooms(plan, workflows, rooms);
        Connect(plan, workflows, map.LargestFloor);
        FillInSettings(workflows, map, plan);
        return plan;
    }

    /// <summary>Chooses the floors, the rooms, and the floor and shape of each room.</summary>
    private MapRooms ChooseRooms(FloorWorkflows workflows)
    {
        PurposePicker purposes = new(seed, settings.Type, rules, workflows);
        ChosenFloors floors = PlanningStep.Run("Choose the floors and the floor shape",
            new FloorChooser(seed, settings, rules, workflows, purposes, Warnings).Choose);
        MapRooms rooms = PlanningStep.Run("Choose the rooms",
            () => new MapRooms(rules, workflows, floors, purposes.MakeRooms(floors)));
        PlanningStep.Run("Put the rooms on floors",
            () => new RoomDistributor(seed, settings.Type, workflows, rooms, Warnings).Distribute());
        PlanningStep.Run("Add halls", () => floors.Range.Floors.ToList().ForEach(floor => workflows.Get(floor).AddHall(rooms, floor)));
        PlanningStep.Run("Choose the shape of the rooms", () => rooms.All.ForEach(new ShapeChooser(seed, rules, workflows).Choose));
        return rooms;
    }

    /// <summary>Finds the final size of every floor, and the place of every room and of the stairs between them.</summary>
    private MapDraft PlaceRooms(MapPlan plan, FloorWorkflows workflows, MapRooms rooms)
    {
        MapDraft map = PlanningStep.Run("Choose between stairs and ladders", () => new MapDraft(seed, rules, workflows, rooms));
        DraftMaker maker = new(seed, rules, map);
        map.StartSize = PlanningStep.Run("Choose the start size",
            new StartSizeChooser(seed, settings, rules, map, maker).Choose);
        PlanningStep.Run("Place the rooms at their smallest",
            new SmallestPlacer(settings.Type, rules, new ShapeChooser(seed, rules, workflows), map, maker, Warnings).Place);

        FloorStack.Placed placed = PlanningStep.Run("Grow the rooms and shrink the floors",
            () => new FloorGrower(map, new CorridorStacker(seed, rules, map, maker)).GrowAndShrink(plan));
        PlanningStep.Run("Divide rooms that are too large",
            () => map.Floors.ForEach(floor => workflows.Get(floor).DivideLargeRooms(map, placed, floor)));
        PlanningStep.Run("Put the rooms and stairs in the plan", () => map.AddTo(plan, placed));
        return map;
    }

    /// <summary>Adds the doors, the stairs that are still missing and the way in.</summary>
    private void Connect(MapPlan plan, FloorWorkflows workflows, int largestFloor)
    {
        ConnectionPlanner connections = PlanningStep.Run("Find where doors can go",
            () => new ConnectionPlanner(seed, largestFloor, rules, workflows, plan));
        PlanningStep.Run("Add the stairs between corridor floors", connections.AddStairs);
        PlanningStep.Run("Add the doors", connections.AddDoors);
        PlanningStep.Run("Shorten the corridors", connections.ShortenCorridors);
        PlanningStep.Run("Add the way in and mark the outside walls", connections.FinishOutside);
        Warnings.AddRange(connections.Warnings);
    }

    /// <summary>Fills in what was rolled, so that running the settings again gives the same map.</summary>
    private void FillInSettings(FloorWorkflows workflows, MapDraft map, MapPlan plan)
    {
        ChosenFloors floors = map.Rooms.Floors;
        settings.ConnectionType = workflows.ConnectionType;
        settings.MaxCorridorWidth ??= rules.GetCorridorWidth(null).Max;
        settings.NumberOfRooms = floors.NumberOfRooms;
        settings.NumberOfSecretRooms = floors.SecretRooms.Count;
        settings.NumberOfSecretPaddings = floors.NumberOfPaddings;
        settings.FloorShape = floors.Shape;
        settings.LargestFloorLevel = floors.Largest;
        (settings.MapHorizontalSize, settings.MapVerticalSize) = (map.StartSize.Width, map.StartSize.Height);

        // An end with a hidden floor is left out, so a rerun hides it again.
        settings.BottomFloor = plan.BottomFloor < floors.Range.Bottom ? null : floors.Range.Bottom;
        settings.TopFloor = plan.TopFloor > floors.Range.Top ? null : floors.Range.Top;
    }
}
