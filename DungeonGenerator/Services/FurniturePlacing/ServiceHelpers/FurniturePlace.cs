using System.Drawing;

namespace DungeonGenerator;

/// <summary>A place where an object could stand.</summary>
/// <param name="Front">The squares that have to stay open in front of it. Empty if it has no open front.</param>
internal sealed record FurniturePlace(List<Point> Squares, List<Point> Front);
