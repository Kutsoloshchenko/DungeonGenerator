using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Makes floors where rooms share walls, and dead ends are reached through open rooms, a hall or a hallway. The whole
/// Adjacent workflow starts here. The members are in the order of the steps:
/// <list type="number">
/// <item>Say which shapes the largest floor and the rooms can have: <see cref="GetFloorShapes"/>.</item>
/// <item>Make sure that dead ends do not block the way: <see cref="AddHall"/>.</item>
/// <item>Cut the floor into rooms at their smallest: <see cref="Splitter"/>.</item>
/// <item>Give secret rooms space to be divided: <see cref="StretchSecretRooms"/>.</item>
/// <item>Let the rooms grow while the floor shrinks: <see cref="Grow"/>.</item>
/// <item>Put the finished floor over the one next to it, with stairs or a ladder: <see cref="Link"/>.</item>
/// <item>Turn space that rooms do not need into paddings: <see cref="DivideLargeRooms"/>.</item>
/// <item>Add the doors: <see cref="AddDoors"/>.</item>
/// </list>
/// Between these steps, <see cref="SmallestFirstPlanner"/> does what concerns all floors of a map, also those with
/// corridors: putting rooms on floors, and going through the floors from the largest one outward.
/// </summary>
internal sealed class AdjacentGeneratorService(long seed, TypeRules rules) : FloorWorkflow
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
        if (rules.PreferHallways && _splitter.HasHallways)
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
        PlannedRoom hall = random.Pick(optional);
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

    public override void StretchSecretRooms(MapDraft map, FloorDraft draft, int floor, Size largest)
    {
        List<Size> before = draft.GetSizes();

        while (GetSecretRooms() is var secrets
            && secrets.Exists(place => !RoomPiece.CanDivide(rules.GetRoom(place.Piece.Room.Purpose), place.Size)))
        {
            foreach ((RoomPiece piece, Size size) in secrets)
            {
                piece.Restore(RoomPiece.GetNextToDivide(rules.GetRoom(piece.Room.Purpose), size));
            }

            if (!draft.FitsIn(largest))
            {
                draft.Restore(before);
                return;
            }
        }

        List<(RoomPiece Piece, Size Size)> GetSecretRooms() =>
            draft.PlaceRooms(map.GetSmallestSize(draft, floor)).Where(place => place.Piece.Room.IsSecret).ToList();
    }

    public override (FloorLayout Layout, Size Size)? Grow(
        MapDraft map, FloorDraft draft, int floor, Size start, Func<Size, FloorLayout?> layOut) =>
        new AdjacentGrower(seed, map, draft, floor, layOut).Grow(start);

    /// <summary>
    /// Puts a floor over the one next to it that is done, with stairs or a ladder between them. One of the two can have
    /// corridors.
    /// </summary>
    public void Link(MapDraft map, FloorStack stack, int floor, List<string> warnings) =>
        new FloorLinker(seed, rules, map, stack, floor).Link(warnings);

    public override void DivideLargeRooms(MapDraft map, FloorStack stack, int floor) =>
        new ExtraPaddings(rules, map, stack, floor).Add();

    public override void AddDoors(DoorPlanner doors) => new AdjacentDoors(rules, doors).Add();
}
