using System.Drawing;

namespace DungeonGenerator;

/// <summary>All solid wall of one floor. The walls of the rooms around it are not part of it.</summary>
internal sealed class PlannedWall
{
    public int Floor { get; set; }

    public HashSet<Point> Squares { get; set; } = [];
}
