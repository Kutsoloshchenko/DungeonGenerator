using System.Drawing;

namespace DungeonGenerator;

/// <summary>Something that can have doors: a room, a hallway, a corridor, or everything outside.</summary>
/// <param name="Kind">What a door to it leads to.</param>
/// <param name="Doors">The kinds of door it allows. Empty for a corridor, because each room decides about its door.</param>
/// <param name="Squares">Every square of it, walls included.</param>
/// <param name="Connections">The doors it has in the plan.</param>
internal sealed record DoorArea(
    ConnectionTarget Kind, PlannedRoom? Room, bool IsOpen, List<string> Doors, HashSet<Point> Squares,
    List<PlannedConnection> Connections)
    : Area(Room, IsOpen, Squares)
{
    /// <summary>Whether this is a small hallway for stairs or a ladder.</summary>
    public bool IsLanding { get; init; }
}

/// <summary>
/// Rolls the doors of one floor. A door has a square in each of the two rooms it links, side by side. Stairs have to be in
/// the plan before, and every room needs its own walls.
/// </summary>
internal sealed class DoorPlanner(MapPlan plan, int floor, TypeRules rules, SeededRandom random)
{
    /// <summary>A place for a door.</summary>
    /// <param name="Near">Its squares in the first room.</param>
    /// <param name="Far">Its squares on the other side.</param>
    private sealed record DoorSpot(List<Point> Near, List<Point> Far, DoorSpotQuality Quality);


    /// <summary>Doors never lead onto stairs or a ladder.</summary>
    private readonly HashSet<Point> _stairs = [.. plan.GetStairsSquares(floor)];

    /// <summary>The directions that already have a door outside. The next one is on another side of the house.</summary>
    private readonly HashSet<Size> _waysOutside = [];

    public SeededRandom Random => random;

    /// <summary>Everything on the floor that can have a door.</summary>
    public List<DoorArea> Areas { get; } =
    [
        .. plan.Rooms.Where(room => room.Floor == floor).Select(room =>
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            List<string> doors = rule.Doors.Count > 0 ? rule.Doors : rules.Doors;
            bool isOpen = rules.IsOpen(room, plan.Rooms.Where(other => other.Floor == floor), plan.HasHallway(floor));
            return new DoorArea(ConnectionTarget.Room, room, isOpen, doors, room.Squares, room.Connections);
        }),
        .. plan.Hallways.Where(hallway => hallway.Floor == floor).Select(hallway =>
        {
            List<string> doors = rules.Hallway.Doors.Count > 0 ? rules.Hallway.Doors : rules.Doors;
            return new DoorArea(ConnectionTarget.Hallway, null, true, doors, hallway.Squares, hallway.Connections)
            {
                IsLanding = hallway.IsLanding
            };
        }),
        .. plan.Corridors.Where(corridor => corridor.Floor == floor)
            .Select(corridor => new DoorArea(ConnectionTarget.Corridor, null, true, [], corridor.Squares, corridor.Connections))
    ];

    public bool AreNeighbors(DoorArea first, DoorArea second) => GetSpots(first, second, 1).Count > 0;

    /// <summary>Whether there is a place for a door that is not beside another one.</summary>
    public bool HasFreePlace(DoorArea first, DoorArea second) => HasFreePlace(first, second, 1);

    private bool HasFreePlace(DoorArea first, DoorArea second, int length) =>
        GetSpots(first, second, length).Exists(IsFree);

    private static bool IsFree(DoorSpot spot) =>
        spot.Quality is DoorSpotQuality.Good or DoorSpotQuality.BesideStairs or DoorSpotQuality.InCorner;

    /// <summary>Adds a door between two neighbors. Both list their own squares of it.</summary>
    /// <param name="kinds">The kinds of door to roll from.</param>
    public void Add(DoorArea first, DoorArea second, List<string> kinds)
    {
        (string door, DoorSpot spot) = PlaceDoor(kinds, first, second);
        AddConnection(first, second, spot.Near);
        AddConnection(second, first, spot.Far);

        if (second.Kind == ConnectionTarget.Outside)
        {
            _waysOutside.Add(new Size(spot.Far[0]) - new Size(spot.Near[0]));
        }

        void AddConnection(DoorArea from, DoorArea to, List<Point> squares) => from.Connections.Add(new PlannedConnection
        {
            Door = door,
            Squares = squares,
            LeadsTo = to.Kind,
            RoomId = to.Room?.Id
        });
    }

    /// <summary>
    /// Adds the way into the map if the floor has no door that leads outside. It goes in a room with HasEntrance if
    /// possible, then in another open room, then in the hallway, and then in a dead end.
    /// </summary>
    public void AddWayIn(List<string> warnings)
    {
        if (Areas.Exists(HasWayIn))
        {
            return;
        }

        DoorArea outside = MakeOutside();
        List<DoorArea> entrances = Areas
            .Where(area => area.Kind != ConnectionTarget.Corridor && !area.IsSecret && AreNeighbors(area, outside))
            .GroupBy(area => HasEntrance(area) ? 0 : !area.IsOpen ? 3 : area.Room is null ? 2 : 1)
            .MinBy(group => group.Key)?.ToList()
            ?? throw new InvalidOperationException($"There is no place for the way into the map on floor {floor}.");

        DoorArea entrance = random.Pick(entrances);
        Add(entrance, outside, rules.Doors);

        if (!HasEntrance(entrance))
        {
            warnings.Add($"No room with HasEntrance can have the way in on floor {floor}, so {entrance.Room?.Purpose ?? "the hallway"} got it.");
        }

        bool HasEntrance(DoorArea area) => area.Room is { } room && rules.GetRoom(room.Purpose).HasEntrance;
    }

    /// <summary>
    /// Adds more ways in, such as a back door. Each is in a room or hallway that allows it and has none yet, and on another
    /// side than the others. Places where one of the type's doors fits go first. A small hallway for stairs never gets one, because
    /// then nobody would have to cross the house to get to the stairs.
    /// </summary>
    public void AddExtraWaysIn(List<string> warnings)
    {
        int min = rules.ExtraEntrances.Min ?? 0;
        int count = random.NextInt(min, rules.ExtraEntrances.Max ?? min);
        DoorArea outside = MakeOutside();

        for (int added = 0; added < count; added++)
        {
            List<DoorArea> places = Areas
                .Where(area => CanHaveExtra(area) && !HasWayIn(area) && HasFreePlace(area, outside))
                .ToList();

            if (places.Count == 0)
            {
                if (added < min)
                {
                    warnings.Add($"Floor {floor} has {added} instead of {min} extra ways in, because there is no place for more.");
                }

                return;
            }

            List<DoorArea> wide = places
                .Where(area => rules.Doors.Exists(door => HasFreePlace(area, outside, GetLength(door)))).ToList();
            Add(random.Pick(wide.Count > 0 ? wide : places), outside, rules.Doors);
        }

        bool CanHaveExtra(DoorArea area) => area.Kind != ConnectionTarget.Corridor && !area.IsLanding
            && (area.Room is { } room ? rules.GetRoom(room.Purpose) : rules.Hallway).CanHaveExtraEntrance;
    }

    /// <summary>Adds the exit to the next location. The floor is a hidden one, so it only has a secret room.</summary>
    public void AddSecretExit() => Add(Areas.Single(), MakeOutside(), ["secret_exit"]);

    private DoorArea MakeOutside() => new(ConnectionTarget.Outside, null, true, [], GetOutside(), []);

    private static bool HasWayIn(DoorArea area) => area.Connections.Exists(door => door.LeadsTo == ConnectionTarget.Outside);

    public void MarkOutsideWalls()
    {
        HashSet<Point> outside = GetOutside();

        // Windows would give a secret room away.
        foreach (PlannedRoom room in plan.Rooms.Where(room => room.Floor == floor && !room.IsSecret))
        {
            room.OutsideWalls = GetOutsideWalls(room.WallSquares, room.Connections);
        }

        foreach (PlannedCorridor hallway in plan.Hallways.Where(hallway => hallway.Floor == floor))
        {
            hallway.OutsideWalls = GetOutsideWalls(hallway.WallSquares, hallway.Connections);
        }

        List<Point> GetOutsideWalls(HashSet<Point> walls, List<PlannedConnection> doors) =>
            [.. SquareGeometry.GetBeside(walls, outside).Except(doors.SelectMany(door => door.Squares))];
    }

    /// <summary>The empty squares around everything on the floor.</summary>
    private HashSet<Point> GetOutside() => SquareGeometry.GetOutside(plan.GetUsedSquares(floor));

    /// <summary>
    /// Rolls the kind of a door and its place. A kind that is too long for the wall is not used. A corner is only used if
    /// that kind has no other place.
    /// </summary>
    private (string Door, DoorSpot Spot) PlaceDoor(List<string> kinds, DoorArea first, DoorArea second)
    {
        List<string> left = [.. kinds];

        while (left.Count > 0)
        {
            string kind = random.Pick(left);
            left.Remove(kind);
            List<DoorSpot> spots = GetSpots(first, second, GetLength(kind)).Where(IsFree).ToList();

            if (spots.Count > 0)
            {
                return (kind, PickBest(spots));
            }
        }

        return (kinds.Find(kind => GetLength(kind) == 1) ?? "door", PickBest(GetSpots(first, second, 1)));

        DoorSpot PickBest(List<DoorSpot> spots) => random.Pick(spots.GroupBy(spot => spot.Quality).MinBy(group => group.Key)!.ToList());
    }

    /// <summary>The places in the wall between two neighbors where a door of this length fits.</summary>
    private List<DoorSpot> GetSpots(DoorArea first, DoorArea second, int length)
    {
        HashSet<Point> doors = [.. Areas.SelectMany(area => area.Connections).SelectMany(door => door.Squares)];
        List<DoorSpot> spots = [];
        List<Size> steps = SquareGeometry.Directions
            .Where(step => second.Kind != ConnectionTarget.Outside || !_waysOutside.Contains(step)).ToList();

        // Sorted, because the order of a set is not promised to stay the same.
        foreach (Point start in first.Squares.OrderBy(square => square.Y).ThenBy(square => square.X))
        {
            foreach (Size step in steps.Where(step => second.Squares.Contains(start + step)))
            {
                Size along = new(Math.Abs(step.Height), Math.Abs(step.Width));
                List<Point> near = Enumerable.Range(0, length).Select(index => start + along * index).ToList();
                List<Point> far = near.Select(square => square + step).ToList();

                if (near.TrueForAll(square => first.Squares.Contains(square) && !_stairs.Contains(square))
                    && far.TrueForAll(square => second.Squares.Contains(square) && !_stairs.Contains(square)))
                {
                    spots.Add(new DoorSpot(near, far, GetQuality(near, far)));
                }
            }
        }

        return spots;

        DoorSpotQuality GetQuality(List<Point> near, List<Point> far)
        {
            if (near.Concat(far).Any(doors.Contains))
            {
                return DoorSpotQuality.OnDoor;
            }

            if (SquareGeometry.GetBeside(near.Concat(far), doors).Any())
            {
                return DoorSpotQuality.BesideDoor;
            }

            if (near.Exists(square => SquareGeometry.IsCorner(first.Squares, square))
                || far.Exists(square => SquareGeometry.IsCorner(second.Squares, square)))
            {
                return DoorSpotQuality.InCorner;
            }

            return SquareGeometry.GetBeside(near.Concat(far), _stairs).Any() ? DoorSpotQuality.BesideStairs : DoorSpotQuality.Good;
        }
    }

    /// <summary>How many wall squares a door takes up on each side.</summary>
    private static int GetLength(string door) => door switch
    {
        "double_door" => 2,
        "gate" => 4,
        _ => 1
    };
}
