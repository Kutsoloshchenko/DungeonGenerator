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
}
