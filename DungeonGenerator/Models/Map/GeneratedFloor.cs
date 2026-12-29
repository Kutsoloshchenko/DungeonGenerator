using System.Drawing;

namespace DungeonGenerator;

/// <summary>One floor of a finished map.</summary>
/// <param name="Layers">
/// The item ID on each square, for each layer. All four layers are always there, also when they are empty. A square has at
/// most one item in a layer, so a door replaces the wall it is in.
/// </param>
/// <param name="Rooms">Secret rooms are listed too. Hallways and paddings are not.</param>
public sealed record GeneratedFloor(
    IReadOnlyDictionary<ObjectLayer, IReadOnlyDictionary<Point, string>> Layers, IReadOnlyList<GeneratedRoom> Rooms);
