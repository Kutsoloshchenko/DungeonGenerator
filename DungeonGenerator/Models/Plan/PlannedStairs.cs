using System.Drawing;

namespace DungeonGenerator;

/// <summary>One end of a staircase or ladder. The other end is on <see cref="LeadsToFloor"/>, on the same squares.</summary>
internal sealed class PlannedStairs
{
    /// <summary>Item ID, such as "stairs_up" or "secret_ladder_down".</summary>
    // Not in the spec's table, which does not tell stairs, ladders and secret ladders apart.
    public string Item { get; set; } = "";

    public int Floor { get; set; }

    public int LeadsToFloor { get; set; }

    /// <summary>Two squares for stairs, one for a ladder.</summary>
    public List<Point> Squares { get; set; } = [];
}
