using System.Drawing;

namespace DungeonGenerator;

/// <summary>A room, a hallway or a corridor, as something that routes lead through.</summary>
/// <param name="Room">Null for a hallway or a corridor.</param>
/// <param name="IsOpen">Whether a route can lead through it.</param>
/// <param name="Floor">The squares inside its walls.</param>
internal record Area(PlannedRoom? Room, bool IsOpen, HashSet<Point> Floor)
{
    public bool IsSecret => Room is { IsSecret: true };

    /// <summary>
    /// Whether a route can lead from here into a neighbor. Behind a dead end, that can only be a secret room, because a
    /// secret door does not count as the door of a dead end.
    /// </summary>
    public bool LeadsTo(Area neighbor) => IsOpen || (!IsSecret && neighbor.IsSecret);
}
