using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Places every floor with its rooms at their smallest, before any floor shrinks. Planning step 10.
/// </summary>
internal sealed class SmallestPlacer(
    GenerationSettings settings, TypeRules rules, RoomChooser chooser, MapDraft map, DraftMaker maker, List<string> warnings)
{
    // Higher than the excess of any floor.
    private const int NotReachable = 1_000_000;

    /// <summary>
    /// Places all floors. If one does not fit, all stairs become ladders. Rooms that still do not fit are tried on every
    /// other floor.
    /// </summary>
    public void Place()
    {
        if (TryPlaceAll())
        {
            return;
        }

        if (map.Stack.HasStairs)
        {
            map.Stack.UseLadders();

            if (TryPlaceAll())
            {
                return;
            }
        }

        map.Drafts.Clear();
        List<PlannedRoom> leftOver = map.Floors.SelectMany(PlaceFloor).ToList();

        foreach (PlannedRoom room in leftOver.OrderBy(chooser.Rooms.IndexOf))
        {
            if (TryMove(room))
            {
                continue;
            }

            if (!room.IsPadding)
            {
                throw new ArgumentException($"{room.Purpose} does not fit on any floor, even at its smallest size.");
            }

            chooser.Rooms.Remove(room);
            warnings.Add("A secret padding did not fit on any floor and was left out.");
        }
    }

    private bool TryPlaceAll()
    {
        map.Drafts.Clear();
        return map.Floors.TrueForAll(floor => TryPlace(floor, map.GetRooms(floor)));
    }

    /// <summary>Places a floor with all rooms if they fit, and otherwise with as many as possible.</summary>
    /// <returns>The rooms that are left over.</returns>
    private List<PlannedRoom> PlaceFloor(int floor)
    {
        List<PlannedRoom> rooms = map.GetRooms(floor);

        if (TryPlaceInAnyShape(floor, rooms))
        {
            return [];
        }

        // The rooms the floor shape cannot do without go first, and one of them is open.
        rooms.ForEach(MakeRectangle);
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
                $"The rooms {settings.Type} needs on floor {floor} do not fit, even at their smallest size.");
    }

    /// <summary>Adds a room to a floor that is already placed.</summary>
    private bool TryMove(PlannedRoom room)
    {
        int? highest = rules.GetRoom(room.Purpose).MaxPerFloor;
        int from = room.Floor;

        // The spec does not say which floor is tried first. The one with the fewest rooms is.
        foreach (int floor in chooser.GetAllowedFloors(room)
            .Where(floor => floor != from && !(map.Drafts[floor].Rooms.Count(other => other.Purpose == room.Purpose) >= highest))
            .OrderBy(floor => map.Drafts[floor].Rooms.Count).ThenBy(map.Floors.IndexOf))
        {
            chooser.Move(room, floor);

            if (TryPlaceInAnyShape(floor, [.. map.Drafts[floor].Rooms, room]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Places rooms with the shapes that were chosen, or all as rectangles if they do not fit.</summary>
    private bool TryPlaceInAnyShape(int floor, List<PlannedRoom> rooms)
    {
        if (TryPlace(floor, rooms))
        {
            return true;
        }

        List<RoomShape> shapes = rooms.Select(room => room.Shape).ToList();
        rooms.ForEach(MakeRectangle);

        if (TryPlace(floor, rooms))
        {
            return true;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            (rooms[i].Shape, rooms[i].Shapes) = (shapes[i], [shapes[i]]);
        }

        return false;
    }

    private static void MakeRectangle(PlannedRoom room) =>
        (room.Shape, room.Shapes) = (RoomShape.Rectangle, [RoomShape.Rectangle]);

    /// <summary>Tries several ways to cut a floor that all rooms fit in, and keeps the best one.</summary>
    private bool TryPlace(int floor, List<PlannedRoom> rooms) =>
        floor == map.LargestFloor ? TryPlaceLargest(rooms) : TryPlaceInside(floor, rooms);

    private bool TryPlaceLargest(List<PlannedRoom> rooms)
    {
        if (PickBest(maker.CutLargest(rooms), map.LargestFloor, null) is not { } draft)
        {
            return false;
        }

        map.Drafts[map.LargestFloor] = draft;
        return true;
    }

    private bool TryPlaceInside(int floor, List<PlannedRoom> rooms)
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

            if (PickBest(maker.CutOther(floor, rooms, space.Size, spaceIndex), floor, spaceIndex) is not { } draft)
            {
                continue;
            }

            map.Drafts[floor] = draft;
            others[floor] = draft.GetNeededSize();
            (largest.OtherFloors, largest.SpaceIndex) = (others, spaceIndex);

            // The space for this floor can stretch the secret rooms on the largest one.
            List<Size> sizes = largest.GetSizes();
            maker.StretchSecretRooms(largest, map.LargestFloor, map.StartSize);

            if (!map.CanStack(largest, map.LargestFloor, map.StartSize, spaceIndex))
            {
                largest.Restore(sizes);
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// The cut that makes rooms the least larger than their ranges. Rooms that share walls can need that.
    /// </summary>
    /// <param name="spaceIndex">
    /// Which space inside the largest floor this one goes in, which can make that one larger. Null for the largest floor.
    /// </param>
    /// <returns>Null if the floors do not work together with any of the cuts.</returns>
    // The spec only says that these rooms can be a little larger.
    private FloorDraft? PickBest(IEnumerable<FloorDraft> drafts, int floor, int? spaceIndex)
    {
        int lowestPossible = spaceIndex is null ? 0 : map.GetExcess(map.Largest, map.LargestFloor);
        FloorDraft? best = null;
        int lowest = int.MaxValue;

        foreach (FloorDraft draft in drafts.Where(draft => CanStack(draft, map.StartSize)))
        {
            FloorDraft largest = spaceIndex is null ? draft : map.Largest;
            SpaceNeed[] needs = spaceIndex is null ? [] : [SpaceNeed.ForFloor(spaceIndex.Value, draft.GetNeededSize())];
            int excess = map.GetExcess(draft, floor)
                + (spaceIndex is null ? 0 : map.GetExcess(largest, map.LargestFloor, needs));

            // A size where a room cannot be reached, or the stairs do not line up, is worse than any other.
            Size smallest = map.GetSmallestSize(largest, map.LargestFloor, needs);
            excess += excess < lowest && !CanStack(draft, smallest) ? NotReachable : 0;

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

        return best;

        bool CanStack(FloorDraft draft, Size size) => map.CanStack(draft, floor, size, spaceIndex ?? draft.SpaceIndex);
    }
}
