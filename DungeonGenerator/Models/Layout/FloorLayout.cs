using System.Drawing;

namespace DungeonGenerator;

/// <summary>One way to cut a floor. The rooms are not changed until it is used.</summary>
internal sealed record FloorLayout(Dictionary<PlannedRoom, RoomPlace> Rooms)
{
    /// <summary>A place for a door between two areas.</summary>
    /// <param name="First">The index of one area.</param>
    /// <param name="Second">The index of the other one.</param>
    /// <param name="Near">The square in front of the door, in the first area.</param>
    /// <param name="Far">The square behind it, in the second area.</param>
    private readonly record struct DoorPlace(int First, int Second, Point Near, Point Far);

    /// <summary>One step in each direction. The first two are enough to find each pair of neighbors once.</summary>
    public static readonly Size[] Directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    // Found once, because every place for stairs and ladders is checked against them.
    private List<Area>? _areas;
    private List<DoorPlace>? _doorPlaces;
    private HashSet<Point>? _space;
    private HashSet<Point>? _built;
    private HashSet<Point>? _virtual;
    private HashSet<Point>? _used;
    private HashSet<Point>? _outside;

    // Used by "with". What was found is not copied, because it can be different for the new floor.
    private FloorLayout(FloorLayout other) =>
        (Rooms, Hallways, Corridors, Paddings, Space, Solid) =
            (other.Rooms, other.Hallways, other.Corridors, other.Paddings, other.Space, other.Solid);

    /// <summary>The hallway if the floor has one, and the landings.</summary>
    public List<PlannedCorridor> Hallways { get; init; } = [];

    /// <summary>The corridors in the order they were cut, so each one ends at an earlier one.</summary>
    public List<PlannedCorridor> Corridors { get; init; } = [];

    /// <summary>The extra paddings in virtual rooms. The others are still rooms here.</summary>
    public List<Rectangle> Paddings { get; init; } = [];

    /// <summary>
    /// The parts of the floor shape, where virtual rooms can be. Empty for a floor with corridors, and once the virtual
    /// rooms are gone.
    /// </summary>
    public List<Rectangle> Space { get; init; } = [];

    /// <summary>What was left of the virtual rooms and could not be cut off.</summary>
    public HashSet<Point> Solid { get; init; } = [];

    /// <summary>Every square of the rooms, paddings and passages, walls included.</summary>
    public HashSet<Point> Built => _built ??= GetUsed(Rooms.Values.SelectMany(place => place.Squares), Paddings,
        Hallways.Concat(Corridors).SelectMany(passage => passage.Squares));

    /// <summary>The squares of all virtual rooms. The walls around them belong to their neighbors.</summary>
    public HashSet<Point> Virtual => _virtual ??= [.. SpaceSquares.Except(Built)];

    /// <summary>Every square of the floor, walls and virtual rooms included.</summary>
    public HashSet<Point> Used => _used ??= [.. Built, .. SpaceSquares, .. Solid];

    private HashSet<Point> SpaceSquares => _space ??= GetSquares(Space);

    /// <summary>Every place for something in a virtual room. Its walls can be those of its neighbors.</summary>
    /// <param name="size">With its walls.</param>
    public IEnumerable<Rectangle> FindVirtualPlaces(Size size) =>
        // Sorted, because the order of a set is not promised to stay the same.
        from square in Virtual.OrderBy(square => square.Y).ThenBy(square => square.X)
        let place = new Rectangle(square - new Size(1, 1), size)
        where GetSquares([Rectangle.Inflate(place, -1, -1)]).All(Virtual.Contains) && GetSquares([place]).All(SpaceSquares.Contains)
        select place;

    /// <summary>
    /// The same floor with a landing at its edge. A landing that is already there becomes larger if the new one
    /// continues it.
    /// </summary>
    /// <param name="landing">With its walls.</param>
    /// <returns>Null if something else is there.</returns>
    public FloorLayout? AddLanding(Rectangle landing)
    {
        PlannedCorridor? old = Hallways.Find(hallway => hallway.IsLanding && Continues(landing, GetWithWalls(hallway)));
        FloorLayout rest = old is null ? this : this with { Hallways = Hallways.Where(hallway => hallway != old).ToList() };
        Rectangle inside = Rectangle.Inflate(old is null ? landing : Rectangle.Union(landing, GetWithWalls(old)), -1, -1);
        HashSet<Point> squares = GetSquares([inside]);

        return squares.Overlaps(rest.Built) ? null : rest with
        {
            Hallways =
            [
                .. rest.Hallways,
                new PlannedCorridor { IsLanding = true, Width = Math.Min(inside.Width, inside.Height), Squares = squares }
            ]
        };

        static Rectangle GetWithWalls(PlannedCorridor hallway) => Rectangle.Inflate(GetBounds(hallway.Squares), 1, 1);

        // Together they are a rectangle, and there is no wall between them.
        static bool Continues(Rectangle first, Rectangle second) =>
            Rectangle.Intersect(first, second) is { Width: > 1, Height: > 1 }
            && ((first.Top == second.Top && first.Bottom == second.Bottom)
                || (first.Left == second.Left && first.Right == second.Right));
    }

    public FloorLayout Move(Size by) => Move(part => part with { Location = part.Location + by });

    /// <summary>The same floor mirrored inside the space it takes up.</summary>
    public FloorLayout Mirror(bool isMirrored, bool isUpsideDown)
    {
        Rectangle all = GetBounds(Used);
        return Move(part => part with
        {
            X = isMirrored ? all.Left + all.Right - part.Right : part.X,
            Y = isUpsideDown ? all.Top + all.Bottom - part.Bottom : part.Y
        });
    }

    /// <param name="move">Where a rectangle of the floor goes.</param>
    private FloorLayout Move(Func<Rectangle, Rectangle> move)
    {
        return new FloorLayout(Rooms.ToDictionary(pair => pair.Key, pair => pair.Value.Move(move)))
        {
            Hallways = Hallways.Select(MovePassage).ToList(),
            Corridors = Corridors.Select(MovePassage).ToList(),
            Paddings = Paddings.Select(move).ToList(),
            Space = Space.Select(move).ToList(),
            Solid = MoveSquares(Solid, move)
        };

        PlannedCorridor MovePassage(PlannedCorridor passage) => new()
        {
            IsLanding = passage.IsLanding, IsHorizontal = passage.IsHorizontal, Width = passage.Width,
            Squares = MoveSquares(passage.Squares, move)
        };
    }

    public static HashSet<Point> MoveSquares(HashSet<Point> squares, Func<Rectangle, Rectangle> move) =>
        [.. squares.Select(square => move(new Rectangle(square, new Size(1, 1))).Location)];

    /// <summary>
    /// Whether every room can be reached without crossing a dead end. Two rooms are neighbors if a door fits in their
    /// shared wall, with floor on both sides of it. Not for floors with corridors.
    /// </summary>
    /// <param name="blocked">Squares that no door can lead to.</param>
    public bool CanReachAllRooms(TypeRules rules, HashSet<Point>? blocked = null)
    {
        List<Area> areas = GetAreas(rules);
        HashSet<(int, int)> neighbors = (_doorPlaces ??= FindDoorPlaces(areas))
            .Where(place => blocked is null || !(blocked.Contains(place.Near) || blocked.Contains(place.Far)))
            .Select(place => (place.First, place.Second))
            .ToHashSet();

        // A dead end can be where the route starts if there is nothing else, such as on a floor with one room.
        int start = areas.FindIndex(area => area.IsOpen);
        start = start >= 0 ? start : Math.Max(0, areas.FindIndex(area => area.Room is { IsSecret: false }));
        HashSet<int> reached = [start];
        Queue<int> next = new([start]);

        while (next.TryDequeue(out int current))
        {
            for (int other = 0; other < areas.Count; other++)
            {
                if ((current == start || areas[current].LeadsTo(areas[other]))
                    && (neighbors.Contains((current, other)) || neighbors.Contains((other, current))) && reached.Add(other))
                {
                    next.Enqueue(other);
                }
            }
        }

        return reached.Count == areas.Count;
    }

    /// <summary>
    /// Whether a room that can have the way into the map has an outside wall with a place for a door. Without any room
    /// that is meant for it, any one that is not secret can.
    /// </summary>
    /// <param name="blocked">Squares that the door cannot lead to.</param>
    public bool HasPlaceForEntrance(TypeRules rules, HashSet<Point>? blocked = null)
    {
        // A virtual room counts as outside. Whatever goes in it later must leave a place.
        _outside ??= GetOutside([.. Built, .. Solid]);
        bool hasEntrance = Rooms.Keys.Any(room => rules.GetRoom(room.Purpose).HasEntrance);

        return Rooms
            .Where(pair => hasEntrance ? rules.GetRoom(pair.Key.Purpose).HasEntrance : !pair.Key.IsSecret)
            .Any(pair => GetPlacesForDoors(pair.Value.Floor, _outside.Contains)
                .Any(place => !(blocked?.Contains(place.Near) ?? false)));
    }

    /// <summary>
    /// Whether these stairs and ladders can be on the floor together. No door leads onto them, nobody has to cross them
    /// to get anywhere, and there is as much space to stand on as the stairs take.
    /// </summary>
    /// <param name="needsEntrance">Whether the way into the map is on this floor.</param>
    public bool CanHold(TypeRules rules, List<Rectangle> links, bool needsEntrance)
    {
        HashSet<Point> blocked = GetSquares(links);

        foreach (HashSet<Point> floor in GetAreas(rules).Select(area => area.Floor).Where(floor => floor.Overlaps(blocked)))
        {
            HashSet<Point> free = [.. floor.Except(blocked)];

            int stairs = links.Where(link => link.Width * link.Height > 1 && floor.Contains(link.Location))
                .Sum(link => link.Width * link.Height);

            if (free.Count < stairs || GetPieces(free).Count != 1 || links.Exists(link => floor.Contains(link.Location)
                && !GetSquares([link]).Any(square => Directions.Any(step => free.Contains(square + step)))))
            {
                return false;
            }
        }

        return CanReachAllRooms(rules, blocked) && (!needsEntrance || HasPlaceForEntrance(rules, blocked));
    }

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

    /// <summary>The squares of a room that are not its walls.</summary>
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

    /// <summary>The rooms, hallways and corridors.</summary>
    public List<Area> GetAreas(TypeRules rules) => _areas ??=
    [
        .. Rooms.Select(pair => new Area(pair.Key, rules.IsOpen(pair.Key, Rooms.Keys), pair.Value.Floor)),
        .. Hallways.Concat(Corridors).Select(passage => new Area(null, true, passage.Squares))
    ];

    /// <summary>Every place for a door between two areas, listed once.</summary>
    private static List<DoorPlace> FindDoorPlaces(List<Area> areas)
    {
        Dictionary<Point, int> areaOf = [];

        for (int index = 0; index < areas.Count; index++)
        {
            foreach (Point square in areas[index].Floor)
            {
                areaOf[square] = index;
            }
        }

        return
        [
            .. from first in Enumerable.Range(0, areas.Count)
               from place in GetPlacesForDoors(areas[first].Floor, far => areaOf.GetValueOrDefault(far) > first)
               select new DoorPlace(first, areaOf[place.Far], place.Near, place.Far)
        ];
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
