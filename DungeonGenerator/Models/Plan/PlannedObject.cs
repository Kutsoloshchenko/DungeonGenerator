using System.Drawing;

namespace DungeonGenerator;

/// <summary>A piece of furniture or a light in a room or hallway.</summary>
internal sealed class PlannedObject
{
    /// <summary>Item ID, as in Objects.json.</summary>
    public string Item { get; set; } = "";

    /// <summary>The floor squares it takes up, or is above.</summary>
    public List<Point> Squares { get; set; } = [];
}
