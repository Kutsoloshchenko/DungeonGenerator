using System.Drawing;

namespace DungeonGenerator;

/// <summary>One room of a finished map.</summary>
/// <param name="Name">Unique on the whole map, such as "Bedroom2".</param>
/// <param name="Squares">Every square of the room, walls included. Neighbors that share a wall both list its squares.</param>
public sealed record GeneratedRoom(string Name, IReadOnlySet<Point> Squares);
