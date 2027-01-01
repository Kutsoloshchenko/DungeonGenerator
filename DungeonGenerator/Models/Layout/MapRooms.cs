namespace DungeonGenerator;

/// <summary>All rooms of a map while it is planned, and what the rules say about their floors.</summary>
internal sealed class MapRooms(TypeRules rules, FloorGenerators generators, ChosenFloors floors, List<PlannedRoom> rooms)
{
    /// <summary>
    /// All rooms, secret rooms and paddings included. Once they have a floor, the ones the map needs most are first, and
    /// they are placed in this order.
    /// </summary>
    public List<PlannedRoom> All { get; } = rooms;

    public ChosenFloors Floors => floors;

    /// <summary>The rooms that are not secret.</summary>
    public List<PlannedRoom> GetNormal() => All.Where(room => !room.IsSecret).ToList();

    /// <summary>The normal rooms that are not needed for a minimum or scaling count.</summary>
    public List<PlannedRoom> GetOptional()
    {
        List<PlannedRoom> normal = GetNormal();
        return normal
            .GroupBy(room => room.Purpose)
            .SelectMany(group =>
            {
                RoomRules rule = rules.GetRoom(group.Key);
                int needed = rule.ScalesEvery is null ? rule.Count.Min ?? 0 : rule.GetScaledCount(normal.Count);
                return group.Skip(needed);
            })
            .ToList();
    }

    public List<PlannedRoom> GetRooms(int floor) => All.Where(room => room.Floor == floor).ToList();

    /// <summary>Whether a floor with these rooms is hidden: it has nothing but secret ones.</summary>
    public static bool IsHidden(List<PlannedRoom> onFloor) => onFloor.Count > 0 && onFloor.TrueForAll(room => room.IsSecret);

    public RoomRules GetRule(PlannedRoom room) => rules.GetRoom(room.Purpose);

    /// <summary>The space that these rooms need at their smallest.</summary>
    public int GetSpace(IEnumerable<PlannedRoom> needed) =>
        needed.Sum(room => RoomPiece.GetArea(RoomPiece.GetSmallest(GetRule(room))));

    /// <summary>The floors a room can be on. An extra floor is only one of them for the rooms that are always there.</summary>
    // Corridor floors already have gaps between their rooms, so paddings are only on floors where rooms share walls.
    public List<int> GetAllowedFloors(PlannedRoom room) => generators.GetAllowedFloors(GetRule(room), floors.Range)
        .Where(floor => !room.IsPadding || generators.Get(floor).SharesWalls)
        .ToList();

    /// <summary>The same for a purpose.</summary>
    public bool CanBeOn(RoomRules rule, int floor) => generators.GetAllowedFloors(rule, floors.Range).Contains(floor);

    /// <summary>What the floors of a range still need, if only these rooms are on them.</summary>
    public List<FloorNeed> FindNeeds(FloorRange range, IEnumerable<PlannedRoom> placed) => FloorNeed.FindAll(
        generators, range, floors.Largest, floors.Shape, placed.Select(room => (GetRule(room), room.Floor)));
}
