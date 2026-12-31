using System.Drawing;

namespace DungeonGenerator;

/// <summary>One floor of a finished map.</summary>
/// <param name="Layers">
/// The item ID on each square, for each layer. All eight layers are always there, also when they are empty. A square has at
/// most one item in a layer, so a door replaces the wall on its square. Stairs and windows have their own layers, with the
/// wall or floor below them.
/// </param>
/// <param name="Rooms">The rooms and hallways. Secret rooms are listed too, paddings and corridors are not.</param>
public sealed record GeneratedFloor(
    IReadOnlyDictionary<ObjectLayer, IReadOnlyDictionary<Point, string>> Layers, IReadOnlyList<GeneratedRoom> Rooms);
