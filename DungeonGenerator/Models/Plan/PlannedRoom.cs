using System.Drawing;

namespace DungeonGenerator;

internal sealed class PlannedRoom
{
    /// <summary>Unique on the whole map, not only on its floor.</summary>
    public int Id { get; set; }

    /// <summary>Unique on the whole map, such as "Bedroom2". Set once the plan is finished.</summary>
    public string Name { get; set; } = "";

    public string Purpose { get; set; } = "";

    public int Floor { get; set; }

    public bool IsSecret { get; set; }

    /// <summary>Whether this is a sealed decoy. It is planned like a secret room, and then listed as a padding.</summary>
    public bool IsPadding { get; set; }

    /// <summary>Position and size, with its wall squares.</summary>
    public Rectangle Bounds { get; set; }

    /// <summary>The shape it should get. Once it has its place, the shape it has there.</summary>
    public RoomShape Shape { get; set; }

    /// <summary>Every square of the room, wall squares too. In the layout, neighbors share the squares of a wall.</summary>
    // Not in the spec's table. Position, size and shape do not say which corner an LShape is missing.
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>The squares that are not at a wall. Set together with <see cref="Squares"/>, and not changed after that.</summary>
    public HashSet<Point> FloorSquares { get; set; } = [];

    /// <summary>All other squares, with corners, doors and windows. Things can stand on them, except on doors.</summary>
    public HashSet<Point> WallSquares { get; set; } = [];

    /// <summary>One per door. What is on the other side lists it too.</summary>
    public List<PlannedConnection> Connections { get; set; } = [];

    /// <summary>Wall squares with empty space around the floor beside them, without doors. Empty means the room has no outside wall.</summary>
    public List<Point> OutsideWalls { get; set; } = [];

    public List<PlannedWindow> Windows { get; set; } = [];

    // The items below should be in dictionary separated by layers?

    /// <summary>The furniture, in the order it was placed.</summary>
    public List<PlannedObject> Objects { get; set; } = [];

    /// <summary>The lights, in the order they were placed. Furniture that gives light is not one of them.</summary>
    public List<PlannedObject> Lights { get; set; } = [];

    public List<PlannedObject> Clutter { get; set; } = [];
}
