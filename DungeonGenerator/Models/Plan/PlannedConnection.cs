using System.Drawing;

namespace DungeonGenerator;

/// <summary>A door of any kind, seen from one side.</summary>
internal sealed class PlannedConnection
{
    /// <summary>Door ID, such as "door" or "secret_door".</summary>
    public string Door { get; set; } = "";

    /// <summary>The wall squares the door takes up on this side. The other side lists its own, right beside them.</summary>
    // The spec's table has one position, but a double_door is 1x2 and a gate is 1x4.
    public List<Point> Squares { get; set; } = [];

    public ConnectionTarget LeadsTo { get; set; }

    /// <summary>The room on the other side. Null if the door leads to a corridor, a hallway or outside.</summary>
    // Not in the spec's table, but the manifest has to name the rooms a door connects.
    public int? RoomId { get; set; }
}
