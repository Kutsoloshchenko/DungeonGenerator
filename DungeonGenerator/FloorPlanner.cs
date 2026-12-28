namespace DungeonGenerator;

/// <summary>Chooses the floors and puts each room on one. Planning step 4.</summary>
[Obsolete(OldWorkflow.Message)]
internal sealed class FloorPlanner(
    long seed, GenerationSettings settings, TypeRules rules, FloorWorkflows workflows, List<PlannedRoom> rooms)
{
    /// <summary>
    /// Sets the floor of every normal room. Secret rooms get theirs later.
    /// The floor range and largest floor are filled in on the settings if they are not set.
    /// </summary>
    [Obsolete(OldWorkflow.Message)]
    public void Plan()
    {
        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.Floors);
        List<PlannedRoom> shuffled = rooms.OrderBy(_ => random.NextUInt64()).ToList();
        (int bottom, int top) = ChooseFloorRange(random, shuffled);
        PlaceRooms(random, shuffled, FillEmptyFloors(random, shuffled, bottom, top), bottom, top);
    }

    /// <summary>Rolls between the ranges that have a place for every room and leave the fewest floors empty.</summary>
    private (int Bottom, int Top) ChooseFloorRange(SeededRandom random, List<PlannedRoom> rooms)
    {
        (int lowestBottom, int highestBottom, int lowestTop, int highestTop) = SettingsCheck.GetFloorLimits(settings, rules);

        List<(int Bottom, int Top, int EmptyFloors)> ranges = [];

        for (int bottom = lowestBottom; bottom <= highestBottom; bottom++)
        {
            for (int top = lowestTop; top <= highestTop; top++)
            {
                if (HasPlaceForAll(rooms, bottom, top))
                {
                    int emptyFloors = PickRoomForEachFloor(rooms, bottom, top).Count(pair => pair.Room is null);
                    ranges.Add((bottom, top, emptyFloors));
                }
            }
        }

        if (ranges.Count == 0)
        {
            throw new ArgumentException($"The rooms of {settings.Type} do not fit together on any range of floors.");
        }

        int fewest = ranges.Min(range => range.EmptyFloors);
        ranges = ranges.Where(range => range.EmptyFloors == fewest).ToList();

        // An empty floor needs a room that the others can spare, and a smaller range leaves more of those.
        (settings.BottomFloor, settings.TopFloor, _) =
            fewest == 0 ? random.Pick(ranges) : ranges.MinBy(range => range.Top - range.Bottom);

        // The type file may name a floor this map does not have. The closest one is used then.
        settings.LargestFloorLevel ??= Math.Clamp(
            rules.LargestFloorLevel, settings.BottomFloor.Value, settings.TopFloor.Value);
        return (settings.BottomFloor.Value, settings.TopFloor.Value);
    }

    private bool HasPlaceForAll(List<PlannedRoom> rooms, int bottom, int top) =>
        rooms.CountBy(room => room.Purpose).All(purpose =>
        {
            RoomRules rule = rules.GetRoom(purpose.Key);
            int floors = workflows.GetAllowedFloors(rule, bottom, top).Count;
            return floors > 0 && !(purpose.Value > rule.MaxPerFloor * floors);
        });

    /// <summary>Picks a different room for every floor, so no floor stays empty. Null if none is left for a floor.</summary>
    private List<(int Floor, PlannedRoom? Room)> PickRoomForEachFloor(List<PlannedRoom> rooms, int bottom, int top)
    {
        // The way into the map is on floor 0, so one room that can have it is kept for that floor.
        PlannedRoom? entrance = rooms.Find(room =>
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            return rule.HasEntrance && workflows.GetAllowedFloors(rule, bottom, top).Contains(0);
        });

        List<PlannedRoom> unused = rooms.Where(room => room != entrance).ToList();
        List<(int, PlannedRoom?)> picked = [];

        for (int floor = bottom; floor <= top; floor++)
        {
            if (floor == 0 && entrance is not null)
            {
                picked.Add((floor, entrance));
                continue;
            }

            // Going up from the bottom, the room that can go the least far up is used first,
            // so rooms that also fit higher floors are kept for those.
            PlannedRoom? room = unused
                .Where(room => workflows.GetAllowedFloors(rules.GetRoom(room.Purpose), bottom, top).Contains(floor))
                .OrderBy(room => workflows.GetAllowedFloors(rules.GetRoom(room.Purpose), bottom, top).Max())
                .FirstOrDefault();

            if (room is not null)
            {
                unused.Remove(room);
            }

            picked.Add((floor, room));
        }

        return picked;
    }

    /// <summary>Gives optional rooms a new purpose until every floor has a room that can go there.</summary>
    // The spec says every floor has a room, but not what to do if none of the picked purposes can go there.
    /// <returns>A room for every floor.</returns>
    [Obsolete(OldWorkflow.Message)]
    private List<(int Floor, PlannedRoom? Room)> FillEmptyFloors(
        SeededRandom random, List<PlannedRoom> rooms, int bottom, int top)
    {
        while (true)
        {
            List<(int Floor, PlannedRoom? Room)> picked = PickRoomForEachFloor(rooms, bottom, top);
            List<int> emptyFloors = picked.Where(pair => pair.Room is null).Select(pair => pair.Floor).ToList();

            if (emptyFloors.Count == 0)
            {
                return picked;
            }

            List<RoomRules> purposes = rules.Rooms
                .Where(rule => rule is { IsSecret: false, ScalesEvery: null, Weight: > 0 })
                .Where(rule => workflows.GetAllowedFloors(rule, bottom, top).Contains(emptyFloors[0]))
                .Where(rule => !(rooms.Count(room => room.Purpose == rule.Purpose) >= rule.Count.Max))
                .ToList();

            // The room on floor 0 stays, because it may be the only one that can have the way into the map.
            List<PlannedRoom> optional = rooms
                .Where(room => IsOptional(room, rules, rooms) && !picked.Contains((0, room)))
                .ToList();

            if (purposes.Count == 0
                || !TrySwap(random.PickWeighted(purposes, rule => rule.Weight).Purpose, optional, emptyFloors.Count))
            {
                throw new ArgumentException(
                    $"{settings.Type} has no room left for floor {emptyFloors[0]}. Use more rooms or fewer floors.");
            }
        }

        // The rooms are in random order, so the first one that helps is a random one.
        bool TrySwap(string purpose, List<PlannedRoom> optional, int emptyFloors)
        {
            foreach (PlannedRoom room in optional)
            {
                string oldPurpose = room.Purpose;
                room.Purpose = purpose;

                if (PickRoomForEachFloor(rooms, bottom, top).Count(pair => pair.Room is null) < emptyFloors)
                {
                    return true;
                }

                room.Purpose = oldPurpose;
            }

            return false;
        }
    }

    private void PlaceRooms(
        SeededRandom random, List<PlannedRoom> rooms, List<(int Floor, PlannedRoom? Room)> firstRooms, int bottom, int top)
    {
        List<PlannedRoom> placed = [];

        foreach ((int floor, PlannedRoom? room) in firstRooms)
        {
            workflows.PutOnFloor(room!, floor);
            placed.Add(room!);
        }

        // Rooms with the least choice go first, so the others can be spread around them.
        foreach (PlannedRoom room in rooms.Except(placed)
            .OrderBy(room => workflows.GetAllowedFloors(rules.GetRoom(room.Purpose), bottom, top).Count)
            .ToList())
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            List<int> floors = workflows.GetAllowedFloors(rule, bottom, top)
                .Where(floor => !(placed.Count(other => other.Floor == floor && other.Purpose == room.Purpose)
                    >= rule.MaxPerFloor))
                .ToList();

            // Other floors only get more rooms than the largest floor if there is no other place.
            int largestFloor = settings.LargestFloorLevel!.Value;
            int roomsOnLargest = placed.Count(other => other.Floor == largestFloor);
            List<int> preferred = floors
                .Where(floor => floor == largestFloor || placed.Count(other => other.Floor == floor) < roomsOnLargest)
                .ToList();

            workflows.PutOnFloor(room, random.Pick(preferred.Count > 0 ? preferred : floors));
            placed.Add(room);
        }
    }

    /// <summary>Whether the map can do without this room: it is not needed for a minimum or scaling count.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static bool IsOptional(PlannedRoom room, TypeRules rules, List<PlannedRoom> rooms)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        int needed = rule.ScalesEvery is null ? rule.Count.Min ?? 0 : RoomChooser.GetScaledCount(rule, rooms.Count);
        return rooms.Count(other => other.Purpose == room.Purpose) > needed;
    }
}
