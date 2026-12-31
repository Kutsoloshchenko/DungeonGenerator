using System.Drawing;

namespace DungeonGenerator;

/// <summary>What rooms, hallways and corridors have in common.</summary>
internal abstract class PlannedSpace
{
    /// <summary>Unique on the whole map, such as "Bedroom2" or "Hallway1". Set once the plan is finished. Not used by corridors.</summary>
    public string Name { get; set; } = "";

    public int Floor { get; set; }

    /// <summary>
    /// Every square, wall squares too. In the layout, neighboring rooms share the squares of a wall, and a passage is only the
    /// floor inside its walls.
    /// </summary>
    // Not in the spec's table for rooms. Position, size and shape do not say which corner an LShape is missing.
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>
    /// The squares at a wall, with corners, doors and windows. Things can stand on them, except on doors. A passage has them
    /// once it has its final place, and there is no wall where two corridors meet.
    /// </summary>
    public HashSet<Point> WallSquares { get; set; } = [];

    /// <summary>One per door. What is on the other side lists it too.</summary>
    // Not in the spec's table for passages, but the way into the map can be in a hallway, and then no room lists it.
    public List<PlannedConnection> Connections { get; set; } = [];

    /// <summary>
    /// Wall squares with empty space around the floor beside them, without doors. Empty means there is no outside wall. Not used
    /// by corridors.
    /// </summary>
    public List<Point> OutsideWalls { get; set; } = [];

    /// <summary>Not part of the objects, because they are not furniture. Not used by corridors.</summary>
    public List<PlannedObject> Windows { get; set; } = [];

    /// <summary>
    /// The furniture, rugs, lights, clutter and secrets, by layer. Each list is in the order it was placed. Furniture that
    /// gives light is not one of the lights. Not used by corridors.
    /// </summary>
    public Dictionary<ObjectLayer, List<PlannedObject>> Objects { get; set; } = [];
}
