using System.Drawing;

namespace DungeonGenerator;

/// <summary>Checks whether the rooms, doors and stairs of a floor can work the way it is laid out.</summary>
internal static class FloorChecks
{
    /// <summary>
    /// Whether every room can be reached without crossing a dead end. Two rooms are neighbors if a door fits in their
    /// shared wall, with floor on both sides of it. Not for floors with corridors.
    /// </summary>
    /// <param name="blocked">Squares that no door can lead to once the walls are split.</param>
    public static bool CanReachAllRooms(FloorLayout layout, TypeRules rules, HashSet<Point>? blocked = null)
    {
        List<Area> areas = layout.GetAreas(rules);
        HashSet<(int, int)> neighbors = layout.GetDoorPlaces(rules)
            .Where(place => blocked is null || !(blocked.Contains(place.Near) || blocked.Contains(place.Far)))
            .Select(place => (place.First, place.Second))
            .ToHashSet();

        // A dead end can be where the route starts if there is nothing else, such as on a floor with one room.
        int start = areas.FindIndex(area => area.IsOpen);
        start = start >= 0 ? start : Math.Max(0, areas.FindIndex(area => area.Room is { IsSecret: false }));
        HashSet<int> reached = [start];
        Queue<int> next = new([start]);

        while (next.TryDequeue(out int current))
        {
            for (int other = 0; other < areas.Count; other++)
            {
                if ((current == start || areas[current].LeadsTo(areas[other]))
                    && (neighbors.Contains((current, other)) || neighbors.Contains((other, current))) && reached.Add(other))
                {
                    next.Enqueue(other);
                }
            }
        }

        return reached.Count == areas.Count;
    }

    /// <summary>
    /// Whether a room that can have the way into the map has an outside wall with a place for a door. Without any room
    /// that is meant for it, any one that is not secret can.
    /// </summary>
    /// <param name="blocked">Squares that the door cannot lead to once the walls are split.</param>
    public static bool HasPlaceForEntrance(FloorLayout layout, TypeRules rules, HashSet<Point>? blocked = null)
    {
        bool hasEntrance = layout.Rooms.Keys.Any(room => rules.GetRoom(room.Purpose).HasEntrance);

        return layout.Rooms
            .Where(pair => hasEntrance ? rules.GetRoom(pair.Key.Purpose).HasEntrance : !pair.Key.IsSecret)
            .Any(pair => SquareGeometry.GetPlacesForDoors(pair.Value.Floor, layout.Outside.Contains)
                .Any(place => !(blocked?.Contains(WallSplitter.GetDoorSquare(place.Near, place.Step)) ?? false)));
    }

    /// <summary>
    /// Whether these stairs and ladders can be on the floor together. No door leads onto them, nobody has to cross them
    /// to get anywhere, and the squares in front of the stairs are free. Stairs can be on wall squares, so this looks at the
    /// rooms the way they are once the walls are split.
    /// </summary>
    /// <param name="needsEntrance">Whether the way into the map is on this floor.</param>
    public static bool CanHold(FloorLayout layout, TypeRules rules, List<PlannedStairs> links, bool needsEntrance)
    {
        HashSet<Point> blocked = [.. links.SelectMany(link => link.Squares)];

        foreach (HashSet<Point> squares in layout.GetAreas(rules)
            .Select(area => WallSplitter.SplitFloor(area.Floor)).Where(squares => squares.Overlaps(blocked)))
        {
            HashSet<Point> free = [.. squares.Except(blocked)];

            if (SquareGeometry.GetPieces(free).Count != 1
                || links.Exists(link => squares.Contains(link.Squares[0]) && !(link.InFront.TrueForAll(free.Contains)
                    && SquareGeometry.GetBeside(link.Squares, free).Any())))
            {
                return false;
            }
        }

        return CanReachAllRooms(layout, rules, blocked)
            && (!needsEntrance || HasPlaceForEntrance(layout, rules, blocked));
    }
}
