using System.Drawing;

namespace DungeonGenerator;

/// <summary>A room, a hallway or a corridor that can have doors.</summary>
/// <param name="Kind">What a door to it leads to.</param>
/// <param name="Doors">The kinds of door it allows. Empty for a corridor, because each room decides about its door.</param>
/// <param name="Floor">The squares inside its walls. Not those with stairs or a ladder if doors have to stay away from them.</param>
/// <param name="Connections">The doors it has in the plan.</param>
internal sealed record DoorArea(
    ConnectionTarget Kind, PlannedRoom? Room, bool IsOpen, List<string> Doors, HashSet<Point> Floor,
    List<PlannedConnection> Connections)
    : Area(Room, IsOpen, Floor);

/// <summary>Rolls the doors of one floor and puts them in its walls. Stairs have to be in the plan before.</summary>
/// <param name="keepsStairsFree">Whether no door can lead onto stairs or a ladder.</param>
internal sealed class DoorPlanner(MapPlan plan, int floor, TypeRules rules, SeededRandom random, bool keepsStairsFree)
{
    /// <summary>A place for a door.</summary>
    /// <param name="InFront">The squares on both sides of it.</param>
    private sealed record DoorSpot(List<Point> Squares, List<Point> InFront);

    public SeededRandom Random => random;

    /// <summary>Everything on the floor that can have a door.</summary>
    public List<DoorArea> Areas { get; } =
    [
        .. plan.Rooms.Where(room => room.Floor == floor).Select(room =>
        {
            RoomRules rule = rules.GetRoom(room.Purpose);
            List<string> doors = rule.Doors.Count > 0 ? rule.Doors : rules.Doors;
            bool isOpen = rules.IsOpen(room, plan.Rooms.Where(other => other.Floor == floor));
            return new DoorArea(ConnectionTarget.Room, room, isOpen, doors,
                GetFree(plan, floor, SquareGeometry.GetFloor(room.Squares), keepsStairsFree), room.Connections);
        }),
        .. plan.Hallways.Where(hallway => hallway.Floor == floor).Select(hallway =>
        {
            List<string> doors = rules.HallwayDoors.Count > 0 ? rules.HallwayDoors : rules.Doors;
            return new DoorArea(ConnectionTarget.Hallway, null, true, doors,
                GetFree(plan, floor, hallway.Squares, keepsStairsFree), hallway.Connections);
        }),
        .. plan.Corridors.Where(corridor => corridor.Floor == floor)
            .Select(corridor => new DoorArea(ConnectionTarget.Corridor, null, true, [], corridor.Squares, corridor.Connections))
    ];

    private static HashSet<Point> GetFree(MapPlan plan, int floor, HashSet<Point> squares, bool keepsStairsFree) => keepsStairsFree
        ? [.. squares.Except(plan.Stairs.Where(stairs => stairs.Floor == floor).SelectMany(stairs => stairs.Squares))]
        : squares;

    public static bool AreNeighbors(DoorArea first, DoorArea second) =>
        SquareGeometry.GetPlacesForDoors(first.Floor, second.Floor.Contains).Any();

    /// <summary>Adds a door between two neighbors. Both list it.</summary>
    /// <param name="kinds">The kinds of door to roll from.</param>
    public void Add(DoorArea first, DoorArea second, List<string> kinds)
    {
        (string door, List<Point> squares) = PlaceDoor(kinds, first.Floor, second.Floor.Contains);
        AddConnection(first, second);
        AddConnection(second, first);

        void AddConnection(DoorArea from, DoorArea to) => from.Connections.Add(new PlannedConnection
        {
            Door = door,
            Squares = [.. squares],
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
        if (Areas.Exists(area => area.Connections.Exists(door => door.LeadsTo == ConnectionTarget.Outside)))
        {
            return;
        }

        // The door never opens onto stairs or a ladder, also on floors where other doors can.
        HashSet<Point> outside = GetOutside();
        List<DoorArea> entrances = Areas
            .Where(area => area.Kind != ConnectionTarget.Corridor && !area.IsSecret)
            .Select(area => area with { Floor = GetFree(plan, floor, area.Floor, keepsStairsFree: true) })
            .Where(area => SquareGeometry.GetPlacesForDoors(area.Floor, outside.Contains).Any())
            .GroupBy(area => HasEntrance(area) ? 0 : !area.IsOpen ? 3 : area.Room is null ? 2 : 1)
            .MinBy(group => group.Key)?.ToList()
            ?? throw new InvalidOperationException($"There is no place for the way into the map on floor {floor}.");

        DoorArea entrance = random.Pick(entrances);
        (string door, List<Point> squares) = PlaceDoor(rules.Doors, entrance.Floor, outside.Contains);
        entrance.Connections.Add(new PlannedConnection
        {
            Door = door, Squares = squares, LeadsTo = ConnectionTarget.Outside
        });

        if (!HasEntrance(entrance))
        {
            warnings.Add($"No room with HasEntrance can have the way in on floor {floor}, so {entrance.Room?.Purpose ?? "the hallway"} got it.");
        }

        bool HasEntrance(DoorArea area) => area.Room is { } room && rules.GetRoom(room.Purpose).HasEntrance;
    }

    public void MarkOutsideWalls()
    {
        HashSet<Point> outside = GetOutside();

        // Windows would give a secret room away.
        foreach (PlannedRoom room in plan.Rooms.Where(room => room.Floor == floor && !room.IsSecret))
        {
            room.OutsideWalls = GetOutsideWalls(SquareGeometry.GetFloor(room.Squares), room.Connections);
        }

        foreach (PlannedCorridor hallway in plan.Hallways.Where(hallway => hallway.Floor == floor))
        {
            hallway.OutsideWalls = GetOutsideWalls(hallway.Squares, hallway.Connections);
        }

        List<Point> GetOutsideWalls(HashSet<Point> inside, List<PlannedConnection> doors) =>
            GetDoorSpots(inside, outside.Contains, 1).SelectMany(spot => spot.Squares)
                .Except(doors.SelectMany(door => door.Squares)).ToList();
    }

    /// <summary>The empty squares around everything on the floor.</summary>
    private HashSet<Point> GetOutside() => SquareGeometry.GetOutside(SquareGeometry.GetUsed(
        plan.Rooms.Where(room => room.Floor == floor).SelectMany(room => room.Squares)
            .Concat(plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares)),
        plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList(),
        plan.Hallways.Concat(plan.Corridors).Where(passage => passage.Floor == floor).SelectMany(passage => passage.Squares)));

    /// <summary>Rolls the kind of a door and its place. A kind that is too long for the wall is not used.</summary>
    private (string Door, List<Point> Squares) PlaceDoor(
        List<string> kinds, HashSet<Point> inside, Func<Point, bool> isOtherSide)
    {
        List<string> left = [.. kinds];

        while (left.Count > 0)
        {
            string kind = random.Pick(left);
            left.Remove(kind);

            if (GetDoorSpots(inside, isOtherSide, GetLength(kind)) is { Count: > 0 } spots)
            {
                return (kind, PickSpot(spots));
            }
        }

        return ("door", PickSpot(GetDoorSpots(inside, isOtherSide, 1)));

        // The squares in front of a door stay empty, so stairs only go there if there is no other way.
        List<Point> PickSpot(List<DoorSpot> spots)
        {
            HashSet<Point> stairs =
                [.. plan.Stairs.Where(stairs => stairs.Floor == floor).SelectMany(stairs => stairs.Squares)];
            List<DoorSpot> free = spots.Where(spot => !spot.InFront.Any(stairs.Contains)).ToList();
            return random.Pick(free.Count > 0 ? free : spots).Squares;
        }
    }

    /// <summary>The places in the walls of a room where a door of this length leads to the other side.</summary>
    private static List<DoorSpot> GetDoorSpots(HashSet<Point> inside, Func<Point, bool> isOtherSide, int length)
    {
        List<DoorSpot> spots = [];
        List<(Point Near, Size Step, Point Far)> places = SquareGeometry
            .GetPlacesForDoors(inside.OrderBy(square => square.Y).ThenBy(square => square.X), isOtherSide)
            .ToList();

        foreach ((Point first, Size step, _) in places)
        {
            // A longer door takes the next places along the wall too.
            Size along = new(Math.Abs(step.Height), Math.Abs(step.Width));
            List<(Point Near, Size Step, Point Far)> taken = Enumerable.Range(0, length)
                .Select(index => first + along * index)
                .Select(near => (near, step, near + step + step))
                .ToList();

            if (taken.TrueForAll(places.Contains))
            {
                spots.Add(new DoorSpot(
                    taken.Select(place => place.Near + step).ToList(),
                    [.. taken.Select(place => place.Near), .. taken.Select(place => place.Far)]));
            }
        }

        return spots;
    }

    /// <summary>How many wall squares a door takes up.</summary>
    private static int GetLength(string door) => door switch
    {
        "double_door" => 2,
        "gate" => 4,
        _ => 1
    };
}
