using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// A room or hallway while furniture, rugs, lights, clutter and secrets are placed in it. It knows what can still stand on
/// each square and what is near it, and finds the best place for an object.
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

    /// <summary>The squares of furniture where something stands on it already.</summary>
    private readonly HashSet<Point> _onFurniture = [];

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

    /// <summary>The largest rectangle inside the room. Its middle is the middle of the room, also if that has another shape.</summary>
    private readonly Lazy<Rectangle> _main;

    /// <param name="space">The room or hallway in the plan, with its doors and windows.</param>
    /// <param name="stairs">All stairs and ladders of the floor.</param>
    public FurnishedRoom(Dictionary<string, ObjectRules> rules, PlannedSpace space, IEnumerable<PlannedStairs> stairs)
    {
        Space = space;
        _rules = rules;
        _squares = space.Squares;
        _ordered = [.. _squares.OrderBy(square => square.Y).ThenBy(square => square.X)];
        _main = new(() => SquareGeometry.GetLargestRectangle(_ordered));

        // If a door looks like a wall, things can be on it as long as they do not block it.
        ILookup<bool, Point> doorSquares = space.Connections
            .SelectMany(door => door.Squares, (door, square) => (rules[door.Door].LooksLikeWall, square))
            .ToLookup(door => door.LooksLikeWall, door => door.square);
        _walls = [.. space.WallSquares.Except(doorSquares[false])];
        _windows = [.. space.Windows.SelectMany(window => window.Squares)];
        _hung = [.. _windows];
        _closed = [.. doorSquares[false]];
        _walkable =
        [
            .. doorSquares[true],
            .. SquareGeometry.GetBeside(space.WallSquares,
                [.. space.Connections.Where(door => rules[door.Door].KeepsSidesOpen).SelectMany(door => door.Squares)])
        ];
        _open = [.. _squares];

        List<PlannedStairs> stairsInside = stairs.Where(end => _squares.Contains(end.Squares[0])).ToList();
        _stairs = [.. stairsInside.SelectMany(end => end.Squares)];
        _open.ExceptWith(_stairs);

        // The squares in front of stairs and one beside each ladder stay empty. A door already does.
        foreach (PlannedStairs end in stairsInside)
        {
            _closed.UnionWith(end.Squares);
            _closed.UnionWith(end.InFront.Count > 0 ? end.InFront : end.Squares.SelectMany(GetBeside).Where(_open.Contains)
                .OrderByDescending(_closed.Contains).Take(1).ToList());
        }
    }

    /// <summary>The room or hallway in the plan.</summary>
    public PlannedSpace Space { get; }

    /// <summary>Gives the room or hallway its own sub-seed.</summary>
    public required int Id { get; init; }

    /// <summary>What a warning calls the room.</summary>
    public string Name => $"{Space.Name} on floor {Space.Floor}";

    /// <summary>
    /// What is in the room, by layer. The room or hallway in the plan has the same lists, so what is added is in the plan too.
    /// </summary>
    public Dictionary<ObjectLayer, List<PlannedObject>> Objects { get; } = new()
    {
        [ObjectLayer.Furniture] = [],
        [ObjectLayer.WallItems] = [],
        [ObjectLayer.Lighting] = [],
        [ObjectLayer.Clutter] = [],
        [ObjectLayer.Secrets] = [],
        [ObjectLayer.Rugs] = []
    };

    /// <summary>The squares of the lights and of furniture that gives light.</summary>
    public IEnumerable<Point> LightSquares =>
        Placed.Where(placed => _rules[placed.Item] is { GivesLight: true } or { Layer: ObjectLayer.Lighting })
            .SelectMany(placed => placed.Squares);

    public int SquareCount => _ordered.Count;

    public int CoveredSquares =>
        Objects[ObjectLayer.Furniture].Concat(Objects[ObjectLayer.WallItems]).Sum(placed => placed.Squares.Count);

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

    /// <summary>
    /// Every place for a light in a part of the room, and how much the light likes it. A ceiling light that likes the middle
    /// only gets the places it likes best in the whole room, because it would look odd anywhere else.
    /// </summary>
    public List<(FurniturePlace Place, double Points)> GetLightPlaces(string item, HashSet<Point> zone)
    {
        ObjectRules rule = _rules[item];
        bool isCentral = rule.HangsFromCeiling && rule.Likes.GetValueOrDefault("middle") > 0;
        List<FurniturePlace> places = GetPlaces(item, rule, 1, isCentral ? _ordered : zone)
            .Where(place => StaysReachable(rule, place)).ToList();
        HashSet<Point> possible = [.. places.SelectMany(place => place.Squares)];
        List<(FurniturePlace Place, double Points)> rated =
            places.Select(place => (place, GetPoints(rule, place.Squares, possible))).ToList();
        return isCentral ? rated.GroupBy(place => place.Points).MaxBy(group => group.Key)?.ToList() ?? [] : rated;
    }

    public void Add(FurniturePlace place)
    {
        ObjectRules rule = _rules[place.Item];
        Objects[rule.Layer].Add(new PlannedObject { Item = place.Item, Squares = place.Squares });

        if (rule.HangsOnWall)
        {
            _hung.UnionWith(place.Squares);
        }

        if (rule.StandsOn.Count > 0)
        {
            _onFurniture.UnionWith(place.Squares);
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

    /// <summary>Every place where the marks of the squares and the rules of the object allow it.</summary>
    /// <param name="zone">The part of the room to look in.</param>
    private IEnumerable<FurniturePlace> GetPlaces(string item, ObjectRules rule, int size, IEnumerable<Point> zone)
    {
        HashSet<Point> free = GetFree(item);
        free.IntersectWith(zone);

        return from shape in GetShapes(rule, size)
               from start in _ordered
               where free.Contains(start)
               let squares = SquareGeometry.GetSquares([new Rectangle(start, shape)]).ToList()
               where squares.TrueForAll(free.Contains) && (!rule.HangsOnWall || CanHang(squares))
               from front in rule.HasOpenFront ? GetFrontSteps(squares).Select(step => GetSide(squares, step)) : [[]]
               select new FurniturePlace(item, squares, front);
    }

    /// <summary>The squares that an object can use. The marks do not matter for things above the floor.</summary>
    public HashSet<Point> GetFree(string item)
    {
        ObjectRules rule = _rules[item];

        if (rule.HangsFromCeiling)
        {
            return [.. _ordered.Except(_stairs)];
        }

        if (rule.StandsOn.Count > 0)
        {
            return [.. rule.StandsOn.SelectMany(GetSquaresOf).Except(_onFurniture)];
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

    /// <summary>The squares where a rug can be, wall squares too. They are away from other rugs and from what has a RugGap.</summary>
    public List<Point> GetRugSquares()
    {
        IEnumerable<Point> tooClose = Placed.Where(placed => _rules[placed.Item].RugGap > 0)
            .SelectMany(placed => SquareGeometry.GetSquaresAround(placed.Squares, _rules[placed.Item].RugGap))
            .Concat(Objects[ObjectLayer.Rugs].SelectMany(rug => SquareGeometry.GetSquaresAround(rug.Squares, 1)));
        return [.. _ordered.Except(Space.Connections.SelectMany(door => door.Squares)).Except(_stairs).Except(tooClose)];
    }

    /// <summary>The floor inside the walls that has no secret yet. Furniture can be above it.</summary>
    public List<Point> GetFloorSecretPlaces() =>
        [.. _ordered.Except(Space.WallSquares).Except(_stairs).Except(GetSecrets())];

    /// <summary>
    /// The wall squares behind a wall decoration that have no secret yet. If there are none, the ones where a decoration
    /// could hang.
    /// </summary>
    public List<Point> GetWallSecretPlaces()
    {
        List<Point> places = _ordered.Where(square => _walls.Contains(square) && CanHang([square]))
            .Except(_windows).Except(_stairs).Except(Space.Connections.SelectMany(door => door.Squares)).Except(GetSecrets())
            .ToList();
        List<Point> hidden = places.Intersect(Objects[ObjectLayer.WallItems].SelectMany(placed => placed.Squares)).ToList();
        return hidden.Count > 0 ? hidden : places;
    }

    private IEnumerable<Point> GetSecrets() => Objects[ObjectLayer.Secrets].SelectMany(secret => secret.Squares);

    /// <summary>The object as it is and turned. Without a fixed size, every rectangle with that many squares.</summary>
    private static IEnumerable<Size> GetShapes(ObjectRules rule, int size) => rule.FixedSize is { } known
        ? new[] { known, new Size(known.Height, known.Width) }.Distinct()
        : Enumerable.Range(1, size).Where(width => size % width == 0).Select(width => new Size(width, size / width));

    /// <summary>Whether all squares are along one wall, without a corner.</summary>
    private bool CanHang(List<Point> squares) =>
        SquareGeometry.Directions.Any(step => squares.TrueForAll(square => !_squares.Contains(square + step)))
        && !squares.Exists(IsCorner);

    /// <summary>
    /// The step to each side of an object that could be its front, if the squares there are all open. The front is opposite
    /// its longest side that lies fully against a wall. Without such a side, it is away from any wall the object touches,
    /// and without a wall it can be any side.
    /// </summary>
    public IEnumerable<Size> GetFrontSteps(List<Point> squares)
    {
        return SquareGeometry.Directions
            .GroupBy(step => RateBack(GetSide(squares, step * -1)))
            .MaxBy(group => group.Key)!
            .Where(step => GetSide(squares, step).TrueForAll(_open.Contains));

        // The wall is where the room ends.
        int RateBack(List<Point> back) =>
            !back.Exists(_squares.Contains) ? back.Count : back.TrueForAll(_squares.Contains) ? -1 : 0;
    }

    /// <summary>The sum of all likes and dislikes. The middle can only be liked: to keep away from it, an object likes walls.</summary>
    /// <param name="possible">All squares where the object could be.</param>
    private double GetPoints(ObjectRules rule, List<Point> squares, HashSet<Point> possible) =>
        rule.Likes.Where(like => like is not { Key: "middle", Value: < 0 })
            .Sum(like => like.Value * Count(like.Key, squares, possible));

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
            case "back_to_wall":
                return HasBackAtWall(squares) ? 1 : 0;
            case "wall_middle":
                return squares.Sum(square => RateWallMiddle(square, possible));
            case "middle":
                return RateMiddle(squares);
            case "corner":
                return squares.Count(IsCorner);
            case "window":
                return squares.Count(_windows.Contains);
            default:
                List<Point> others = (name == "clutter"
                    ? Objects[ObjectLayer.Clutter].Where(placed => _rules[placed.Item].StandsOn.Count == 0)
                        .SelectMany(placed => placed.Squares)
                    : GetSquaresOf(name)).ToList();
                return squares.Sum(square => others.Select(other => SquareGeometry.GetDistance(square, other)).DefaultIfEmpty(int.MaxValue).Min() switch
                {
                    0 => 2, // Directly above it, such as a ceiling light above a table.
                    1 => 1,
                    2 => 0.5,
                    _ => 0
                });
        }
    }

    /// <summary>Whether one of the longest sides lies fully against a wall. The wall is where the room ends.</summary>
    private bool HasBackAtWall(List<Point> squares) =>
        SquareGeometry.Directions.Select(step => GetSide(squares, step))
            .GroupBy(side => side.Count).MaxBy(sides => sides.Key)!
            .Any(side => !side.Exists(_squares.Contains));

    /// <summary>
    /// 1 in the middle of the room, and less in even steps towards its walls. Half a square off still counts as the middle,
    /// because an even and an odd size never line up.
    /// </summary>
    private double RateMiddle(List<Point> squares)
    {
        Rectangle used = SquareGeometry.GetBounds([.. squares]);
        Rectangle main = _main.Value;
        return (Rate(used.Left + used.Right, main.Left + main.Right, main.Width)
            + Rate(used.Top + used.Bottom, main.Top + main.Bottom, main.Height)) / 2;

        // The middles are doubled, so that they are whole numbers.
        static double Rate(int middle, int wanted, int length) =>
            Math.Max(0, 1 - (Math.Abs(middle - wanted) / 2 / (length / 2.0)));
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
            && Placed.All(placed => IsReachable(_rules[placed.Item], placed.Squares));

        bool IsReachable(ObjectRules placed, List<Point> squares) =>
            IsAboveFloor(placed) || squares.SelectMany(GetBeside).Except(squares).Any(open.Contains);
    }

    /// <summary>Whether something is on a wall, on the ceiling or on another object.</summary>
    private static bool IsAboveFloor(ObjectRules rule) =>
        rule.HangsOnWall || rule.HangsFromCeiling || rule.StandsOn.Count > 0;

    /// <summary>The objects of all layers apart from rugs, because nothing that is placed later may notice those.</summary>
    private IEnumerable<PlannedObject> Placed =>
        Objects.Where(layer => layer.Key != ObjectLayer.Rugs).SelectMany(layer => layer.Value);

    private IEnumerable<Point> GetSquaresOf(string item) =>
        Placed.Where(placed => placed.Item == item).SelectMany(placed => placed.Squares);

    /// <summary>Whether two walls meet at a square. A door is not a wall.</summary>
    private bool IsCorner(Point square) => _walls.Contains(square) && SquareGeometry.IsCorner(_squares, square);

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);

    /// <summary>The squares right beside one side of an object.</summary>
    private static List<Point> GetSide(List<Point> squares, Size step) =>
        squares.Select(square => square + step).Except(squares).ToList();
}
