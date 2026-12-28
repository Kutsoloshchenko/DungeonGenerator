namespace DungeonGenerator;

/// <summary>
/// Plans a whole map by placing every room at its smallest size, and then letting rooms grow while the floors shrink.
/// It runs the steps that concern all floors. What is different for each kind of floor is in its
/// <see cref="FloorWorkflow"/>: <see cref="AdjacentGeneratorService"/> or <see cref="CorridorGeneratorService"/>.
/// </summary>
internal sealed class MapPlannerService(long seed, GenerationSettings settings, TypeRules rules)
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
        StandardObjects.AddSecrets(rules, workflows);
        MapRooms rooms = ChooseRooms(workflows);
        MapPlan plan = new();
        MapDraft map = PlaceRooms(plan, workflows, rooms);
        Connect(plan, workflows, map.LargestFloor);
        FillInSettings(workflows, map);
        return plan;
    }

    /// <summary>Chooses the floors, the rooms, and the floor and shape of each room.</summary>
    private MapRooms ChooseRooms(FloorWorkflows workflows)
    {
        PurposePicker purposes = new(seed, settings, rules, workflows);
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
        MapDraft map = new(seed, rules, workflows, rooms);
        DraftMaker maker = new(seed, rules, map);
        map.StartSize = PlanningStep.Run("Choose the start size",
            new StartSizeChooser(seed, settings, rules, map, maker).Choose);
        PlanningStep.Run("Place the rooms at their smallest",
            new SmallestPlacer(settings.Type, rules, new ShapeChooser(seed, rules, workflows), map, maker, Warnings).Place);

        FloorStack stack = PlanningStep.Run("Grow the rooms and shrink the floors", new FloorGrower(map).GrowAndShrink);
        PlanningStep.Run("Link the floors with stairs and ladders",
            () => LinkFloors(plan, map, stack, new CorridorStacker(seed, rules, map, maker)));

        // Every floor is filled first, because what lies over or under a floor cannot be cut off.
        PlanningStep.Run("Fill the space that is left over",
            () => map.Floors.ForEach(floor => workflows.Get(floor).FillVirtualRooms(map, stack, floor)));
        PlanningStep.Run("Cut off the rest",
            () => map.Floors.ForEach(floor => workflows.Get(floor).CutOffVirtualRooms(map, stack, floor, Warnings)));
        PlanningStep.Run("Put the rooms and stairs in the plan", () => stack.AddTo(plan));
        return map;
    }

    /// <summary>
    /// Puts every floor over the one next to it: first the floors above the largest one going up, then the floors below
    /// it going down. A pair that is linked is not changed again.
    /// </summary>
    private void LinkFloors(MapPlan plan, MapDraft map, FloorStack stack, CorridorStacker corridors)
    {
        foreach (int floor in map.Floors.Skip(1).OrderBy(floor => floor < map.LargestFloor))
        {
            if (map.GetLinker(floor) is { } linker)
            {
                linker.Link(map, stack, floor, Warnings);
            }
            else
            {
                stack.Layouts[floor] = corridors.FinishFloor(plan, stack, floor);
            }
        }
    }

    /// <summary>Adds the doors, the stairs that are still missing and the way in.</summary>
    private void Connect(MapPlan plan, FloorWorkflows workflows, int largestFloor)
    {
        ConnectionService connections = PlanningStep.Run("Find where doors can go",
            () => new ConnectionService(seed, largestFloor, rules, workflows, plan));
        PlanningStep.Run("Add the stairs between corridor floors", connections.AddStairs);
        PlanningStep.Run("Add the doors", connections.AddDoors);
        PlanningStep.Run("Shorten the corridors", connections.ShortenCorridors);
        PlanningStep.Run("Add the way in and mark the outside walls", connections.FinishOutside);
        Warnings.AddRange(connections.Warnings);
    }

    /// <summary>Fills in what was rolled, so that running the settings again gives the same map.</summary>
    private void FillInSettings(FloorWorkflows workflows, MapDraft map)
    {
        ChosenFloors floors = map.Rooms.Floors;
        settings.ConnectionType = workflows.ConnectionType;
        settings.MaxCorridorWidth ??= rules.GetCorridorWidth(null).Max;
        settings.NumberOfRooms = floors.NumberOfRooms;
        settings.NumberOfSecretRooms = floors.SecretRooms.Count;
        settings.NumberOfSecretPaddings = floors.NumberOfPaddings;
        settings.FloorShape = floors.Shape;
        (settings.BottomFloor, settings.TopFloor) = (floors.Range.Bottom, floors.Range.Top);
        settings.HiddenFloors = floors.Hidden;
        settings.LargestFloorLevel = floors.Largest;
        (settings.MapHorizontalSize, settings.MapVerticalSize) = (map.StartSize.Width, map.StartSize.Height);
    }
}
