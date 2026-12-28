namespace DungeonGenerator;

/// <summary>The rooms of a map while its floors are built. Rooms can still move to a floor that is not built yet.</summary>
[Obsolete(OldWorkflow.Message)]
internal sealed class RoomPool(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, List<PlannedRoom> rooms,
    List<string> warnings)
{
    public List<PlannedRoom> Rooms { get; } = [.. rooms];

    /// <summary>The floors that are not built yet, the ones closest to the largest floor first.</summary>
    public List<int> NotBuilt { get; } = Enumerable
        .Range(settings.BottomFloor!.Value, settings.TopFloor!.Value - settings.BottomFloor.Value + 1)
        .OrderBy(floor => Math.Abs(floor - settings.LargestFloorLevel!.Value))
        .ToList();

    public List<PlannedRoom> GetRooms(int floor) => Rooms.Where(room => room.Floor == floor).ToList();

    /// <summary>Moves a random optional room to a floor that is not built yet, or drops one if none can move.</summary>
    public void MoveOrDropRoom(SeededRandom random, int floor)
    {
        List<PlannedRoom> optional = GetRooms(floor).Where(CanSpare).ToList();

        if (optional.Count == 0)
        {
            throw new ArgumentException(
                $"The rooms {settings.Type} needs on floor {floor} do not fit.");
        }

        List<PlannedRoom> movable = optional.Where(room => GetOtherFloors(room).Count > 0).ToList();

        if (movable.Count > 0)
        {
            PlannedRoom moved = random.Pick(movable);
            workflows.PutOnFloor(moved, random.Pick(GetOtherFloors(moved)));
            return;
        }

        PlannedRoom dropped = random.Pick(optional);
        Rooms.Remove(dropped);
        warnings.Add($"{dropped.Purpose} did not fit on floor {floor} and was left out.");

        List<int> GetOtherFloors(PlannedRoom room) =>
            NotBuilt.Where(other => HasPlace(rules.GetRoom(room.Purpose), other)).ToList();
    }

    /// <summary>Turns a room into one with another purpose, on this floor.</summary>
    public void Replace(PlannedRoom room, string purpose, int floor)
    {
        room.Purpose = purpose;
        workflows.PutOnFloor(room, floor);
        SizePlanner.RollTargetSize(SeededRandom.ForRoom(seed, GenerationStage.RoomSizes, room.Id), rules, room);
    }

    /// <summary>Whether a floor and the map still work without this room.</summary>
    public bool CanSpare(PlannedRoom room)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        List<PlannedRoom> others = GetRooms(room.Floor).Where(other => other != room).ToList();

        // The way into the map stays on floor 0, and every part of the floor shape needs an open room.
        bool isOnlyEntrance = room.Floor == 0 && rule.HasEntrance
            && !others.Any(other => rules.GetRoom(other.Purpose).HasEntrance);
        bool isNeededForShape = room.Floor == settings.LargestFloorLevel && rule.PassThrough
            && others.Count(other => rules.GetRoom(other.Purpose).PassThrough)
                < FloorOutline.GetOpenRoomsNeeded(workflows.Get(room.Floor).FloorShape);

        return others.Count > 0 && !isOnlyEntrance && !isNeededForShape && FloorPlanner.IsOptional(room, rules, Rooms);
    }

    /// <summary>Whether the rules allow one more of this room on a floor.</summary>
    public bool HasPlace(RoomRules rule, int floor) =>
        workflows.GetAllowedFloors(rule, settings.BottomFloor!.Value, settings.TopFloor!.Value).Contains(floor)
        && !(GetRooms(floor).Count(room => room.Purpose == rule.Purpose) >= rule.MaxPerFloor);
}
