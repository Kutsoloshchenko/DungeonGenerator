using System.Drawing;

namespace DungeonGenerator;

/// <summary>A place for a door between two areas of a floor.</summary>
/// <param name="First">The index of one area.</param>
/// <param name="Second">The index of the other one.</param>
/// <param name="Near">The square it has in the first area once the walls are split.</param>
/// <param name="Far">The same in the second area.</param>
internal readonly record struct DoorPlace(int First, int Second, Point Near, Point Far);
