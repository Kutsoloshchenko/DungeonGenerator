using System.Drawing;

namespace DungeonGenerator;

internal sealed class PlannedRoom : PlannedSpace
{
    /// <summary>Unique on the whole map, not only on its floor.</summary>
    public int Id { get; set; }

    public string Purpose { get; set; } = "";

    public bool IsSecret { get; set; }

    /// <summary>Whether this is a sealed decoy. It is planned like a secret room, and then listed as a padding.</summary>
    public bool IsPadding { get; set; }

    /// <summary>Position and size, with its wall squares.</summary>
    public Rectangle Bounds { get; set; }

    /// <summary>The shape it should get. Once it has its place, the shape it has there.</summary>
    public RoomShape Shape { get; set; }

    /// <summary>
    /// The squares that are not at a wall. Set together with <see cref="PlannedSpace.Squares"/>, and not changed after that.
    /// </summary>
    public HashSet<Point> FloorSquares { get; set; } = [];
}
