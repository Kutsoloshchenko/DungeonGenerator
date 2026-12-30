using System.Drawing;

namespace DungeonGenerator;

/// <summary>One room of a finished map.</summary>
/// <param name="Name">Unique on the whole map, such as "Bedroom2".</param>
/// <param name="Squares">Every square of the room, walls included. No square is in two rooms.</param>
public sealed record GeneratedRoom(string Name, HashSet<Point> Squares);
