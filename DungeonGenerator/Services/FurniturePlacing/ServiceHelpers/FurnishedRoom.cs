using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// A room or hallway while it is filled. It knows what can still stand on each square and what is near it, and finds the
/// best place for an object.
/// </summary>
internal sealed class FurnishedRoom
{
    private readonly Dictionary<string, ObjectRules> _rules;

    /// <summary>The squares inside the walls, in a fixed order, so that the same seed gives the same room.</summary>
    private readonly List<Point> _floor;

    /// <summary>The walls without the doors, apart from doors that look like a wall.</summary>
    private readonly HashSet<Point> _walls;

    private readonly HashSet<Point> _windows;

    /// <summary>Squares where nothing can be placed.</summary>
    private readonly HashSet<Point> _closed;

    /// <summary>Squares where only things that do not block movement can be placed.</summary>
    private readonly HashSet<Point> _walkable;

    /// <summary>
    /// The squares where people can walk. Stairs are not part of them, because nobody should have to cross those to get past.
    /// </summary>
    private readonly HashSet<Point> _open;

    /// <param name="inside">The squares inside the walls.</param>
    /// <param name="walls">The squares of the walls, doors and windows included.</param>
    /// <param name="stairs">All stairs and ladders of the floor.</param>
    public FurnishedRoom(
        Dictionary<string, ObjectRules> rules, HashSet<Point> inside, HashSet<Point> walls,
        IEnumerable<PlannedStairs> stairs, List<PlannedConnection> doors, List<PlannedWindow> windows)
    {
        _rules = rules;
        _floor = [.. inside.OrderBy(square => square.Y).ThenBy(square => square.X)];

        // If a door looks like a wall, things can stand in front of it as long as they do not block it.
        ILookup<bool, Point> doorSquares = doors
            .SelectMany(door => door.Squares, (door, square) => (rules[door.Door].LooksLikeWall, square))
            .ToLookup(door => door.LooksLikeWall, door => door.square);
        _walls = [.. walls.Except(doorSquares[false])];
        _windows = [.. windows.SelectMany(window => window.Squares)];
        _closed = [.. _floor.Where(square => GetBeside(square).Any(doorSquares[false].Contains))];
        _walkable = [.. _floor.Where(square => GetBeside(square).Any(doorSquares[true].Contains))];
        _open = [.. inside];

        List<PlannedStairs> stairsInside = stairs.Where(end => inside.Contains(end.Squares[0])).ToList();
        stairsInside.ForEach(end => _open.ExceptWith(end.Squares));

        // One square beside each of them stays empty. The front of a door already does.
        foreach (PlannedStairs end in stairsInside)
        {
            _closed.UnionWith(end.Squares);
            _closed.UnionWith(end.Squares.SelectMany(GetBeside).Where(_open.Contains)
                .OrderByDescending(_closed.Contains).Take(1).ToList());
        }
    }

    public List<PlannedObject> Objects { get; } = [];

    public int FloorSquares => _floor.Count;

    public int CoveredSquares => Objects.Sum(placed => placed.Squares.Count);

    /// <summary>The place that an object likes best. Between equal places, chance decides. Null if it fits nowhere.</summary>
    /// <param name="size">How many squares it has, if its size is not fixed.</param>
    public FurniturePlace? FindPlace(string item, int size, SeededRandom random)
    {
        ObjectRules rule = _rules[item];

        // Whether an object is in the way is slow to check, so that is done last.
        return GetPlaces(item, rule, size)
            .OrderByDescending(place => GetPoints(rule, place.Squares))
            .ThenBy(_ => random.NextUInt64())
            .FirstOrDefault(place => StaysReachable(rule, place));
    }

    public void Add(FurniturePlace place)
    {
        Objects.Add(new PlannedObject { Item = place.Item, Squares = place.Squares });
        _closed.UnionWith(place.Squares);
        _walkable.UnionWith(place.Front);

        if (_rules[place.Item].BlocksMovement)
        {
            _open.ExceptWith(place.Squares);
        }
    }

    /// <summary>Every place where the marks of the squares and the rules of the object allow it.</summary>
    private IEnumerable<FurniturePlace> GetPlaces(string item, ObjectRules rule, int size)
    {
        // The same object right beside it would look like one larger object, unless both can only be 1x1.
        HashSet<Point> tooClose = rule.FixedSize == new Size(1, 1)
            ? []
            : [.. GetSquaresOf(item).SelectMany(GetBeside)];
        HashSet<Point> free = [.. _floor.Except(_closed).Except(tooClose)];

        if (rule.BlocksMovement)
        {
            free.ExceptWith(_walkable);
        }

        return from shape in GetShapes(rule, size)
               from start in _floor
               where free.Contains(start)
               let squares = SquareGeometry.GetSquares([new Rectangle(start, shape)]).ToList()
               where squares.TrueForAll(free.Contains) && (!rule.HangsOnWall || CanHang(squares))
               from front in rule.HasOpenFront ? GetFronts(squares) : [[]]
               select new FurniturePlace(item, squares, front);
    }

    /// <summary>The object as it is and turned. Without a fixed size, every rectangle with that many squares.</summary>
    private static IEnumerable<Size> GetShapes(ObjectRules rule, int size) => rule.FixedSize is { } known
        ? new[] { known, new Size(known.Height, known.Width) }.Distinct()
        : Enumerable.Range(1, size).Where(width => size % width == 0).Select(width => new Size(width, size / width));

    /// <summary>Whether all squares are along one wall, without a corner or a window.</summary>
    private bool CanHang(List<Point> squares) =>
        SquareGeometry.Directions.Any(step => squares.TrueForAll(square => _walls.Contains(square + step)))
        && !squares.Exists(square => IsCorner(square) || IsAtWindow(square));

    /// <summary>
    /// The squares in front of an object for each side that could be its front, if they are all open. The front is opposite
    /// its longest side that lies fully against a wall. Without such a side, it is away from any wall the object touches,
    /// and without a wall it can be any side.
    /// </summary>
    private IEnumerable<List<Point>> GetFronts(List<Point> squares)
    {
        return SquareGeometry.Directions
            .GroupBy(step => RateBack(squares.Select(square => square - step).Except(squares).ToList()))
            .MaxBy(group => group.Key)!
            .Select(step => squares.Select(square => square + step).Except(squares).ToList())
            .Where(front => front.TrueForAll(_open.Contains));

        int RateBack(List<Point> back) =>
            back.TrueForAll(_walls.Contains) ? back.Count : back.Exists(_walls.Contains) ? 0 : -1;
    }

    private double GetPoints(ObjectRules rule, List<Point> squares) =>
        rule.Likes.Sum(like => like.Value * Count(like.Key, squares));

    /// <summary>How often something is near the squares. An object with one square in between counts half.</summary>
    /// <param name="name">A name from the likes in Objects.json.</param>
    private double Count(string name, List<Point> squares)
    {
        switch (name)
        {
            case "wall":
                return squares.Count(IsAtWall);
            case "touches_wall":
                return squares.Exists(IsAtWall) ? 1 : 0;
            case "corner":
                return squares.Count(IsCorner);
            case "window":
                return squares.Count(IsAtWindow);
            default:
                List<Point> others = GetSquaresOf(name).ToList();
                return squares.Sum(square => others.Select(other => GetDistance(square, other)).DefaultIfEmpty(int.MaxValue).Min() switch
                {
                    1 => 1,
                    2 => 0.5,
                    _ => 0
                });
        }
    }

    private static int GetDistance(Point first, Point second) =>
        Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);

    /// <summary>
    /// Whether all open squares are still connected with an object in this place, and whether it and everything before it
    /// has an open square beside it. Things on a wall do not need one.
    /// </summary>
    private bool StaysReachable(ObjectRules rule, FurniturePlace place)
    {
        HashSet<Point> open = rule.BlocksMovement ? [.. _open.Except(place.Squares)] : _open;

        return SquareGeometry.GetPieces(open).Count == 1
            && (rule.HangsOnWall || HasOpenSquare(place.Squares))
            && Objects.TrueForAll(placed => _rules[placed.Item].HangsOnWall || HasOpenSquare(placed.Squares));

        bool HasOpenSquare(List<Point> squares) => squares.SelectMany(GetBeside).Except(squares).Any(open.Contains);
    }

    private IEnumerable<Point> GetSquaresOf(string item) =>
        Objects.Where(placed => placed.Item == item).SelectMany(placed => placed.Squares);

    private bool IsAtWall(Point square) => GetBeside(square).Any(_walls.Contains);

    private bool IsAtWindow(Point square) => GetBeside(square).Any(_windows.Contains);

    /// <summary>Whether two walls meet at a square. Two walls on opposite sides do not.</summary>
    private bool IsCorner(Point square) =>
        SquareGeometry.Directions.Where(step => _walls.Contains(square + step)).Select(step => step.Width != 0).Distinct().Count() == 2;

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);
}
