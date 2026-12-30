using System.Drawing;

namespace DungeonGenerator;

/// <summary>One room or hallway of a finished map.</summary>
/// <param name="Name">Unique on the whole map, such as "Bedroom2" or "Hallway1".</param>
/// <param name="Squares">Every square of it, wall squares too. No square is in two of them.</param>
public sealed record GeneratedRoom(string Name, HashSet<Point> Squares);
