using System.Drawing;

namespace DungeonGenerator;

/// <summary>Works with sets of squares on a floor. It knows nothing about the rules.</summary>
internal static class SquareGeometry
{
    /// <summary>One step in each direction. The first two are enough to find each pair of neighbors once.</summary>
    public static readonly Size[] Directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    /// <summary>The steps from one square to another. A diagonal step counts as two.</summary>
    public static int GetDistance(Point first, Point second) =>
        Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);

    /// <summary>The same squares in another place.</summary>
    /// <param name="move">Where a rectangle goes.</param>
    public static HashSet<Point> MoveSquares(HashSet<Point> squares, Func<Rectangle, Rectangle> move) =>
        [.. squares.Select(square => move(new Rectangle(square, new Size(1, 1))).Location)];

    /// <summary>Every square of a floor with these rooms, paddings and passages, walls included.</summary>
    /// <param name="rooms">The squares of all rooms, walls included.</param>
    /// <param name="passages">The squares of all hallways and corridors, without their walls.</param>
    public static HashSet<Point> GetUsed(IEnumerable<Point> rooms, List<Rectangle> paddings, IEnumerable<Point> passages) =>
        [.. rooms, .. GetSquares(paddings), .. passages.SelectMany(GetSquaresAround)];

    /// <summary>
    /// The empty squares around a floor. Closed gaps between rooms and corridors do not count, because a way
    /// into the map must not lead there.
    /// </summary>
    /// <param name="used">Every square of the floor, walls included.</param>
    /// <param name="space">Where to look. If left out, it is the smallest rectangle around the used squares.</param>
    public static HashSet<Point> GetOutside(HashSet<Point> used, Rectangle? space = null)
    {
        Rectangle area = Rectangle.Inflate(space ?? GetBounds(used), 1, 1);
        HashSet<Point> outside = [area.Location];
        Queue<Point> next = new(outside);

        while (next.TryDequeue(out Point square))
        {
            foreach (Point other in Directions.Select(step => square + step))
            {
                if (area.Contains(other) && !used.Contains(other) && outside.Add(other))
                {
                    next.Enqueue(other);
                }
            }
        }

        return outside;
    }

    /// <summary>The smallest rectangle around these squares.</summary>
    public static Rectangle GetBounds(HashSet<Point> squares) => Rectangle.FromLTRB(
        squares.Min(square => square.X), squares.Min(square => square.Y),
        squares.Max(square => square.X) + 1, squares.Max(square => square.Y) + 1);

    /// <summary>The squares of a room or passage at its edge, where something else is directly beside them.</summary>
    public static HashSet<Point> GetWallSquares(HashSet<Point> squares) =>
        [.. squares.Where(square => Directions.Any(step => !squares.Contains(square + step)))];

    /// <summary>The squares that have one of the others directly beside them.</summary>
    public static IEnumerable<Point> GetBeside(IEnumerable<Point> squares, HashSet<Point> others) =>
        squares.Where(square => Directions.Any(step => others.Contains(square + step)));

    /// <summary>Whether two walls meet at a square of a room. Two walls on opposite sides do not.</summary>
    public static bool IsCorner(HashSet<Point> squares, Point square) =>
        (!squares.Contains(square + Directions[0]) || !squares.Contains(square + Directions[2]))
        && (!squares.Contains(square + Directions[1]) || !squares.Contains(square + Directions[3]));

    /// <summary>The squares of a room in the layout that are not its walls.</summary>
    public static HashSet<Point> GetFloor(HashSet<Point> squares) =>
        [.. squares.Where(square => IsInside(squares, square))];


    private static bool IsInside(HashSet<Point> squares, Point square)
    {
        for (int y = square.Y - 1; y <= square.Y + 1; y++)
        {
            for (int x = square.X - 1; x <= square.X + 1; x++)
            {
                if (!squares.Contains(new Point(x, y)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The square itself and the eight around it.</summary>
    public static IEnumerable<Point> GetSquaresAround(Point square) =>
        from y in Enumerable.Range(square.Y - 1, 3)
        from x in Enumerable.Range(square.X - 1, 3)
        select new Point(x, y);

    /// <summary>The squares of a rectangular object and the ones around it, also diagonally.</summary>
    public static HashSet<Point> GetSquaresAround(List<Point> squares, int distance) =>
        GetSquares([Rectangle.Inflate(GetBounds([.. squares]), distance, distance)]);

    /// <summary>The largest rectangle that fits in these squares. The first one if several are as large.</summary>
    public static Rectangle GetLargestRectangle(List<Point> squares)
    {
        Rectangle largest = Rectangle.Empty;

        foreach (Point start in squares)
        {
            int width = squares.Count;

            // Each row further down can only make it narrower.
            for (int height = 1; width > 0; height++)
            {
                width = Enumerable.Range(0, width)
                    .TakeWhile(x => squares.Contains(start + new Size(x, height - 1))).Count();

                if (width * height > largest.Width * largest.Height)
                {
                    largest = new Rectangle(start, new Size(width, height));
                }
            }
        }

        return largest;
    }

    public static HashSet<Point> GetSquares(List<Rectangle> pieces) =>
    [
        .. from piece in pieces
           from y in Enumerable.Range(piece.Y, piece.Height)
           from x in Enumerable.Range(piece.X, piece.Width)
           select new Point(x, y)
    ];

    /// <summary>
    /// Every place in the walls of a room for a door that takes one square. A door has floor on both sides of it, so a
    /// corner is never one of them.
    /// </summary>
    /// <param name="inside">The squares inside the walls.</param>
    /// <returns>The square in front of the door, the step from there to the door, and the square behind it.</returns>
    public static IEnumerable<(Point Near, Size Step, Point Far)> GetPlacesForDoors(
        IEnumerable<Point> inside, Func<Point, bool> isOtherSide)
    {
        foreach (Point square in inside)
        {
            foreach (Size step in Directions)
            {
                Point far = square + step + step;

                if (isOtherSide(far))
                {
                    yield return (square, step, far);
                }
            }
        }
    }

    /// <summary>Groups squares that are connected side by side.</summary>
    public static List<HashSet<Point>> GetPieces(HashSet<Point> squares)
    {
        List<HashSet<Point>> pieces = [];

        // Sorted, because the order of a set is not promised to stay the same.
        foreach (Point start in squares.OrderBy(square => square.Y).ThenBy(square => square.X))
        {
            if (pieces.Exists(piece => piece.Contains(start)))
            {
                continue;
            }

            HashSet<Point> reached = [start];
            Queue<Point> next = new(reached);

            while (next.TryDequeue(out Point square))
            {
                foreach (Point other in Directions.Select(step => square + step).Where(squares.Contains).Where(reached.Add))
                {
                    next.Enqueue(other);
                }
            }

            pieces.Add(reached);
        }

        return pieces;
    }
}
