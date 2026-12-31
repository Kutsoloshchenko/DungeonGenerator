using System.Drawing;

namespace DungeonGenerator;

/// <summary>A window, a piece of furniture, a rug, a light, clutter or a secret in a room or hallway.</summary>
internal sealed class PlannedObject
{
    /// <summary>Item ID, as in Objects.json.</summary>
    public string Item { get; set; } = "";

    /// <summary>The squares it takes up, or is above. A window has 1 to 4 wall squares in a line.</summary>
    public List<Point> Squares { get; set; } = [];
}
