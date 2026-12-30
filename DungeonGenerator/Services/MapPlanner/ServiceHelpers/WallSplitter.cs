using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Gives every room, hallway and corridor its own walls. In the layout, neighbors share one row of squares, as if the wall
/// was drawn through the middle of it. Afterwards they are side by side, and cover the same area without overlapping.
/// </summary>
internal static class WallSplitter
{
    public static void Split(MapPlan plan)
    {
        // Before anything else, because it looks at the walls that are still shared.
        Dictionary<int, HashSet<Point>> outlines = Enumerable.Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor + 1)
            .ToDictionary(floor => floor, floor => Split(GetCovered(plan, floor)));

        foreach (PlannedRoom room in plan.Rooms)
        {
            // Rounded walls can lose more than one row.
            room.Squares = Split(room.Squares);
            room.Bounds = SquareGeometry.GetBounds(room.Squares);
            room.WallSquares = SquareGeometry.GetWallSquares(room.Squares);
            room.FloorSquares = [.. room.Squares.Except(room.WallSquares)];
        }

        foreach (PlannedCorridor hallway in plan.Hallways)
        {
            hallway.Width++;
            hallway.Squares = SplitPassage(hallway);
            hallway.WallSquares = SquareGeometry.GetWallSquares(hallway.Squares);
        }

        plan.Paddings.ForEach(padding => padding.Bounds = Split(padding.Bounds));
        FillSolid(plan, outlines);
        SplitCorridors(plan);
        plan.Width--;
        plan.Height--;
    }

    /// <summary>
    /// A square stays if it and the squares to its right, below and diagonally between are all part of the room. So every
    /// room loses the same two sides, and what it loses is what its neighbor keeps.
    /// </summary>
    public static HashSet<Point> Split(HashSet<Point> squares) => [.. squares.Where(square => GetBlock(square).All(squares.Contains))];

    private static Rectangle Split(Rectangle bounds) => bounds with { Width = bounds.Width - 1, Height = bounds.Height - 1 };

    /// <summary>A passage of the layout is only a floor, so its walls are added first.</summary>
    private static HashSet<Point> SplitPassage(PlannedCorridor passage) =>
        Split([.. passage.Squares.SelectMany(SquareGeometry.GetSquaresAround)]);

    /// <summary>Where two corridors meet, the squares go to the earlier one.</summary>
    private static void SplitCorridors(MapPlan plan)
    {
        HashSet<(int Floor, Point Square)> taken = [];

        foreach (PlannedCorridor corridor in plan.Corridors)
        {
            corridor.Width--;
            corridor.Squares = [.. SplitPassage(corridor).Where(square => taken.Add((corridor.Floor, square)))];
        }
    }

    /// <summary>Everything on a floor of the layout, apart from corridors.</summary>
    private static HashSet<Point> GetCovered(MapPlan plan, int floor) =>
    [
        .. plan.Rooms.Where(room => room.Floor == floor).SelectMany(room => room.Squares),
        .. SquareGeometry.GetSquares(plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList()),
        .. plan.Hallways.Where(hallway => hallway.Floor == floor)
            .SelectMany(hallway => hallway.Squares).SelectMany(SquareGeometry.GetSquaresAround),
        .. plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares)
    ];

    /// <summary>
    /// The solid wall of a floor is what the rest of it leaves over. That is more than before where two walls of the layout
    /// were side by side instead of shared, because there would be a gap now.
    /// </summary>
    /// <param name="outlines">What each floor covers after the split.</param>
    private static void FillSolid(MapPlan plan, Dictionary<int, HashSet<Point>> outlines)
    {
        plan.SolidWalls.Clear();

        foreach ((int floor, HashSet<Point> outline) in outlines)
        {
            HashSet<Point> solid = [.. outline.Except(plan.GetUsedSquares(floor))];

            if (solid.Count > 0)
            {
                plan.SolidWalls.Add(new PlannedWall { Floor = floor, Squares = solid });
            }
        }
    }

    private static HashSet<Point> GetBlock(Point square) => SquareGeometry.GetSquares([new Rectangle(square, new Size(2, 2))]);
}
