namespace DungeonGenerator;

/// <summary>Decides the connection types before anything else is planned, and chooses the workflow of each floor.</summary>
internal sealed class FloorWorkflows
{
    private readonly TypeRules _rules;
    private readonly FloorWorkflow _aboveGround;
    private readonly FloorWorkflow _underground;

    /// <summary>Rolls the connection types. The one for floor 0 and up is filled in on the settings if it is not set.</summary>
    public static FloorWorkflows Choose(long seed, GenerationSettings settings, TypeRules rules) => new(seed, settings, rules);

    private FloorWorkflows(long seed, GenerationSettings settings, TypeRules rules)
    {
        _rules = rules;

        if (settings.ConnectionType == ConnectionType.None)
        {
            // An empty list means any.
            List<ConnectionType> types = rules.ConnectionTypes.Count > 0
                ? rules.ConnectionTypes
                : [ConnectionType.Corridor, ConnectionType.Adjacent];

            settings.ConnectionType = SeededRandom.ForStage(seed, GenerationStage.ConnectionType).Pick(types);
        }

        // There is no setting to fill this in on, so it has its own sub-seed and is rolled again in the next run.
        ConnectionType underground = rules.UndergroundConnectionTypes.Count == 0
            ? settings.ConnectionType
            : SeededRandom.ForStage(seed, GenerationStage.UndergroundConnectionType).Pick(rules.UndergroundConnectionTypes);

        _aboveGround = Make(settings.ConnectionType);
        _underground = Make(underground);

        FloorWorkflow Make(ConnectionType type) => type == ConnectionType.Corridor
            ? new CorridorWorkflow(settings, rules)
            : new AdjacentWorkflow(seed, settings, rules);
    }

    public FloorWorkflow Get(int floor) => floor >= 0 ? _aboveGround : _underground;

    /// <summary>Whether it is certain, before anything is rolled, that rooms share walls on a floor.</summary>
    public static bool IsAlwaysAdjacent(GenerationSettings settings, TypeRules rules, int floor)
    {
        List<ConnectionType> types = floor < 0 && rules.UndergroundConnectionTypes.Count > 0
            ? rules.UndergroundConnectionTypes
            : settings.ConnectionType == ConnectionType.None ? rules.ConnectionTypes : [settings.ConnectionType];
        return types.Count > 0 && types.TrueForAll(type => type == ConnectionType.Adjacent);
    }

    [Obsolete(OldWorkflow.Message)]
    public void ChooseFloorShape(List<PlannedRoom> rooms, GenerationSettings settings) =>
        Get(settings.LargestFloorLevel!.Value).ChooseFloorShape(rooms.Where(room => room.Floor == settings.LargestFloorLevel).ToList());

    /// <summary>The floors a room can be on, if the map has the floors from bottom to top.</summary>
    public List<int> GetAllowedFloors(RoomRules room, int bottom, int top) =>
        Enumerable.Range(bottom, top - bottom + 1)
            .Where(floor => CanBeOn(room, floor) && (!room.TopFloorOnly || floor == top))
            .ToList();

    /// <summary>Whether a floor is in the range of a room, and the room can have one of its shapes there.</summary>
    public bool CanBeOn(RoomRules room, int floor) =>
        !(floor < room.OnFloors.Min || floor > room.OnFloors.Max) && Get(floor).GetShapes(room).Count > 0;

    /// <summary>Puts a room on a floor, and settles which shapes it can have there.</summary>
    public void PutOnFloor(PlannedRoom room, int floor)
    {
        room.Floor = floor;
        room.Shapes = Get(floor).GetShapes(_rules.GetRoom(room.Purpose));
    }
}
