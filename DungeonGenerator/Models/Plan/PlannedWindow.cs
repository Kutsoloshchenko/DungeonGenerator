using System.Drawing;

namespace DungeonGenerator;

internal sealed class PlannedWindow
{
    /// <summary>Item ID, such as "window" or "battlement".</summary>
    public string Item { get; set; } = "";

    /// <summary>The wall squares it takes up, 1 to 4 in a line.</summary>
    public List<Point> Squares { get; set; } = [];
}
