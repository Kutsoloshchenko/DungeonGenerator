using System.Drawing;

namespace DungeonGenerator;

/// <summary>Stairs or a ladder between two floors. They are on the same squares of both.</summary>
/// <param name="Up">One step along the stairs, from the lower floor to the upper one. Empty for a ladder.</param>
internal sealed record PlacedLink(FloorLink Kind, Rectangle Squares, Size Up)
{
    /// <summary>Every place for stairs, going up in each direction, or for a ladder.</summary>
    public static IEnumerable<PlacedLink> FindAll(FloorLinkEntry kind, HashSet<Point> inside)
    {
        List<(Size Size, Size Up)> ways = kind.Item == FloorLink.Ladder
            ? [(new Size(1, 1), Size.Empty)]
            : SquareGeometry.Directions.Select(up => (up.Width == 0
                ? new Size(kind.Width, kind.Length)
                : new Size(kind.Length, kind.Width), up)).ToList();

        // Sorted, because the order of a set is not promised to stay the same.
        return from square in inside.OrderBy(square => square.Y).ThenBy(square => square.X)
               from way in ways
               let squares = new Rectangle(square, way.Size)
               where SquareGeometry.GetSquares([squares]).IsSubsetOf(inside)
               select new PlacedLink(kind.Item, squares, way.Up);
    }

    public PlacedLink Move(Size by) => this with { Squares = Squares with { Location = Squares.Location + by } };

    /// <summary>What one of the two floors has. Stairs are entered from opposite ends.</summary>
    public PlannedStairs GetEnd(bool isUpper)
    {
        List<Point> squares = [.. SquareGeometry.GetSquares([Squares])];
        Size toFront = isUpper ? Up : Size.Empty - Up;
        List<Point> inFront = squares.Select(square => square + toFront).Except(squares).ToList();
        return new PlannedStairs
        {
            Squares = squares, InFront = inFront, Entrance = inFront.Select(square => square - toFront).ToList()
        };
    }
}
