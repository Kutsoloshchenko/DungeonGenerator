namespace DungeonGenerator;

/// <summary>
/// Plans a whole map by placing every room at its smallest size, and then letting rooms grow while the floors shrink.
/// It runs the steps that concern all floors. What is different for each kind of floor is in its
/// <see cref="FloorGeneratorService"/>: <see cref="AdjacentGeneratorService"/> or <see cref="CorridorGeneratorService"/>.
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

        FloorGenerators generators = PlanningStep.Run("Choose how rooms connect",
            () => FloorGenerators.Choose(seed, settings, rules));
        StandardObjects.AddSecrets(rules, generators);

        // The rooms are laid out with shared walls, so every size is 1 larger until the walls are split. The seed is the
        // same, so the same generators are chosen again.
        GenerationSettings layoutSettings = SharedWallSizes.Enlarge(settings);
        TypeRules layoutRules = SharedWallSizes.Enlarge(rules);
        generators = FloorGenerators.Choose(seed, layoutSettings, layoutRules);

        MapRooms rooms = new RoomChoiceService(seed, layoutSettings, layoutRules, generators, Warnings).ChooseRooms();
        (MapDraft map, FloorStack stack) =
            new RoomPlacementService(seed, layoutSettings, layoutRules, generators, Warnings).PlaceRooms(rooms);

        MapPlan plan = new();
        PlanningStep.Run("Link the floors with stairs and ladders", () => LinkFloors(plan, map, stack, layoutRules));

        // Every floor is filled first, because what lies over or under a floor cannot be cut off.
        PlanningStep.Run("Fill the space that is left over",
            () => map.Floors.ForEach(floor => generators.Get(floor).FillVirtualRooms(map, stack, floor)));
        PlanningStep.Run("Cut off the rest",
            () => map.Floors.ForEach(floor => generators.Get(floor).CutOffVirtualRooms(map, stack, floor, Warnings)));
        PlanningStep.Run("Put the rooms and stairs in the plan", () => stack.AddTo(plan));

        PlanningStep.Run("Add the stairs between corridor floors",
            () => new StairsService(seed, map.LargestFloor, rules, plan).AddStairs());
        PlanningStep.Run("Give every room its own walls", () => WallSplitter.Split(plan));

        // From here on, no walls are shared.
        ConnectionService connections = PlanningStep.Run("Find where doors can go",
            () => new ConnectionService(seed, rules, generators, plan));
        PlanningStep.Run("Add the doors", connections.AddDoors);
        PlanningStep.Run("Shorten the corridors", connections.ShortenCorridors);
        PlanningStep.Run("Add the way in and mark the outside walls", connections.FinishOutside);

        if (settings.SecretExit)
        {
            PlanningStep.Run("Add the secret exit", connections.AddSecretExit);
        }

        Warnings.AddRange(connections.Warnings);

        plan.SetNames();
        FillInSettings(generators, map);
        return plan;
    }

    /// <summary>
    /// Puts every floor over the one next to it: first the floors above the largest one going up, then the floors below
    /// it going down. A pair that is linked is not changed again.
    /// </summary>
    private void LinkFloors(MapPlan plan, MapDraft map, FloorStack stack, TypeRules layoutRules)
    {
        CorridorStacker corridors = new(seed, layoutRules, map, new DraftMaker(seed, layoutRules, map));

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

        stack.WidenStairs();
        stack.RemoveEmptyStairRooms();
    }

    /// <summary>Fills in what was rolled, so that running the settings again gives the same map.</summary>
    private void FillInSettings(FloorGenerators generators, MapDraft map)
    {
        ChosenFloors floors = map.Rooms.Floors;
        settings.ConnectionType = generators.ConnectionType;
        settings.MaxCorridorWidth ??= rules.GetCorridorWidth(null).Max;
        settings.NumberOfRooms = floors.NormalRooms.Count;
        settings.NumberOfSecretRooms = floors.SecretRooms.Count;
        settings.NumberOfSecretPaddings = floors.NumberOfPaddings;
        settings.FloorShape = floors.Shape;
        (settings.BottomFloor, settings.TopFloor) = (floors.Range.Bottom, floors.Range.Top);
        settings.HiddenFloors = floors.Hidden;
        settings.LargestFloorLevel = floors.Largest;

        // The start size has shared walls.
        (settings.MapHorizontalSize, settings.MapVerticalSize) = (map.StartSize.Width - 1, map.StartSize.Height - 1);
    }
}
