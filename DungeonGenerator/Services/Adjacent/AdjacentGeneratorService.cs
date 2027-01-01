using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Makes floors where rooms share walls, and dead ends are reached through open rooms, a hall or a hallway. Everything
/// that makes them starts here. The members are in the order of the steps:
/// <list type="number">
/// <item>Say which shapes the largest floor and the rooms can have: <see cref="GetFloorShapes"/>.</item>
/// <item>Make sure that dead ends do not block the way: <see cref="AddHall"/>.</item>
/// <item>Cut the floor into rooms at their smallest: <see cref="Splitter"/>. It also limits the size of each room. The
/// space that no room may take is a virtual room.</item>
/// <item>Let the rooms grow while the floor shrinks: <see cref="Grow"/>.</item>
/// <item>Put the finished floor over the one next to it, with stairs or a ladder: <see cref="Link"/>.</item>
/// <item>Put decoys in the virtual rooms: <see cref="FillVirtualRooms"/>.</item>
/// <item>Cut off the rest, or make it solid wall: <see cref="CutOffVirtualRooms"/>.</item>
/// <item>Add the doors: <see cref="AddDoors"/>.</item>
/// </list>
/// Between these steps, <see cref="MapPlannerService"/> does what concerns all floors of a map, also those with
/// corridors: putting rooms on floors, and going through the floors from the largest one outward.
/// </summary>
internal sealed class AdjacentGeneratorService(long seed, TypeRules rules) : FloorGeneratorService
{
    private readonly AdjacentSplitter _splitter = new(rules);

    public override bool SharesWalls => true;

    public override List<FloorShape> GetFloorShapes() => rules.FloorShapes.Count > 0
        ? rules.FloorShapes
        : [FloorShape.Rectangle, FloorShape.LShape, FloorShape.TShape, FloorShape.UShape];

    // Round and Cave would leave gaps between rooms that share walls.
    protected override bool CanHave(RoomShape shape) => shape is RoomShape.Rectangle or RoomShape.LShape;

    /// <summary>
    /// Turns an optional room into a hall if the floor needs a way through and does not get a hallway. The room can come
    /// from another floor.
    /// </summary>
    public override void AddHall(MapRooms rooms, int floor)
    {
        // The splitter adds the hallway when it cuts the floor.
        if (_splitter.PrefersHallways)
        {
            return;
        }

        List<PlannedRoom> normal = rooms.GetNormal();
        List<RoomRules> halls = rules.Rooms
            .Where(rule => rule is { IsHall: true, IsSecret: false } && rooms.CanBeOn(rule, floor))
            .Where(rule => !(normal.Count(room => room.Purpose == rule.Purpose) >= rule.Count.Max))
            .ToList();
        List<PlannedRoom> optional = rooms.GetOptional().Where(CanSpare).ToList();
        List<PlannedRoom> onFloor = optional.Where(room => room.Floor == floor).ToList();
        optional = onFloor.Count > 0 ? onFloor : optional;

        if (halls.Count == 0 || optional.Count == 0
            || !_splitter.NeedsWayThrough(normal.Where(room => room.Floor == floor).ToList()))
        {
            return;
        }

        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Hallways, floor);

        // A hall is large, so it replaces a large room. Otherwise, the floor could need more space than the one below it.
        PlannedRoom hall = optional.MaxBy(room => rooms.GetSpace([room]))!;
        hall.Purpose = random.Pick(halls).Purpose;
        hall.Floor = floor;

        // Another floor must keep the rooms it needs, and floor 0 its way into the map.
        bool CanSpare(PlannedRoom room)
        {
            List<PlannedRoom> others = normal.Where(other => other != room && other.Floor == room.Floor).ToList();
            return (room.Floor == floor || rooms.FindNeeds(new FloorRange(room.Floor, room.Floor), others).Count == 0)
                && !(room.Floor == 0 && HasEntrance(room) && !others.Exists(HasEntrance));
        }

        bool HasEntrance(PlannedRoom room) => rooms.GetRule(room).HasEntrance;
    }

    public override FloorSplitter Splitter => _splitter;

    public override (FloorLayout Layout, Size Size)? Grow(
        MapDraft map, FloorDraft draft, int floor, Size start, Func<Size, FloorLayout?> layOut) =>
        new AdjacentGrower(seed, map, draft, floor, layOut).Grow(start);

    /// <summary>
    /// Puts a floor over the one next to it that is done, with stairs or a ladder between them. One of the two can have
    /// corridors.
    /// </summary>
    public void Link(MapDraft map, FloorStack stack, int floor, List<string> warnings) =>
        new FloorLinker(seed, rules, map, stack, floor).Link(warnings);

    public override void FillVirtualRooms(MapDraft map, FloorStack stack, int floor) =>
        new VirtualRooms(seed, rules, map, stack, floor).Fill();

    public override void CutOffVirtualRooms(MapDraft map, FloorStack stack, int floor, List<string> warnings) =>
        new VirtualRooms(seed, rules, map, stack, floor).CutOffRest(warnings);

    public override void AddDoors(DoorPlanner doors) => new AdjacentDoors(rules, doors).Add();
}
