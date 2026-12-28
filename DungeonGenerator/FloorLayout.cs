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
    private HashSet<Point>? _outside;

    public PlannedCorridor? Hallway { get; init; }

    /// <summary>The corridors in the order they were cut, so each one ends at an earlier one.</summary>
    public List<PlannedCorridor> Corridors { get; init; } = [];

    /// <summary>The paddings made of the extra space of rooms. The others are still rooms here.</summary>
    public List<Rectangle> Paddings { get; init; } = [];

    /// <summary>The squares of the hallway and all corridors, without their walls.</summary>
    private IEnumerable<Point> Passages =>
        Corridors.SelectMany(corridor => corridor.Squares).Concat(Hallway?.Squares ?? []);

    /// <summary>The same floor with less space for a room, and a padding in the rest of it.</summary>
    public FloorLayout Replace(PlannedRoom room, RoomPlace place, Rectangle padding) =>
        new(new Dictionary<PlannedRoom, RoomPlace>(Rooms) { [room] = place })
        {
            Hallway = Hallway, Corridors = Corridors, Paddings = [.. Paddings, padding]
        };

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
        _outside ??= GetOutside(Rooms.Values.SelectMany(place => place.Squares), Paddings, Passages);
        bool hasEntrance = Rooms.Keys.Any(room => rules.GetRoom(room.Purpose).HasEntrance);

        return Rooms
            .Where(pair => hasEntrance ? rules.GetRoom(pair.Key.Purpose).HasEntrance : !pair.Key.IsSecret)
            .Any(pair => GetPlacesForDoors(pair.Value.Floor, _outside.Contains)
                .Any(place => !(blocked?.Contains(place.Near) ?? false)));
    }

    /// <summary>
    /// Whether these stairs and ladders can be on the floor together. No door leads onto them, and nobody has to
    /// cross them to get anywhere.
    /// </summary>
    /// <param name="needsEntrance">Whether the way into the map is on this floor.</param>
    public bool CanHold(TypeRules rules, List<Rectangle> links, bool needsEntrance)
    {
        HashSet<Point> blocked = GetSquares(links);

        foreach (HashSet<Point> floor in GetAreas(rules).Select(area => area.Floor).Where(floor => floor.Overlaps(blocked)))
        {
            HashSet<Point> free = [.. floor.Except(blocked)];

            if (!IsInOnePiece(free) || links.Exists(link => floor.Contains(link.Location)
                && !GetSquares([link]).Any(square => Directions.Any(step => free.Contains(square + step)))))
            {
                return false;
            }
        }

        return CanReachAllRooms(rules, blocked) && (!needsEntrance || HasPlaceForEntrance(rules, blocked));
    }

    /// <summary>The empty squares around a floor with these rooms, paddings and passages.</summary>
    /// <param name="rooms">The squares of all rooms, walls included.</param>
    /// <param name="passages">The squares of all hallways and corridors, without their walls.</param>
    public static HashSet<Point> GetOutside(IEnumerable<Point> rooms, List<Rectangle> paddings, IEnumerable<Point> passages) =>
        GetOutside([.. rooms, .. GetSquares(paddings), .. passages.SelectMany(GetSquaresAround)]);

    /// <summary>
    /// The empty squares around a floor. Closed gaps between rooms and corridors do not count, because a way
    /// into the map must not lead there.
    /// </summary>
    /// <param name="used">Every square of the floor, walls included.</param>
    public static HashSet<Point> GetOutside(HashSet<Point> used)
    {
        Rectangle area = Rectangle.Inflate(GetBounds(used), 1, 1);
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

    /// <summary>The squares where stairs can go: open rooms, the hallway and corridors, or any room if there are none.</summary>
    /// <param name="inAnyRoom">Whether dead ends count too.</param>
    public HashSet<Point> GetPlacesForStairs(TypeRules rules, bool inAnyRoom)
    {
        // Secret rooms never have stairs, unless there is nothing else on the floor.
        List<KeyValuePair<PlannedRoom, RoomPlace>> rooms = Rooms.Where(pair => !pair.Key.IsSecret).ToList();
        rooms = rooms.Count > 0 ? rooms : [.. Rooms];

        HashSet<Point> open =
        [
            .. rooms.Where(pair => inAnyRoom || rules.GetRoom(pair.Key.Purpose).PassThrough)
                .SelectMany(pair => pair.Value.Floor),
            .. Passages
        ];
        return open.Count > 0 ? open : [.. rooms.SelectMany(pair => pair.Value.Floor)];
    }

    /// <summary>How many squares the sides of all rooms are longer than their ranges allow.</summary>
    public int GetExcess(TypeRules rules) =>
        Rooms.Sum(pair => RoomPiece.GetExcess(rules.GetRoom(pair.Key.Purpose), pair.Value.Bounds.Size));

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

    /// <summary>The rooms, and the hallway or landing.</summary>
    private List<Area> GetAreas(TypeRules rules) => _areas ??=
    [
        .. Rooms.Select(pair => new Area(pair.Key, rules.IsOpen(pair.Key, Rooms.Keys, Hallway is not null), pair.Value.Floor)),
        .. Hallway is null ? [] : new[] { new Area(null, true, Hallway.Squares) }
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

    private static bool IsInOnePiece(HashSet<Point> squares)
    {
        HashSet<Point> reached = [.. squares.Take(1)];
        Queue<Point> next = new(reached);

        while (next.TryDequeue(out Point square))
        {
            foreach (Point other in Directions.Select(step => square + step).Where(squares.Contains).Where(reached.Add))
            {
                next.Enqueue(other);
            }
        }

        return squares.Count > 0 && reached.Count == squares.Count;
    }
}
