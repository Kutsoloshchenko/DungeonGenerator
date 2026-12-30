using System.Drawing;

namespace DungeonGenerator;

/// <summary>One floor of a finished map.</summary>
/// <param name="Layers">
/// The item ID on each square, for each layer. All five layers are always there, also when they are empty. A square has at
/// most one item in a layer, so a door replaces the wall on its square. A window has its own layer, with the wall below it.
/// </param>
/// <param name="Rooms">The rooms and hallways. Secret rooms are listed too, paddings and corridors are not.</param>
public sealed record GeneratedFloor(
    IReadOnlyDictionary<ObjectLayer, IReadOnlyDictionary<Point, string>> Layers, IReadOnlyList<GeneratedRoom> Rooms);
