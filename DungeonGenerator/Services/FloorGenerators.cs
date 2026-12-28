namespace DungeonGenerator;

/// <summary>Decides the connection types before anything else is planned, and chooses the generator of each floor.</summary>
internal sealed class FloorGenerators
{
    private readonly FloorGeneratorService _aboveGround;
    private readonly FloorGeneratorService _underground;

    /// <summary>Rolls the connection types that are not set.</summary>
    public static FloorGenerators Choose(long seed, GenerationSettings settings, TypeRules rules) => new(seed, settings, rules);

    private FloorGenerators(long seed, GenerationSettings settings, TypeRules rules)
    {
        // An empty list means any.
        List<ConnectionType> types = rules.ConnectionTypes.Count > 0
            ? rules.ConnectionTypes
            : [ConnectionType.Corridor, ConnectionType.Adjacent];
        ConnectionType = settings.ConnectionType == ConnectionType.None
            ? SeededRandom.ForStage(seed, GenerationStage.ConnectionType).Pick(types)
            : settings.ConnectionType;

        // There is no setting to fill this in on, so it has its own sub-seed and is rolled again in the next run.
        ConnectionType underground = rules.UndergroundConnectionTypes.Count == 0
            ? ConnectionType
            : SeededRandom.ForStage(seed, GenerationStage.UndergroundConnectionType).Pick(rules.UndergroundConnectionTypes);

        _aboveGround = Make(ConnectionType);
        _underground = Make(underground);

        FloorGeneratorService Make(ConnectionType type) => type == ConnectionType.Corridor
            ? new CorridorGeneratorService(seed, settings, rules)
            : new AdjacentGeneratorService(seed, rules);
    }

    /// <summary>The connection type of floor 0 and up.</summary>
    public ConnectionType ConnectionType { get; }

    public FloorGeneratorService Get(int floor) => floor >= 0 ? _aboveGround : _underground;

    /// <summary>Whether it is certain, before anything is rolled, that rooms share walls on a floor.</summary>
    public static bool IsAlwaysAdjacent(GenerationSettings settings, TypeRules rules, int floor)
    {
        List<ConnectionType> types = floor < 0 && rules.UndergroundConnectionTypes.Count > 0
            ? rules.UndergroundConnectionTypes
            : settings.ConnectionType == ConnectionType.None ? rules.ConnectionTypes : [settings.ConnectionType];
        return types.Count > 0 && types.TrueForAll(type => type == ConnectionType.Adjacent);
    }

    /// <summary>The floors a room can be on, if the map has these floors.</summary>
    public List<int> GetAllowedFloors(RoomRules room, FloorRange range) => range.Floors
        .Where(floor => CanBeOn(room, floor) && (!room.TopFloorOnly || floor == range.Top))
        .ToList();

    /// <summary>Whether a floor is in the range of a room, and the room can have one of its shapes there.</summary>
    public bool CanBeOn(RoomRules room, int floor) =>
        !(floor < room.OnFloors.Min || floor > room.OnFloors.Max) && Get(floor).GetShapes(room).Count > 0;

    /// <summary>How many of this room the floors can have together.</summary>
    public int GetCapacity(RoomRules room, FloorRange range)
    {
        int floors = GetAllowedFloors(room, range).Count;
        return floors == 0 ? 0 : floors * room.MaxPerFloor ?? int.MaxValue;
    }

    /// <summary>Finds a secret room for each hidden floor, so that the other floors can have the rest.</summary>
    /// <param name="range">The floors that are not hidden. Null if they are not chosen yet, and the rest is not checked.</param>
    /// <returns>One room for each hidden floor, in the same order. Null if there is no way.</returns>
    public List<RoomRules>? FindForHiddenFloors(List<RoomRules> secrets, List<int> hidden, FloorRange? range)
    {
        if (hidden.Count == 0)
        {
            return range is null || secrets.TrueForAll(rule =>
                secrets.Count(other => other == rule) <= GetCapacity(rule, range.Value)) ? [] : null;
        }

        foreach (RoomRules rule in secrets.Distinct().Where(rule => CanBeOn(rule, hidden[0])))
        {
            List<RoomRules> left = [.. secrets];
            left.Remove(rule);

            if (FindForHiddenFloors(left, hidden[1..], range) is { } others)
            {
                return [rule, .. others];
            }
        }

        return null;
    }
}
