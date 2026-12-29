namespace DungeonGenerator;

/// <summary>
/// A finished map. All floors share one coordinate system: 0,0 is the top left square of the map.
/// </summary>
/// <param name="Width">Squares from left to right.</param>
/// <param name="Height">Squares from top to bottom.</param>
/// <param name="Floors">Every floor by its number, hidden floors included. Floor 0 is the ground floor.</param>
public sealed record GeneratedMap(int Width, int Height, IReadOnlyDictionary<int, GeneratedFloor> Floors);
