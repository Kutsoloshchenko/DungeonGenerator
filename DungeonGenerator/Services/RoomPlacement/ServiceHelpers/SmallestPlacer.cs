using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Places every floor with its rooms at their smallest, before any floor shrinks. Planning step 10.
/// </summary>
internal sealed class SmallestPlacer(
    string? type, TypeRules rules, ShapeChooser shapes, MapDraft map, DraftMaker maker, List<string> warnings)
{
    // Higher than the excess of any floor.
    private const int NotReachable = 1_000_000;

    /// <summary>
    /// Places all floors. Rooms that do not fit are tried on every other floor. Stairs and ladders play no part yet.
    /// </summary>
    public void Place()
    {
        List<PlannedRoom> leftOver = map.Floors.SelectMany(PlaceFloor).ToList();

        foreach (PlannedRoom room in leftOver.OrderBy(map.Rooms.All.IndexOf))
        {
            int floor = room.Floor;

            if (TryMove(room))
            {
                continue;
            }

            if (!room.IsPadding)
            {
                if (TryLastChance(room, floor))
                {
                    continue;
                }

                throw new ArgumentException($"{room.Purpose} does not fit on any floor, even at its smallest size.");
            }

            map.Rooms.All.Remove(room);
            warnings.Add("A secret padding did not fit on any floor and was left out.");
        }
    }

    /// <summary>Places a floor with all rooms if they fit, and otherwise with as many as possible.</summary>
    /// <returns>The rooms that are left over.</returns>
    private List<PlannedRoom> PlaceFloor(int floor)
    {
        List<PlannedRoom> rooms = map.Rooms.GetRooms(floor);

        if (TryPlaceInAnyShape(floor, rooms))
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
            if (TryPlace(floor, [.. kept, room]))
            {
                // A secret room or padding alone does not fill a floor, unless it is hidden.
                kept.Add(room);
                isPlaced |= !room.IsSecret || map.IsHidden(floor);
            }
            else
            {
                leftOver.Add(room);
            }
        }

        return isPlaced
            ? leftOver
            : throw new ArgumentException(
                $"The rooms {type} needs on floor {floor} do not fit, even at their smallest size.");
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
        return TryPlaceInAnyShape(floor, [.. map.Drafts[floor].Rooms, room], isLastChance: true);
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
        if (PickBest(maker.CutLargest(rooms, isLastChance), map.LargestFloor, null) is not { } draft)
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

        foreach (Rectangle space in outline.GetFloorSpacesBySize()
            .Where(space => others.Values.All(other => FloorDraft.Fits(other, space))))
        {
            int spaceIndex = outline.FloorSpaces.IndexOf(space);

            if (PickBest(maker.CutOther(floor, rooms, space.Size, spaceIndex, isLastChance), floor, spaceIndex) is not { } draft)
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
    /// The cut that leaves the least space over the ranges of the rooms. Rooms that share walls can need that.
    /// </summary>
    /// <param name="spaceIndex">
    /// Which space inside the largest floor this one goes in, which can make that one larger. Null for the largest floor.
    /// </param>
    /// <returns>Null if there are no cuts that work.</returns>
    // The spec lets these rooms be larger than their ranges, but does not say which cut to use then.
    private FloorDraft? PickBest(IEnumerable<FloorDraft> drafts, int floor, int? spaceIndex)
    {
        int lowestPossible = spaceIndex is null ? 0 : map.GetExcess(map.Largest, map.LargestFloor);
        FloorDraft? best = null;
        int lowest = int.MaxValue;

        foreach (FloorDraft draft in drafts)
        {
            FloorDraft largest = spaceIndex is null ? draft : map.Largest;
            SpaceNeed[] needs = spaceIndex is null ? [] : [SpaceNeed.ForFloor(spaceIndex.Value, draft.GetNeededSize())];
            int excess = map.GetExcess(draft, floor)
                + (spaceIndex is null ? 0 : map.GetExcess(largest, map.LargestFloor, needs));

            // A size where a room cannot be reached is worse than any other.
            Size smallest = map.GetSmallestSize(largest, map.LargestFloor, needs);
            excess += excess < lowest && !(CanReach(largest, map.LargestFloor, smallest)
                && (spaceIndex is null || CanReach(draft, floor, draft.GetNeededSize()))) ? NotReachable : 0;

            if (best is null || excess < lowest)
            {
                (best, lowest) = (draft, excess);
            }

            // It cannot get better than this.
            if (lowest <= lowestPossible)
            {
                break;
            }
        }

        // Where rooms share walls, more space does not help to reach them.
        return lowest >= NotReachable && map.GetGenerator(floor).SharesWalls ? null : best;

        bool CanReach(FloorDraft draft, int on, Size size) => map.LayOut(draft, on, size) is not null;
    }
}
