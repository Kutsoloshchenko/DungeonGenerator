using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// A room or hallway while furniture and lights are placed in it. It knows what can still stand on each square and what is
/// near it, and finds the best place for an object.
/// </summary>
internal sealed class FurnishedRoom
{
    private readonly Dictionary<string, ObjectRules> _rules;

    /// <summary>Every square of the room, in a fixed order, so that the same seed gives the same room.</summary>
    private readonly List<Point> _ordered;

    /// <summary>The same squares, to look one up.</summary>
    private readonly HashSet<Point> _squares;

    /// <summary>The wall squares without the doors, apart from doors that look like a wall.</summary>
    private readonly HashSet<Point> _walls;

    private readonly HashSet<Point> _windows;

    /// <summary>The wall squares where something hangs already, windows included. Furniture can stand below it.</summary>
    private readonly HashSet<Point> _hung;

    /// <summary>The stairs and ladders inside the room.</summary>
    private readonly HashSet<Point> _stairs;

    /// <summary>Squares where nothing can be placed.</summary>
    private readonly HashSet<Point> _closed;

    /// <summary>Squares where only things that do not block movement can be placed.</summary>
    private readonly HashSet<Point> _walkable;

    /// <summary>
    /// The squares where people can walk. Stairs are not part of them, because nobody should have to cross those to get past.
    /// </summary>
    private readonly HashSet<Point> _open;

    /// <param name="squares">Every square of the room.</param>
    /// <param name="walls">The squares at its walls, doors and windows included.</param>
    /// <param name="stairs">All stairs and ladders of the floor.</param>
    public FurnishedRoom(
        Dictionary<string, ObjectRules> rules, HashSet<Point> squares, HashSet<Point> walls,
        IEnumerable<PlannedStairs> stairs, List<PlannedConnection> doors, List<PlannedWindow> windows)
    {
        _rules = rules;
        _squares = squares;
        _ordered = [.. squares.OrderBy(square => square.Y).ThenBy(square => square.X)];

        // If a door looks like a wall, things can be on it as long as they do not block it.
        ILookup<bool, Point> doorSquares = doors
            .SelectMany(door => door.Squares, (door, square) => (rules[door.Door].LooksLikeWall, square))
            .ToLookup(door => door.LooksLikeWall, door => door.square);
        _walls = [.. walls.Except(doorSquares[false])];
        _windows = [.. windows.SelectMany(window => window.Squares)];
        _hung = [.. _windows];
        _closed = [.. doorSquares[false]];
        _walkable = [.. doorSquares[true]];
        _open = [.. squares];

        List<PlannedStairs> stairsInside = stairs.Where(end => squares.Contains(end.Squares[0])).ToList();
        _stairs = [.. stairsInside.SelectMany(end => end.Squares)];
        _open.ExceptWith(_stairs);

        // One square beside each of them stays empty. A door already does.
        foreach (PlannedStairs end in stairsInside)
        {
            _closed.UnionWith(end.Squares);
            _closed.UnionWith(end.Squares.SelectMany(GetBeside).Where(_open.Contains)
                .OrderByDescending(_closed.Contains).Take(1).ToList());
        }
    }

    /// <summary>Gives the room or hallway its own sub-seed.</summary>
    public required int Id { get; init; }

    /// <summary>What a warning calls the room.</summary>
    public required string Name { get; init; }

    // TODO we dont we make the lists below into one dictionary separated by layer?
    //public Dictionary<ObjectLayer, List<PlannedObject>> Objects { get; } = [];

    /// <summary>The furniture.</summary>
    public List<PlannedObject> Objects { get; } = [];

    public List<PlannedObject> Lights { get; } = [];

    public List<PlannedObject> Clutter { get; } = [];

    /// <summary>The squares of the lights and of furniture that gives light.</summary>
    public IEnumerable<Point> LightSquares =>
        Objects.Where(placed => _rules[placed.Item].GivesLight).Concat(Lights).SelectMany(placed => placed.Squares);

    public int SquareCount => _ordered.Count;

    public int CoveredSquares => Objects.Sum(placed => placed.Squares.Count);

    /// <summary>The place that an object likes best. Between equal places, chance decides. Null if it fits nowhere.</summary>
    /// <param name="size">How many squares it has, if its size is not fixed.</param>
    /// <param name="parent">The squares of its parent. Every square of a child is beside one of them.</param>
    public FurniturePlace? FindPlace(string item, int size, SeededRandom random, List<Point>? parent = null)
    {
        ObjectRules rule = _rules[item];
        IEnumerable<Point> zone = parent is null ? _ordered : SquareGeometry.GetBeside(_ordered.Except(parent), [.. parent]);
        List<FurniturePlace> places = GetPlaces(item, rule, size, zone).ToList();
        HashSet<Point> possible = [.. places.SelectMany(place => place.Squares)];

        // Whether an object is in the way is slow to check, so that is done last.
        return places
            .OrderByDescending(place => GetPoints(rule, place.Squares, possible))
            .ThenBy(_ => random.NextUInt64())
            .FirstOrDefault(place => StaysReachable(rule, place));
    }

    public FurniturePlace? FindClutterPlace(string item, int size, SeededRandom random)
    {
        var possiblePoint = FindPlace(item, size, random);

        if (possiblePoint != null)
        {
            var clutterContainingPoints = Clutter.SelectMany(x => x.Squares);
            if (clutterContainingPoints.Contains(possiblePoint.Squares.FirstOrDefault()))
            {
                return null;
            }
        }

        return possiblePoint;
    }

    /// <summary>Every place for a light in a part of the room, and how much the light likes it.</summary>
    public List<(FurniturePlace Place, double Points)> GetLightPlaces(string item, HashSet<Point> zone)
    {
        ObjectRules rule = _rules[item];
        List<FurniturePlace> places = GetPlaces(item, rule, 1, zone).Where(place => StaysReachable(rule, place)).ToList();
        HashSet<Point> possible = [.. places.SelectMany(place => place.Squares)];
        return places.Select(place => (place, GetPoints(rule, place.Squares, possible))).ToList();
    }

    public void Add(FurniturePlace place)
    {
        ObjectRules rule = _rules[place.Item];
        (rule.Layer == ObjectLayer.Lighting ? Lights : Objects)
            .Add(new PlannedObject { Item = place.Item, Squares = place.Squares });

        if (rule.HangsOnWall)
        {
            _hung.UnionWith(place.Squares);
        }

        // What is above the floor does not change what can stand there.
        if (IsAboveFloor(rule))
        {
            return;
        }

        _closed.UnionWith(place.Squares);
        _walkable.UnionWith(place.Front);

        if (rule.BlocksMovement)
        {
            _open.ExceptWith(place.Squares);
        }
    }

    public void AddClutter(FurniturePlace place)
    {
        ObjectRules rule = _rules[place.Item];
        Clutter.Add(new PlannedObject { Item = place.Item, Squares = place.Squares });

        // we dont need aditional checks for clutter i think
    }

    public int GetSurfacePoints(bool excludeLight = false)
    {
        var listOfPoints = Objects.Where(x => x.Item.Contains("surface")).SelectMany(x => x.Squares);

        // this might go so for now its a optional parameter
        if (excludeLight)
        {
            listOfPoints = listOfPoints.Where(x => !LightSquares.Contains(x));
        }

        return listOfPoints.Count();
    }

    /// <summary>Every place where the marks of the squares and the rules of the object allow it.</summary>
    /// <param name="zone">The part of the room to look in.</param>
    private IEnumerable<FurniturePlace> GetPlaces(string item, ObjectRules rule, int size, IEnumerable<Point> zone)
    {
        HashSet<Point> free = GetFree(item, rule);
        free.IntersectWith(zone);

        return from shape in GetShapes(rule, size)
               from start in _ordered
               where free.Contains(start)
               let squares = SquareGeometry.GetSquares([new Rectangle(start, shape)]).ToList()
               where squares.TrueForAll(free.Contains) && (!rule.HangsOnWall || CanHang(squares))
               from front in rule.HasOpenFront ? GetFronts(squares) : [[]]
               select new FurniturePlace(item, squares, front);
    }

    /// <summary>The squares that an object can use. The marks do not matter for things above the floor.</summary>
    private HashSet<Point> GetFree(string item, ObjectRules rule)
    {
        if (rule.HangsFromCeiling)
        {
            return [.. _ordered.Except(_stairs)];
        }

        if (rule.StandsOn.Count > 0)
        {
            return [.. rule.StandsOn.SelectMany(GetSquaresOf)];
        }

        // The same object right beside it would look like one larger object, unless both can only be 1x1.
        HashSet<Point> tooClose = rule.FixedSize == new Size(1, 1)
            ? []
            : [.. GetSquaresOf(item).SelectMany(GetBeside)];

        if (rule.HangsOnWall)
        {
            return [.. _walls.Except(_hung).Except(_stairs).Except(tooClose)];
        }

        HashSet<Point> free = [.. _ordered.Except(_closed).Except(tooClose)];

        if (rule.BlocksMovement)
        {
            free.ExceptWith(_walkable);
        }

        return free;
    }

    /// <summary>The object as it is and turned. Without a fixed size, every rectangle with that many squares.</summary>
    private static IEnumerable<Size> GetShapes(ObjectRules rule, int size) => rule.FixedSize is { } known
        ? new[] { known, new Size(known.Height, known.Width) }.Distinct()
        : Enumerable.Range(1, size).Where(width => size % width == 0).Select(width => new Size(width, size / width));

    /// <summary>Whether all squares are along one wall, without a corner.</summary>
    private bool CanHang(List<Point> squares) =>
        SquareGeometry.Directions.Any(step => squares.TrueForAll(square => !_squares.Contains(square + step)))
        && !squares.Exists(IsCorner);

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

        // The wall is where the room ends.
        int RateBack(List<Point> back) =>
            !back.Exists(_squares.Contains) ? back.Count : back.TrueForAll(_squares.Contains) ? -1 : 0;
    }

    /// <param name="possible">All squares where the object could be.</param>
    private double GetPoints(ObjectRules rule, List<Point> squares, HashSet<Point> possible) =>
        rule.Likes.Sum(like => like.Value * Count(like.Key, squares, possible));

    /// <summary>
    /// How often something is near the squares. An object with one square in between counts half, and one directly below
    /// counts double.
    /// </summary>
    /// <param name="name">A name from the likes in Objects.json.</param>
    /// <param name="possible">All squares where the object could be.</param>
    private double Count(string name, List<Point> squares, HashSet<Point> possible)
    {
        switch (name)
        {
            case "wall":
                return squares.Count(_walls.Contains);
            case "touches_wall":
                return squares.Exists(_walls.Contains) ? 1 : 0;
            case "wall_middle":
                return squares.Sum(square => RateWallMiddle(square, possible));
            case "corner":
                return squares.Count(IsCorner);
            case "window":
                return squares.Count(_windows.Contains);
            default:
                List<Point> others = GetSquaresOf(name).ToList();
                return squares.Sum(square => others.Select(other => SquareGeometry.GetDistance(square, other)).DefaultIfEmpty(int.MaxValue).Min() switch
                {
                    0 => 2, // Directly above it, such as a ceiling light above a table.
                    1 => 1,
                    2 => 0.5,
                    _ => 0
                });
        }
    }

    /// <summary>1 in the middle of a stretch of possible squares along one wall, and less in even steps towards its ends.</summary>
    private double RateWallMiddle(Point square, HashSet<Point> possible)
    {
        return SquareGeometry.Directions.Where(step => !_squares.Contains(square + step)).Select(Rate).DefaultIfEmpty().Max();

        double Rate(Size wall)
        {
            Size along = new(wall.Height, wall.Width);
            int before = CountSquares(wall, along * -1);
            int after = CountSquares(wall, along);
            return (Math.Min(before, after) + 1) / Math.Ceiling((before + after + 1) / 2.0);
        }

        int CountSquares(Size wall, Size along) => Enumerable.Range(1, possible.Count)
            .Select(steps => square + along * steps)
            .TakeWhile(other => possible.Contains(other) && !_squares.Contains(other + wall)).Count();
    }

    /// <summary>
    /// Whether all open squares are still connected with an object in this place, and whether it and everything before it
    /// has an open square beside it. Things above the floor do not need one, and cannot block anything.
    /// </summary>
    private bool StaysReachable(ObjectRules rule, FurniturePlace place)
    {
        if (IsAboveFloor(rule))
        {
            return true;
        }

        HashSet<Point> open = rule.BlocksMovement ? [.. _open.Except(place.Squares)] : _open;

        return SquareGeometry.GetPieces(open).Count == 1
            && IsReachable(rule, place.Squares)
            && Objects.Concat(Lights).All(placed => IsReachable(_rules[placed.Item], placed.Squares));

        bool IsReachable(ObjectRules placed, List<Point> squares) =>
            IsAboveFloor(placed) || squares.SelectMany(GetBeside).Except(squares).Any(open.Contains);
    }

    /// <summary>Whether something is on a wall, on the ceiling or on another object.</summary>
    private static bool IsAboveFloor(ObjectRules rule) =>
        rule.HangsOnWall || rule.HangsFromCeiling || rule.StandsOn.Count > 0;

    private IEnumerable<Point> GetSquaresOf(string item) =>
        Objects.Where(placed => placed.Item == item).SelectMany(placed => placed.Squares);

    /// <summary>Whether two walls meet at a square. A door is not a wall.</summary>
    private bool IsCorner(Point square) => _walls.Contains(square) && SquareGeometry.IsCorner(_squares, square);

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);
}
