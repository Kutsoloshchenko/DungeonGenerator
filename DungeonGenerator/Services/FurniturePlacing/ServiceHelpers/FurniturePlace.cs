using System.Drawing;

namespace DungeonGenerator;

/// <summary>A place where an object could stand.</summary>
/// <param name="Item">The ID of the object.</param>
/// <param name="Front">The squares that have to stay open in front of it. Empty if it has no open front.</param>
internal sealed record FurniturePlace(string Item, List<Point> Squares, List<Point> Front);
