using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Places every floor with its rooms at their smallest, before any floor shrinks. Planning step 10.
/// </summary>
internal sealed class SmallestPlacer(
    string? type, TypeRules rules, ShapeChooser shapes, MapDraft map, DraftMaker maker, StairsPlanner stairs, List<string> warnings)
{
    /// <summary>How many other places for the stairs are tried before a floor gets a ladder.</summary>
    private const int StairsTries = 5;

    /// <summary>
    /// Places all floors. A room matters more than stairs, so if the rooms do not fit, all floors are placed again without
    /// stairs.
    /// </summary>
    public void Place()
    {
        bool hadStairs = map.Stairs.Count > 0;
        List<(PlannedRoom Room, int Floor, RoomShape Shape)> before =
            map.Rooms.All.Select(room => (room, room.Floor, room.Shape)).ToList();

        try
        {
            PlaceFloors();
        }
        catch (ArgumentException) when (hadStairs)
        {
            map.Stairs.Clear();
            map.Drafts.Clear();
            before.ForEach(old => (old.Room.Floor, old.Room.Shape) = (old.Floor, old.Shape));
            PlaceFloors();
        }
    }

    /// <summary>
    /// Places all floors. Rooms that do not fit are tried on every other floor. Stairs have a fixed place, and
    /// ladders play no part yet.
    /// </summary>
    private void PlaceFloors()
    {
        List<PlannedRoom> leftOver = map.Floors.SelectMany(PlaceFloor).ToList();

        foreach (PlannedRoom room in leftOver.OrderBy(map.Rooms.All.IndexOf))
        {
            int floor = room.Floor;

            if (TryMove(room))
            {
                continue;
            }

            if (!room.IsPadding && TryLastChance(room, floor))
            {
                continue;
            }

            if (!CanBeLeftOut(room))
            {
                throw new ArgumentException($"{room.Purpose} does not fit on any floor, even at its smallest size.");
            }

            map.Rooms.All.Remove(room);
            warnings.Add(room.IsPadding
                ? "A secret padding did not fit on any floor and was left out."
                : $"{room.Purpose} did not fit on floor {floor} and was left out.");
        }
    }

    /// <summary>Whether the map works without a room: a padding, or an optional room of an extra floor.</summary>
    private bool CanBeLeftOut(PlannedRoom room)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        return room.IsPadding
            || (rule.IsOnExtraFloor && map.Rooms.All.Count(other => other.Purpose == room.Purpose) > (rule.Count.Min ?? 0));
    }

    /// <summary>Places a floor with all rooms if they fit, and otherwise with as many as possible.</summary>
    /// <returns>The rooms that are left over.</returns>
    private List<PlannedRoom> PlaceFloor(int floor)
    {
        List<PlannedRoom> rooms = map.Rooms.GetRooms(floor);

        if (TryPlaceWithStairs(floor, rooms))
        {
            return [];
        }

        // The rooms the floor shape cannot do without go first, and one of them is open.
        rooms.ForEach(room => room.Shape = RoomShape.Rectangle);
        int needed = floor == map.LargestFloor ? FloorOutline.GetRoomsNeeded(map.Shape) : 1;
        List<PlannedRoom> kept = needed == 1 ? [] : rooms
            .OrderByDescending(room => room == rooms.Find(other => rules.GetRoom(other.Purpose).PassThrough))
            .Take(needed)
            .ToList();
        List<PlannedRoom> leftOver = [];
        bool isPlaced = kept.Count > 0 && TryPlace(floor, kept);

        foreach (PlannedRoom room in rooms.Except(kept).ToList())
        {
            // Normal rooms go first. A secret room or padding alone does not fill a floor, unless it is hidden.
            if ((isPlaced || !room.IsSecret || map.IsHidden(floor)) && TryPlace(floor, [.. kept, room]))
            {
                kept.Add(room);
                isPlaced = true;
            }
            else
            {
                leftOver.Add(room);
            }
        }

        // An extra floor can be left out, unless it is hidden.
        return isPlaced || !(map.Rooms.Floors.Range.Contains(floor) || map.IsHidden(floor))
            ? leftOver
            : throw new ArgumentException($"The rooms {type} needs on floor {floor} do not fit, even at their smallest size.");
    }

    /// <summary>Places a floor with all rooms. If that does not work, its stairs get another place, and then become a ladder.</summary>
    private bool TryPlaceWithStairs(int floor, List<PlannedRoom> rooms)
    {
        bool isPlaced = TryPlaceInAnyShape(floor, rooms);

        for (int i = 0; i < StairsTries && !isPlaced && stairs.Move(floor, PlaceAgain); i++)
        {
            isPlaced = TryPlaceInAnyShape(floor, rooms);
        }

        while (!isPlaced && stairs.DropOne(floor, PlaceAgain))
        {
            isPlaced = TryPlaceInAnyShape(floor, rooms);
        }

        return isPlaced;

        bool PlaceAgain(int other) => TryPlaceInAnyShape(other, map.Drafts[other].Rooms);
    }

    /// <summary>Adds a room to a floor that is already placed.</summary>
    private bool TryMove(PlannedRoom room)
    {
        int? highest = rules.GetRoom(room.Purpose).MaxPerFloor;
        int from = room.Floor;

        // The spec does not say which floor is tried first. The one with the fewest rooms is.
        foreach (int floor in map.Rooms.GetAllowedFloors(room)
            .Where(floor => floor != from && !(map.Drafts[floor].Rooms.Count(other => other.Purpose == room.Purpose) >= highest))
            .OrderBy(floor => map.Drafts[floor].Rooms.Count).ThenBy(map.Floors.IndexOf))
        {
            room.Floor = floor;
            shapes.Choose(room);

            if (TryPlaceInAnyShape(floor, [.. map.Drafts[floor].Rooms, room]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds a room to the floor it was meant for, with many more ways to cut it.</summary>
    private bool TryLastChance(PlannedRoom room, int floor)
    {
        room.Floor = floor;
        return TryPlaceInAnyShape(floor, [.. map.Drafts.GetValueOrDefault(floor)?.Rooms ?? [], room], isLastChance: true);
    }

    /// <summary>Places rooms with the shapes that were chosen, or all as rectangles if they do not fit.</summary>
    /// <param name="isLastChance">Whether the map cannot be planned if this does not work.</param>
    private bool TryPlaceInAnyShape(int floor, List<PlannedRoom> rooms, bool isLastChance = false)
    {
        if (TryPlace(floor, rooms, isLastChance))
        {
            return true;
        }

        List<RoomShape> before = rooms.Select(room => room.Shape).ToList();
        rooms.ForEach(room => room.Shape = RoomShape.Rectangle);

        if (TryPlace(floor, rooms, isLastChance))
        {
            return true;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            rooms[i].Shape = before[i];
        }

        return false;
    }

    /// <summary>Tries several ways to cut a floor that all rooms fit in, and keeps the best one.</summary>
    private bool TryPlace(int floor, List<PlannedRoom> rooms, bool isLastChance = false) => floor == map.LargestFloor
        ? TryPlaceLargest(rooms, isLastChance)
        : TryPlaceInside(floor, rooms, isLastChance);

    private bool TryPlaceLargest(List<PlannedRoom> rooms, bool isLastChance)
    {
        if (PickBest(maker.CutLargest(rooms, isLastChance), map.LargestFloor) is not { } draft)
        {
            return false;
        }

        map.Drafts[map.LargestFloor] = draft;
        return true;
    }

    private bool TryPlaceInside(int floor, List<PlannedRoom> rooms, bool isLastChance)
    {
        FloorDraft largest = map.Largest;
        FloorOutline outline = largest.GetOutline(map.StartSize);

        // All floors share one space, so each one can be over its neighbor. A floor that is placed again gives up the
        // space it had.
        Dictionary<int, Size> others = new(largest.OtherFloors);
        others.Remove(floor);

        // The stairs of the largest floor are in a corner of one of them.
        bool isFixed = map.GetStairs(map.LargestFloor).Count > 0;

        foreach (Rectangle space in outline.GetFloorSpacesBySize()
            .Where(space => !isFixed || space == outline.FloorSpaces[largest.SpaceIndex])
            .Where(space => others.Values.All(other => FloorDraft.Fits(other, space))))
        {
            int spaceIndex = outline.FloorSpaces.IndexOf(space);
            Size size = map.GetSpace(floor, space.Size, other => map.Drafts[other].GetNeededSize());

            if (PickBest(maker.CutOther(floor, rooms, size, spaceIndex, isLastChance), floor, spaceIndex) is not { } draft)
            {
                continue;
            }

            map.Drafts[floor] = draft;
            others[floor] = draft.GetNeededSize();
            (largest.OtherFloors, largest.SpaceIndex) = (others, spaceIndex);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The cut that leaves the least space over the ranges of the rooms, which can need that if they share walls. What sticks
    /// out over the edge of the floor below counts as much.
    /// </summary>
    /// <param name="spaceIndex">
    /// Which space inside the largest floor this one goes in, which can make that one larger. Not used by the largest floor.
    /// </param>
    /// <returns>Null if there are no cuts that work.</returns>
    // The spec lets these rooms be larger than their ranges, but does not say which cut to use then.
    private FloorDraft? PickBest(IEnumerable<FloorDraft> drafts, int floor, int spaceIndex = 0)
    {
        int lowestPossible = floor == map.LargestFloor ? 0 : map.GetExcess(map.Largest, map.LargestFloor);
        FloorDraft? best = null;
        int lowest = int.MaxValue;
        bool canReachBest = false;

        foreach (FloorDraft draft in drafts)
        {
            int excess = GetTotalExcess(draft, floor, spaceIndex);

            // Checking whether the rooms can be reached takes long, so it is only done for a cut that can still win.
            if (canReachBest && excess >= lowest)
            {
                continue;
            }

            bool canReach = CanReachRooms(draft, floor, spaceIndex);

            // A cut where a room cannot be reached is worse than any other.
            if (canReach == canReachBest ? excess < lowest : canReach)
            {
                (best, lowest, canReachBest) = (draft, excess, canReach);
            }

            // It cannot get better than this.
            if (canReachBest && lowest <= lowestPossible)
            {
                break;
            }
        }

        // Where rooms share walls, more space does not help to reach them.
        return canReachBest || !map.GetGenerator(floor).SharesWalls ? best : null;
    }

    /// <summary>
    /// The space over the ranges of the rooms, also on the largest floor once this one is inside it, and what sticks out over the
    /// edge of the floor below.
    /// </summary>
    private int GetTotalExcess(FloorDraft draft, int floor, int spaceIndex)
    {
        int excess = map.GetExcess(draft, floor);
        return floor == map.LargestFloor
            ? excess
            : excess + map.GetSpaceOutside(draft, floor)
                + map.GetExcess(map.Largest, map.LargestFloor, SpaceNeed.ForFloor(spaceIndex, draft.GetNeededSize()));
    }

    /// <summary>Whether all rooms can be reached at the smallest size, also on the largest floor with this one inside it.</summary>
    private bool CanReachRooms(FloorDraft draft, int floor, int spaceIndex)
    {
        if (floor == map.LargestFloor)
        {
            return map.LayOut(draft, floor, map.GetSmallestSize(draft, floor)) is not null;
        }

        Size needed = draft.GetNeededSize();
        Size smallest = map.GetSmallestSize(map.Largest, map.LargestFloor, SpaceNeed.ForFloor(spaceIndex, needed));
        return map.LayOut(map.Largest, map.LargestFloor, smallest) is not null && map.LayOut(draft, floor, needed) is not null;
    }
}
