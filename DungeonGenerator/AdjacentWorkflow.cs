using System.Drawing;

namespace DungeonGenerator;

/// <summary>Floors where rooms share walls, and dead ends are reached through open rooms, a hall or a hallway.</summary>
internal sealed class AdjacentWorkflow(long seed, GenerationSettings settings, TypeRules rules) : FloorWorkflow
{
    public override FloorShape FloorShape => settings.FloorShape;

    public override FloorSplitter Splitter { get; } = new AdjacentSplitter(rules);

    // Neighbors share a wall, so each room only adds one of its two walls in each direction.
    [Obsolete(OldWorkflow.Message)]
    public override int UncountedWalls => 1;

    [Obsolete(OldWorkflow.Message)]
    public override int PlanMapArea(SeededRandom random, List<PlannedRoom> rooms) =>
        SizePlanner.DivideRoundingUp(
            GetFloorArea(rooms) * 100, FloorOutline.GetCoveredPercent(settings.FloorShape));

    [Obsolete(OldWorkflow.Message)]
    public override int GetFloorArea(List<PlannedRoom> rooms) => GetTotalArea(rooms, -1);

    [Obsolete(OldWorkflow.Message)]
    public override int GetNarrowest(List<PlannedRoom> rooms) =>
        rooms.Max(room => rules.GetRoom(room.Purpose).ShortSide.Min!.Value);

    [Obsolete(OldWorkflow.Message)]
    public override FloorCuts? PrepareFloor(RoomPool pool, int floor)
    {
        int? hallwayWidth = AddWayThrough(pool, floor);

        if (hallwayWidth is null)
        {
            return IsBlocked(pool, floor) ? null : new FloorCuts(MakeCut(null, false), [MakeCut(null, true)]);
        }

        return new FloorCuts(MakeCut(hallwayWidth, false), [MakeCut(rules.HallwayWidth.Min ?? 1, true)]);

        FloorCut MakeCut(int? width, bool isCompact) => (random, rooms, spaces) =>
            AdjacentCutter.Cut(random, rules, rooms, spaces, width, isCompact);
    }

    public override void AddDoors(DoorPlanner doors)
    {
        List<Area> areas = doors.Areas;
        List<Area> open = areas.Where(area => area.IsOpen).ToList();

        // Neighbors without a door between them. Doors of different pairs are never next to each other, because
        // there is always the end of another wall between them. So one door per pair needs no check for that.
        List<(Area First, Area Second)> neighbors =
        [
            .. from first in areas
               from second in areas.Skip(areas.IndexOf(first) + 1)
               where DoorPlanner.AreNeighbors(first, second)
               select (first, second)
        ];

        // Connect the open rooms one by one, each to a room that is already connected.
        List<Area> connected = [.. open.Take(1)];

        while (connected.Count < open.Count)
        {
            (Area first, Area second) = AddDoorToOne(neighbors.Where(pair =>
                pair.First.IsOpen && pair.Second.IsOpen
                && connected.Contains(pair.First) != connected.Contains(pair.Second)));
            connected.Add(connected.Contains(first) ? second : first);
        }

        // A dead end that is alone on its floor needs no door.
        foreach (Area deadEnd in areas.Where(area => !area.IsOpen && areas.Count > 1))
        {
            AddDoorToOne(neighbors.Where(pair =>
                (pair.First == deadEnd && CanLeadTo(pair.Second)) || (pair.Second == deadEnd && CanLeadTo(pair.First))));

            // A secret door does not count as the door of a dead end, so a secret room can also be behind one.
            bool CanLeadTo(Area other) => other.IsOpen || (deadEnd.IsSecret && !other.IsSecret);
        }

        // Extra doors, so there can be loops.
        foreach ((Area first, Area second) in neighbors)
        {
            if (first is { IsOpen: true, Room: not null } && second is { IsOpen: true, Room: not null }
                && doors.Random.NextInt(0, 1) == 0)
            {
                doors.Add(first, second, GetKinds(first, second));
            }
        }

        (Area First, Area Second) AddDoorToOne(IEnumerable<(Area First, Area Second)> options)
        {
            (Area First, Area Second) pair = doors.Random.Pick(options.ToList());
            doors.Add(pair.First, pair.Second, GetKinds(pair.First, pair.Second));
            neighbors.Remove(pair);
            return pair;
        }
    }

    // Round and Cave would leave gaps between rooms that share walls.
    protected override bool CanHave(RoomShape shape) => shape is RoomShape.Rectangle or RoomShape.LShape;

    /// <summary>A secret room or a dead end decides about its door. Two open rooms use what both allow.</summary>
    private List<string> GetKinds(Area first, Area second)
    {
        if (first.IsSecret || second.IsSecret)
        {
            return first.IsSecret ? first.Doors : second.Doors;
        }

        if (first.IsOpen != second.IsOpen)
        {
            return first.IsOpen ? second.Doors : first.Doors;
        }

        List<string> shared = first.Doors.Intersect(second.Doors).ToList();
        return shared.Count > 0 ? shared : rules.Doors;
    }

    public override List<FloorShape> GetFloorShapes() => rules.FloorShapes.Count > 0
        ? rules.FloorShapes
        : [FloorShape.Rectangle, FloorShape.LShape, FloorShape.TShape, FloorShape.UShape];

    [Obsolete(OldWorkflow.Message)]
    public override void ChooseFloorShape(List<PlannedRoom> onLargestFloor)
    {
        int openRooms = onLargestFloor.Count(room => rules.GetRoom(room.Purpose).PassThrough);

        if (settings.FloorShape != FloorShape.None)
        {
            int needed = FloorOutline.GetOpenRoomsNeeded(settings.FloorShape);

            if (openRooms < needed)
            {
                throw new ArgumentException(
                    $"{settings.FloorShape} needs {needed} rooms with PassThrough "
                    + $"on floor {settings.LargestFloorLevel}, but it has {openRooms}.");
            }

            return;
        }

        // Rectangle is always possible, so it is used if nothing else is.
        List<FloorShape> shapes = GetFloorShapes().Where(shape => openRooms >= FloorOutline.GetOpenRoomsNeeded(shape)).ToList();

        settings.FloorShape = shapes.Count > 0
            ? SeededRandom.ForStage(seed, GenerationStage.FloorShape).Pick(shapes)
            : FloorShape.Rectangle;
    }

    /// <summary>Makes sure the rooms can be reached, with a hallway or by turning an optional room into a hall.</summary>
    /// <returns>The width of the hallway. Null if the floor does not get one.</returns>
    [Obsolete(OldWorkflow.Message)]
    private int? AddWayThrough(RoomPool pool, int floor)
    {
        List<PlannedRoom> rooms = pool.GetRooms(floor);
        bool hasHall = rooms.Any(room => rules.GetRoom(room.Purpose).IsHall);

        if (!IsBlocked(pool, floor) && (hasHall || !(rooms.Count >= rules.MinRoomsForHallway)))
        {
            return null;
        }

        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Hallways, floor);
        int? width = rules.HallwayWidth is { Min: null, Max: null }
            ? null
            : random.NextInt(rules.HallwayWidth.Min ?? 1, rules.HallwayWidth.Max ?? rules.HallwayWidth.Min!.Value);

        if (rules.PreferHallways && width is not null)
        {
            return width;
        }

        return TryAddHall(random, pool, floor) ? null : width;
    }

    [Obsolete(OldWorkflow.Message)]
    private bool TryAddHall(SeededRandom random, RoomPool pool, int floor)
    {
        List<RoomRules> halls = rules.Rooms
            .Where(rule => rule is { IsHall: true, IsSecret: false } && pool.HasPlace(rule, floor))
            .Where(rule => !(pool.Rooms.Count(room => room.Purpose == rule.Purpose) >= rule.Count.Max))
            .ToList();
        List<PlannedRoom> optional = pool.GetRooms(floor).Where(pool.CanSpare).ToList();

        if (optional.Count == 0)
        {
            optional = pool.Rooms.Where(room => pool.NotBuilt.Contains(room.Floor) && pool.CanSpare(room)).ToList();
        }

        if (halls.Count == 0 || optional.Count == 0)
        {
            return false;
        }

        PlannedRoom hall = random.Pick(optional);
        pool.Replace(hall, random.Pick(halls).Purpose, floor);
        return true;
    }

    /// <summary>Whether a floor has several dead ends and nothing to reach them through.</summary>
    [Obsolete(OldWorkflow.Message)]
    private bool IsBlocked(RoomPool pool, int floor)
    {
        List<PlannedRoom> rooms = pool.GetRooms(floor);
        return rooms.Count > 1 && !rooms.Any(room => rules.GetRoom(room.Purpose).PassThrough);
    }
}
