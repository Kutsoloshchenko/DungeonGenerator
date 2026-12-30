using System.Drawing;

namespace DungeonGenerator;

/// <summary>A sealed decoy space without a door.</summary>
internal sealed class PlannedPadding
{
    public int Floor { get; set; }

    /// <summary>Position and size, with its wall squares.</summary>
    public Rectangle Bounds { get; set; }
}
