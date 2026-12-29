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

    /// <summary>Position and size, walls included.</summary>
    public Rectangle Bounds { get; set; }

    /// <summary>The shape it should get. Once it has its place, the shape it has there.</summary>
    public RoomShape Shape { get; set; }

    /// <summary>Every square of the room, walls included. Neighbors that share a wall both list its squares.</summary>
    // Not in the spec's table. Position, size and shape do not say which corner an LShape is missing.
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>The squares inside the walls. Set together with <see cref="Squares"/>, and not changed after that.</summary>
    public HashSet<Point> FloorSquares { get; set; } = [];

    /// <summary>All other squares: the walls with their corners, doors and windows.</summary>
    public HashSet<Point> WallSquares { get; set; } = [];

    /// <summary>One per door. What is on the other side lists it too.</summary>
    public List<PlannedConnection> Connections { get; set; } = [];

    /// <summary>Wall squares that face the outside, without doors. Empty means the room has no outside wall.</summary>
    public List<Point> OutsideWalls { get; set; } = [];

    public List<PlannedWindow> Windows { get; set; } = [];

    /// <summary>The furniture, in the order it was placed.</summary>
    public List<PlannedObject> Objects { get; set; } = [];

    /// <summary>The lights, in the order they were placed. Furniture that gives light is not one of them.</summary>
    public List<PlannedObject> Lights { get; set; } = [];
}
