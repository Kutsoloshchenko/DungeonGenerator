using System.Drawing;

namespace DungeonGenerator;

/// <summary>Stairs or a ladder between two floors. They are on the same squares of both.</summary>
/// <param name="LowerEntrance">The first step on the lower floor. Empty for a ladder.</param>
/// <param name="UpperEntrance">The first step on the upper floor. Empty for a ladder.</param>
/// <param name="Open">The squares in front of both entrances.</param>
internal sealed record PlacedLink(
    FloorLink Kind, List<Point> Squares, List<Point> LowerEntrance, List<Point> UpperEntrance, List<Point> Open)
{
    /// <summary>The same stairs 2 wide, if they should be. They are only used if there is space for them.</summary>
    public PlacedLink? Wide { get; init; }

    public static PlacedLink MakeLadder(Point square) => new(FloorLink.Ladder, [square], [], [], []);

    /// <summary>Every way to put stairs on some squares. Only for the shortest ones, because it does not turn corners.</summary>
    public static IEnumerable<PlacedLink> FindStairs(FloorLinkEntry kind, HashSet<Point> squares) =>
        from square in squares.OrderBy(square => square.Y).ThenBy(square => square.X)
        from step in SquareGeometry.Directions
        let stairs = MakeStairs(kind, square - step, step, Size.Empty, isReversed: false)
        where stairs.Squares.TrueForAll(squares.Contains)
        select stairs;

    /// <param name="start">Where the drawing starts.</param>
    /// <param name="along">One step along its lines.</param>
    /// <param name="away">One step from the first line to the next one.</param>
    /// <param name="isReversed">Whether the two entrances are swapped.</param>
    public static PlacedLink MakeStairs(FloorLinkEntry kind, Point start, Size along, Size away, bool isReversed)
    {
        return Make(isWide: false) with { Wide = kind.IsWide ? Make(isWide: true) : null };

        PlacedLink Make(bool isWide)
        {
            ILookup<char, Point> squares = kind.GetSquares(isWide)
                .ToLookup(square => square.Kind, square => start + along * square.Square.X + away * square.Square.Y);
            List<Point> lower = [.. squares[isReversed ? FloorLinkEntry.UpperEntrance : FloorLinkEntry.LowerEntrance]];
            List<Point> upper = [.. squares[isReversed ? FloorLinkEntry.LowerEntrance : FloorLinkEntry.UpperEntrance]];
            List<Point> open = [.. squares[FloorLinkEntry.OpenSquare]];
            List<Point> all = squares.SelectMany(group => group).Except(open).ToList();
            return new PlacedLink(FloorLink.Stairs, all, lower, upper, open);
        }
    }

    /// <param name="move">Where a rectangle of the layout goes. A square of the finished map is one of 2x2 there.</param>
    public PlacedLink Move(Func<Rectangle, Rectangle> move)
    {
        return new PlacedLink(Kind, MoveAll(Squares), MoveAll(LowerEntrance), MoveAll(UpperEntrance), MoveAll(Open))
        {
            Wide = Wide?.Move(move)
        };

        List<Point> MoveAll(List<Point> squares) =>
            squares.Select(square => move(new Rectangle(square, new Size(2, 2))).Location).ToList();
    }

    /// <summary>What one of the two floors has.</summary>
    public PlannedStairs GetEnd(bool isUpper)
    {
        List<Point> entrance = isUpper ? UpperEntrance : LowerEntrance;
        return new PlannedStairs
        {
            Squares = [.. Squares], Entrance = [.. entrance], InFront = SquareGeometry.GetBeside(Open, [.. entrance]).ToList()
        };
    }
}
