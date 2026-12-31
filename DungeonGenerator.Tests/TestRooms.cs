using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>Makes up rooms for the tests.</summary>
internal static class TestRooms
{
    /// <param name="bounds">Every square of the room, walls included.</param>
    public static PlannedRoom MakeRoom(Rectangle bounds)
    {
        HashSet<Point> squares = SquareGeometry.GetSquares([bounds]);
        HashSet<Point> walls = SquareGeometry.GetWallSquares(squares);
        return new()
        {
            Id = 1, Name = "Den1", Purpose = "Den", Bounds = bounds, Squares = squares, WallSquares = walls,
            FloorSquares = [.. squares.Except(walls)]
        };
    }

    /// <summary>The IDs that an entry can be.</summary>
    public static List<string> GetItems(ObjectEntry entry) => entry.Choices.Select(choice => choice.Item).ToList();

    /// <summary>The furniture of a room or hallway, and then what hangs on its walls.</summary>
    public static List<PlannedObject> GetFurniture(Dictionary<ObjectLayer, List<PlannedObject>> objects) =>
        [.. objects[ObjectLayer.Furniture], .. objects[ObjectLayer.WallItems]];
}
