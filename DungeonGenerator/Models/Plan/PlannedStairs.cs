using System.Drawing;

namespace DungeonGenerator;

/// <summary>One end of a staircase or ladder. The other end is on <see cref="LeadsToFloor"/>, on the same squares.</summary>
internal sealed class PlannedStairs
{
    /// <summary>What it is, such as "stairs_up" or "secret_ladder_down". The item IDs of stairs also name the part.</summary>
    // Not in the spec's table, which does not tell stairs, ladders and secret ladders apart.
    public string Item { get; set; } = "";

    public int Floor { get; set; }

    public int LeadsToFloor { get; set; }

    /// <summary>All squares of the stairs, or the one of a ladder.</summary>
    public List<Point> Squares { get; set; } = [];

    /// <summary>The first step of the stairs on this floor. Empty for a ladder.</summary>
    public List<Point> Entrance { get; set; } = [];

    /// <summary>The squares in front of the entrance, which stay open. Empty for a ladder.</summary>
    public List<Point> InFront { get; set; } = [];
}
