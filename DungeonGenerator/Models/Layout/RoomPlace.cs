using System.Drawing;

namespace DungeonGenerator;

/// <summary>Where a layout puts a room, and the shape it has there.</summary>
/// <param name="Bounds">The rectangle the room was given, walls included.</param>
/// <param name="Squares">Every square of the room, walls included.</param>
internal sealed record RoomPlace(RoomShape Shape, Rectangle Bounds, HashSet<Point> Squares)
{
    /// <summary>
    /// The shortest side a round room or a cave can have with shared walls, so 7 on the finished map. Part of what the
    /// shapes mean.
    /// </summary>
    public const int SmallestCurvedSide = 8;

    /// <summary>How much of the floor in its rectangle a cave grows to, in percent. Part of what the shape means.</summary>
    private const int CavePercent = 65;

    /// <summary>The squares inside the walls.</summary>
    public HashSet<Point> Floor { get; } = SquareGeometry.GetFloor(Squares);

    /// <summary>Whether a shape needs a rectangle with sides of at least <see cref="SmallestCurvedSide"/>.</summary>
    public static bool IsCurved(RoomShape shape) => shape is RoomShape.Round or RoomShape.Cave;

    /// <summary>Gives a room this place.</summary>
    public void Fill(PlannedRoom room)
    {
        room.Bounds = Bounds;
        room.Shape = Shape;
        room.Squares = Squares;
        room.FloorSquares = Floor;
        room.WallSquares = [.. Squares.Except(Floor)];
    }

    /// <summary>The same room in another place.</summary>
    /// <param name="move">Where a rectangle of the floor goes.</param>
    public RoomPlace Move(Func<Rectangle, Rectangle> move) => new(Shape, move(Bounds), SquareGeometry.MoveSquares(Squares, move));

    /// <summary>The room with the space beside it. It can be over its largest size.</summary>
    /// <returns>Null if the two do not make a shape that the room can have.</returns>
    public RoomPlace? Add(Rectangle space, RoomRules rule)
    {
        Rectangle bounds = Rectangle.Union(Bounds, space);
        HashSet<Point> squares = [.. Squares, .. SquareGeometry.GetSquares([space])];
        HashSet<Point> missing = [.. SquareGeometry.GetSquares([bounds]).Except(squares)];
        RoomShape shape = missing.Count == 0 ? RoomShape.Rectangle : RoomShape.LShape;

        return (rule.Shapes.Count == 0 || rule.Shapes.Contains(shape))
            && (missing.Count == 0 || IsCorner(SquareGeometry.GetBounds(missing)))
            ? new RoomPlace(shape, bounds, squares)
            : null;

        // The two arms beside a missing corner have a wall on each side.
        bool IsCorner(Rectangle corner) => corner.Width * corner.Height == missing.Count
            && (corner.Left == bounds.Left || corner.Right == bounds.Right)
            && (corner.Top == bounds.Top || corner.Bottom == bounds.Bottom)
            && Math.Min(bounds.Width - corner.Width, bounds.Height - corner.Height) >= rule.MinArmWidth + 2;
    }

    /// <summary>A rectangle, or two that together make an L-shape.</summary>
    public static RoomPlace FromPieces(List<Rectangle> pieces) => new(
        pieces.Count > 1 ? RoomShape.LShape : RoomShape.Rectangle,
        pieces.Aggregate(Rectangle.Union),
        SquareGeometry.GetSquares(pieces));

    /// <summary>The largest oval that fits the rectangle.</summary>
    public static RoomPlace MakeRound(Rectangle bounds)
    {
        Rectangle inside = Rectangle.Inflate(bounds, -1, -1);

        // The middle squares always count, so the oval reaches every side even if it is very long.
        return FromFloor(RoomShape.Round, bounds, SquareGeometry.GetSquares([inside]).Where(square =>
        {
            // Measured in half squares from the center of the oval to the center of the square.
            long x = 2 * (square.X - inside.X) + 1 - inside.Width;
            long y = 2 * (square.Y - inside.Y) + 1 - inside.Height;
            long width = inside.Width;
            long height = inside.Height;
            return Math.Abs(x) <= 1 || Math.Abs(y) <= 1
                || x * x * height * height + y * y * width * width <= width * width * height * height;
        }).ToHashSet());
    }

    /// <summary>Grows from one side of the rectangle to random neighboring squares.</summary>
    /// <param name="start">The side to start from, as a step towards it. A random one if it is empty.</param>
    public static RoomPlace MakeCave(SeededRandom random, Rectangle bounds, Size start)
    {
        Rectangle inside = Rectangle.Inflate(bounds, -1, -1);
        Size side = start.IsEmpty ? random.Pick(SquareGeometry.Directions) : start;
        List<Point> neighbors = [random.Pick(SquareGeometry.GetSquares([inside])
            .Where(square => !inside.Contains(square + side))
            .OrderBy(square => square.Y).ThenBy(square => square.X).ToList())];
        HashSet<Point> floor = [];

        while (floor.Count * 100 < inside.Width * inside.Height * CavePercent)
        {
            Point next = random.Pick(neighbors);
            neighbors.Remove(next);
            floor.Add(next);
            neighbors.AddRange(SquareGeometry.Directions.Select(step => next + step)
                .Where(square => inside.Contains(square) && !floor.Contains(square) && !neighbors.Contains(square)));
        }

        return FromFloor(RoomShape.Cave, bounds, FillHoles(floor));
    }

    /// <summary>
    /// Fills everything that the floor surrounds. Gaps with only space for walls are filled too, because walls
    /// that touch on both sides would not show where the floor ends.
    /// </summary>
    private static HashSet<Point> FillHoles(HashSet<Point> floor)
    {
        // Filling a gap can close off a new hole, so this repeats until nothing changes.
        while (true)
        {
            HashSet<Point> outside = SquareGeometry.GetOutside(floor);
            HashSet<Point> filled = SquareGeometry.GetFloor([.. floor.SelectMany(SquareGeometry.GetSquaresAround)]);
            filled.UnionWith(SquareGeometry.GetSquares([SquareGeometry.GetBounds(floor)])
                .Where(square => !outside.Contains(square)));

            if (filled.Count == floor.Count)
            {
                return floor;
            }

            floor = filled;
        }
    }

    private static RoomPlace FromFloor(RoomShape shape, Rectangle bounds, HashSet<Point> floor) =>
        new(shape, bounds, [.. floor.SelectMany(SquareGeometry.GetSquaresAround)]);
}
