using System.Drawing;

namespace DungeonGenerator;

/// <summary>A corridor or a hallway.</summary>
internal sealed class PlannedCorridor
{
    /// <summary>Unique on the whole map, such as "Hallway1". Set once the plan is finished. Not used by corridors.</summary>
    public string Name { get; set; } = "";

    public int Floor { get; set; }

    /// <summary>Every square, wall squares too. In the layout, where walls are shared, it is only the floor inside them.</summary>
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>
    /// The squares at a wall, with corners, doors and windows. Set once the passage has its final place. There is no wall
    /// where two corridors meet.
    /// </summary>
    public HashSet<Point> WallSquares { get; set; } = [];

    /// <summary>Without walls, like in the type file. In the layout, a hallway is 1 narrower and a corridor 1 wider.</summary>
    public int Width { get; set; }

    /// <summary>Whether this is a landing: a small hallway for stairs or a ladder at the edge of a floor.</summary>
    public bool IsLanding { get; init; }

    /// <summary>Whether a corridor runs from left to right. Not used by hallways.</summary>
    // Not in the spec's table. A short, wide corridor does not show which way it can be shortened.
    public bool IsHorizontal { get; set; }

    /// <summary>One per door, listed like the ones of a room.</summary>
    // Not in the spec's table, but the way into the map can be in a hallway, and then no room lists it.
    public List<PlannedConnection> Connections { get; set; } = [];

    /// <summary>Wall squares with empty space around the floor beside them, without doors. Not used by corridors.</summary>
    public List<Point> OutsideWalls { get; set; } = [];

    /// <summary>Not used by corridors.</summary>
    public List<PlannedWindow> Windows { get; set; } = [];

    // Dictionary instead of multiple lists

    /// <summary>The furniture, in the order it was placed. Not used by corridors.</summary>
    public List<PlannedObject> Objects { get; set; } = [];

    /// <summary>The lights, in the order they were placed. Furniture that gives light is not one of them. Not used by corridors.</summary>
    public List<PlannedObject> Lights { get; set; } = [];
    public List<PlannedObject> Clutter { get; set; } = [];
}
