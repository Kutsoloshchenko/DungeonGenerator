using System.Drawing;

namespace DungeonGenerator;

/// <summary>A room, a hallway or a corridor, as something that routes lead through.</summary>
/// <param name="Room">Null for a hallway or a corridor.</param>
/// <param name="IsOpen">Whether a route can lead through it.</param>
/// <param name="Floor">The squares inside its walls. Once it has its own walls, every square.</param>
internal record Area(PlannedRoom? Room, bool IsOpen, HashSet<Point> Floor)
{
    public bool IsSecret => Room is { IsSecret: true };

    /// <summary>
    /// Whether a route can lead from here into a neighbor. Behind a dead end, that can only be a secret room, because a
    /// secret door does not count as the door of a dead end.
    /// </summary>
    public bool LeadsTo(Area neighbor) => IsOpen || (!IsSecret && neighbor.IsSecret);

    /// <summary>
    /// Where stairs and ladders can be on a floor: open rooms, the hallway and corridors, or any room if there are none.
    /// </summary>
    /// <param name="inAnyRoom">Whether dead ends count too.</param>
    public static List<T> FindForStairs<T>(List<T> areas, bool inAnyRoom) where T : Area
    {
        // Secret rooms never have stairs, unless there is nothing else on the floor.
        List<T> normal = areas.Where(area => !area.IsSecret).ToList();
        normal = normal.Count > 0 ? normal : areas;

        List<T> open = normal.Where(area => inAnyRoom || area.IsOpen).ToList();
        return open.Count > 0 ? open : normal;
    }
}
