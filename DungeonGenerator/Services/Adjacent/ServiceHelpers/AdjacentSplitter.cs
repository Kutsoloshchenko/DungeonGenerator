using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Cuts a floor where rooms share walls: open rooms together, and strips of dead ends along them. Planning step 10.
/// </summary>
internal sealed class AdjacentSplitter(TypeRules rules) : FloorSplitter(rules)
{
    /// <summary>How many squares each side of a room can be over its range.</summary>
    private const int MostOverRange = 2;

    /// <summary>A part of the floor shape and the rooms that go in it.</summary>
    private sealed record Part(Rectangle Space, List<PlannedRoom> Open, List<PlannedRoom> DeadEnds)
    {
        /// <summary>The area for its rooms.</summary>
        public int Area { get; set; }

        /// <summary>The stairs that stand in it.</summary>
        public List<StairsSpot> Stairs { get; init; } = [];

        /// <summary>The open room that the stairs stand in. Without one, they are in the hallway or a stairwell.</summary>
        public PlannedRoom? StairsRoom { get; init; }

        /// <summary>The stairs in it that get a room of their own.</summary>
        public List<StairsSpot> StairRooms { get; init; } = [];

        /// <summary>What the room or passage with the stairs needs.</summary>
        public Size NeededForStairs => Stairs.Count == 0 ? Size.Empty : new(GetNeeded(false), GetNeeded(true));

        /// <summary>Along the wall, stairs are behind each other. One square more is the wall that is shared.</summary>
        private int GetNeeded(bool isTurned) => 1 + Math.Max(
            Stairs.Where(spot => spot.IsTurned == isTurned).Sum(spot => spot.Length),
            Stairs.Where(spot => spot.IsTurned != isTurned).Select(spot => spot.Kind.Depth).DefaultIfEmpty(0).Max());
    }

    /// <summary>The way the zones of a part are stacked.</summary>
    /// <param name="IsTurned">Whether they go from left to right, instead of from top to bottom.</param>
    /// <param name="CanStart">Whether a strip can be at the start.</param>
    /// <param name="CanEnd">Whether a strip can be at the end.</param>
    private sealed record Direction(bool IsTurned, bool CanStart, bool CanEnd);

    /// <summary>Whether the type has hallways.</summary>
    private bool HasHallways => Rules.HallwayWidth is not { Min: null, Max: null };

    /// <summary>Whether a floor that needs a way through gets a hallway, and not a hall.</summary>
    public bool PrefersHallways => Rules.PreferHallways && HasHallways;

    /// <summary>
    /// Whether a floor needs a hallway or hall, so its dead ends do not block the way. A hall is only enough for many rooms if
    /// the type does not prefer hallways.
    /// </summary>
    /// <param name="normal">The rooms on the floor that are not secret.</param>
    public bool NeedsWayThrough(List<PlannedRoom> normal) =>
        (normal.Count >= Rules.MinRoomsForHallway
            && (PrefersHallways || !normal.Exists(room => Rules.GetRoom(room.Purpose).IsHall)))
        || (normal.Count > 1 && !normal.Exists(room => Rules.GetRoom(room.Purpose).PassThrough));

    /// <summary>
    /// Each side can be a little over the range, because neighbors can share one depth. Not for a secret room or padding,
    /// because a large one gives itself away.
    /// </summary>
    protected override Size GetLimit(PlannedRoom room) =>
        RoomPiece.GetLargest(Rules.GetRoom(room.Purpose)) + (room.IsSecret ? Size.Empty : new Size(MostOverRange, MostOverRange));

    public override List<List<FloorPiece>>? Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, Rectangle space, List<StairsSpot> stairs, bool isLargest)
    {
        // A floor with a single room has no zones.
        if (rooms.Count == 1 && stairs.Count == 0 && outline.Parts.Count == 1)
        {
            return [MakeRoom(rooms[0], isLargest)];
        }

        // Stairs with a room of their own do not change how the other rooms are divided.
        List<StairsSpot> stairRooms = Rules.StairRooms ? stairs : [];
        stairs = Rules.StairRooms ? [] : stairs;

        // Nobody should have to cross the only room to get from one stair room to the other.
        List<PlannedRoom> normal = rooms.Where(room => !room.IsSecret).ToList();
        bool isBetweenStairs = stairRooms.Count > 1 && normal.TrueForAll(room => !Rules.GetRoom(room.Purpose).PassThrough);
        bool needsHallway = HasHallways && (NeedsWayThrough(normal) || isBetweenStairs);

        List<PlannedRoom> shuffled = Shuffle(random, rooms);
        List<PlannedRoom> open = shuffled.Where(room => Rules.IsOpen(room, rooms, needsHallway)).ToList();

        // Secret ones last, so that a wing of a floor shape does not end up with only one of those.
        List<PlannedRoom> deadEnds = shuffled.Except(open).OrderBy(room => room.IsSecret).ToList();

        // Stairs stand in an open room, or else in the hallway. A floor with neither gets a stairwell, which is a small hallway.
        PlannedRoom? stairsRoom = stairs.Count == 0 ? null : open.Find(room => Rules.GetRoom(room.Purpose).CanHoldStairs);
        bool isInPassage = stairs.Count > 0 && stairsRoom is null;
        bool hasHallway = needsHallway || isInPassage;

        // The middle part of a floor shape needs an open room, and each wing any room. Dead ends on a floor without a
        // shape need something to reach them through.
        if (rooms.Count < outline.Parts.Count || (open.Count == 0 && !(outline.Parts.Count == 1 && hasHallway)))
        {
            return null;
        }

        // All stairs of a floor are in the same part, and in a real corner of the shape.
        List<int> stairsParts = stairs.Select(spot => outline.FindPart(space, spot.Corner)).Distinct().ToList();

        if (stairsParts.Count > 1 || stairsParts.Contains(-1) || stairRooms.Exists(spot => outline.FindPart(space, spot.Corner) < 0))
        {
            return null;
        }

        List<Part> parts = outline.Parts.Select((part, index) => new Part(part, [], [])
        {
            Stairs = stairsParts.Contains(index) ? stairs : [],
            StairsRoom = stairsParts.Contains(index) ? stairsRoom : null,
            StairRooms = stairRooms.Where(spot => outline.FindPart(space, spot.Corner) == index).ToList()
        }).ToList();
        Part? hallwayPart = isInPassage ? parts[stairsParts[0]] : hasHallway ? random.Pick(parts) : null;
        DivideRooms(random, parts, open, deadEnds, hallwayPart);

        List<List<FloorPiece>> pieces = [];

        foreach (Part part in parts)
        {
            // A wing can be a single dead end, which is reached from the middle part.
            List<FloorPiece>? options = part.Open.Count == 0 && part != hallwayPart && part.StairRooms.Count == 0
                ? MakeRoom(part.DeadEnds[0], isLargest)
                : SplitPart(random, part, parts, part == hallwayPart, isStairwell: !needsHallway, isLargest);

            if (options is null or [])
            {
                return null;
            }

            pieces.Add(options);
        }

        return pieces;
    }

    public override FloorLayout? MakeLayout(SeededRandom random, List<Rectangle> parts, List<PlacedPiece> placed)
    {
        List<PlannedCorridor> hallways = [];
        Dictionary<PlannedRoom, RoomPlace> rooms = [];

        foreach (PlacedPiece piece in placed)
        {
            if (piece.Piece is RoomPiece { Room: var room })
            {
                rooms[room] = RoomPlace.FromPieces(piece.Spaces);
                continue;
            }

            // The piece of a hallway includes its walls.
            Rectangle floor = Rectangle.Inflate(piece.Spaces[0], -1, -1);
            hallways.Add(new PlannedCorridor
            {
                IsLanding = piece.Piece is PassagePiece { IsStairwell: true }, Width = piece.Width - 2,
                Squares = SquareGeometry.GetSquares([floor])
            });
        }

        // An L-shape can be over its limit, because it is as large as the room in its corner needs.
        FloorLayout layout = new(rooms) { Hallways = hallways, Space = parts };
        return rooms.All(pair => RoomPiece.IsWithin(GetLimit(pair.Key), pair.Value.Bounds.Size))
            && FloorChecks.CanReachAllRooms(layout, Rules) ? layout : null;
    }

    /// <summary>Gives every part the room it needs, and then each room to the part with the most space left.</summary>
    private void DivideRooms(
        SeededRandom random, List<Part> parts, List<PlannedRoom> open, List<PlannedRoom> deadEnds, Part? hallwayPart)
    {
        int totalSpace = parts.Sum(part => RoomPiece.GetArea(part.Space.Size));
        int totalRooms = open.Concat(deadEnds).Sum(GetArea);

        foreach (Part part in parts)
        {
            part.Area = totalRooms * RoomPiece.GetArea(part.Space.Size) / totalSpace;
        }

        // Each part of a floor shape gets one room, the middle one first. Open rooms are first in the list, so that one
        // gets an open room. An LShape and a TShape have two parts, and either can be the middle.
        List<Part> order = parts.Count == 2 ? Shuffle(random, parts) : [parts[0], .. Shuffle(random, parts[1..])];
        List<PlannedRoom> rooms = [.. open, .. deadEnds];

        // The room with the stairs goes in the part that has their corner.
        order = order.OrderByDescending(part => part.StairsRoom is not null).ToList();
        rooms = rooms.OrderByDescending(room => parts.Exists(part => part.StairsRoom == room)).ToList();

        for (int i = 0; i < rooms.Count; i++)
        {
            // The hallway has a dead end next to it if there is one. Another one needs an open room or the hallway too.
            bool isDeadEnd = i >= open.Count;
            Part part = i < order.Count && order.Count > 1 ? order[i]
                : i == open.Count && hallwayPart is not null ? hallwayPart
                : parts.Where(part => !isDeadEnd || part.Open.Count > 0 || part == hallwayPart).MaxBy(part => part.Area)!;
            (isDeadEnd ? part.DeadEnds : part.Open).Add(rooms[i]);
            part.Area -= GetArea(rooms[i]);
        }
    }

    private int GetArea(PlannedRoom room) =>
        RoomPiece.GetArea(RoomPiece.GetSmallest(Rules.GetRoom(room.Purpose), room));

    /// <summary>
    /// Stacks the zones of one part from one side to the other: a strip, the hallway, the open rooms and a second
    /// strip. Any of them can be missing. What the stairs stand in is always at the side of their corner.
    /// </summary>
    /// <param name="isStairwell">Whether the hallway is only there for stairs.</param>
    /// <returns>Null if there is no side for a strip or hallway.</returns>
    private List<FloorPiece>? SplitPart(
        SeededRandom random, Part part, List<Part> parts, bool hasHallway, bool isStairwell, bool isLargest)
    {
        // The hallway is next to a strip.
        List<Direction> directions = GetDirections(part, parts)
            .Where(way => part.Stairs.Count > 0 ? HasPlaceForStairs(way)
                : way.CanStart || way.CanEnd || (part.DeadEnds.Count == 0 && !hasHallway))
            .ToList();

        if (directions.Count == 0)
        {
            return null;
        }

        Direction direction = random.Pick(directions);
        bool isFlipped = part.Stairs.Count > 0 ? IsAtEnd(part.Stairs[0], direction)
            : !direction.CanStart || (direction.CanEnd && random.NextInt(0, 1) == 0);
        (List<PlannedRoom> firstStrip, List<PlannedRoom> secondStrip) = part.Stairs.Count > 0
            ? ([], part.DeadEnds)
            : DivideDeadEnds(random, part, direction);

        List<HouseCorner> corners = part.StairsRoom is null ? [] : part.Stairs.Select(spot => spot.Corner).ToList();
        List<FloorPiece> hallway = hasHallway ? [MakeHallway(direction.IsTurned, isStairwell, isLargest, part)] : [];
        List<List<FloorPiece>> units = MakeUnits(random, part, corners, isLargest);

        // Without rooms that fit, there is no way to cut it.
        if (units.Exists(unit => unit.Count == 0) || (hasHallway && hallway[0].Size.IsEmpty))
        {
            return null;
        }

        // Beside a stair room, the open rooms stand in a row. Otherwise it would be as long as all of them together.
        bool isBesideStairs = part.StairRooms.Exists(spot =>
            IsAtEnd(spot, direction) == isFlipped ? firstStrip.Count == 0 && !hasHallway : secondStrip.Count == 0);
        List<FloorPiece> open = units.Count == 0 ? [] : isBesideStairs ? MakeRow(units) : SplitOpenZone(random, units, corners);
        List<List<FloorPiece>> zones = part.StairsRoom is null
            ? [MakeStrip(firstStrip), hallway, open, MakeStrip(secondStrip)]
            : [open, hallway, MakeStrip(secondStrip)];
        zones.RemoveAll(zone => zone.Count == 0);

        if (isFlipped)
        {
            zones.Reverse();
        }

        // A single zone has one stair room at each end.
        if (zones.Count == 1 && part.StairRooms.DistinctBy(IsAfterZone).Count() < part.StairRooms.Count)
        {
            return null;
        }

        part.StairRooms.ForEach(AddStairRoom);

        return zones.Aggregate((first, second) => FloorPiece.Combine(first, second, direction.IsTurned, sharedWalls: 1));

        // Strips are only cut crosswise, so each dead end has a full side against the zone next to it.
        List<FloorPiece> MakeStrip(List<PlannedRoom> strip) =>
            strip.Count == 0 ? [] : MakeRow(strip.Select(room => MakeRoom(room, isLargest)));

        List<FloorPiece> MakeRow(IEnumerable<List<FloorPiece>> rooms) =>
            rooms.Aggregate((first, second) => FloorPiece.Combine(first, second, !direction.IsTurned, sharedWalls: 1));

        // A stair room is at the end of the first or last zone, and as deep as that one. So it reaches from the corner of the house
        // to the next zone.
        void AddStairRoom(StairsSpot spot)
        {
            int zone = IsAtEnd(spot, direction) ? zones.Count - 1 : 0;
            List<FloorPiece> room = [new PassagePiece(spot.RoomSize, _ => false, isStairwell: true)];
            zones[zone] = MakeRow(IsAfterZone(spot) ? [zones[zone], room] : [room, zones[zone]]);
        }

        bool IsAfterZone(StairsSpot spot) => direction.IsTurned ? spot.Corner.IsBottom : spot.Corner.IsRight;

        // What the stairs stand in takes one side, and a strip or hallway can only be at the other one. A passage runs along the
        // wall that the stairs are at.
        bool HasPlaceForStairs(Direction way)
        {
            bool isAtEnd = IsAtEnd(part.Stairs[0], way);
            bool isOneSide = part.Stairs.TrueForAll(spot => IsAtEnd(spot, way) == isAtEnd);
            bool isOtherSideFree = isAtEnd ? way.CanStart : way.CanEnd;
            return part.StairsRoom is null
                ? isOneSide && part.Stairs.TrueForAll(spot => spot.IsTurned == way.IsTurned) && (isOtherSideFree || part.DeadEnds.Count == 0)
                : (isOneSide && isOtherSideFree) || (part.DeadEnds.Count == 0 && !hasHallway);
        }
    }

    /// <summary>Whether stairs are at the last zone of a part, instead of the first one.</summary>
    private static bool IsAtEnd(StairsSpot spot, Direction direction) => direction.IsTurned ? spot.Corner.IsRight : spot.Corner.IsBottom;

    /// <summary>
    /// Both ways to stack zones. Strips do not go where the parts of a floor shape meet, or at an end that a shorter
    /// part is beside, because that one could then only reach dead ends.
    /// </summary>
    private static IEnumerable<Direction> GetDirections(Part part, List<Part> parts)
    {
        return new[] { false, true }.Select(isTurned => new Direction(isTurned, IsFree(isTurned, false), IsFree(isTurned, true)));

        // Touching a longer part with only a corner does not count.
        bool IsFree(bool isTurned, bool isEnd)
        {
            Rectangle space = isTurned ? FloorOutline.Turn(part.Space) : part.Space;
            Rectangle side = space with { Y = isEnd ? space.Bottom - 1 : space.Y, Height = 1 };
            return parts.Where(other => other != part)
                .Select(other => isTurned ? FloorOutline.Turn(other.Space) : other.Space)
                .All(other => Rectangle.Intersect(other, side) is var shared
                    && (shared.IsEmpty || (shared.Width == 1 && other.Height >= space.Height)));
        }
    }

    /// <summary>Puts the dead ends of a part in one strip, or in two that are about as large if both sides are free.</summary>
    private (List<PlannedRoom> First, List<PlannedRoom> Second) DivideDeadEnds(
        SeededRandom random, Part part, Direction direction)
    {
        bool hasTwoStrips = direction is { CanStart: true, CanEnd: true } && part.DeadEnds.Count > 1 && random.NextInt(0, 1) == 0;
        List<PlannedRoom> first = [];
        List<PlannedRoom> second = [];

        foreach (PlannedRoom room in part.DeadEnds)
        {
            bool isSecond = hasTwoStrips && second.Sum(GetArea) < first.Sum(GetArea);
            (isSecond ? second : first).Add(room);
        }

        return (first, second);
    }

    /// <summary>How wide the hallway is at its narrowest, without walls.</summary>
    private int NarrowestHallway => Rules.HallwayWidth.Min ?? 1;

    /// <summary>A hallway with its walls, across the direction the zones are stacked in. It grows wider with the rooms.</summary>
    private PassagePiece MakeHallway(bool isTurned, bool isStairwell, bool isLargest, Part part)
    {
        Size needed = part.StairsRoom is null ? part.NeededForStairs : Size.Empty;
        (int across, int along) = isTurned ? (needed.Width, needed.Height) : (needed.Height, needed.Width);

        // A stairwell is only as wide as the stairs need.
        int narrowest = isStairwell ? across : Math.Max(NarrowestHallway + 2, across);
        int widest = isStairwell ? across : Math.Max((Rules.HallwayWidth.Max ?? NarrowestHallway) + 2, narrowest);
        int width = isLargest ? widest : narrowest;
        // Two stair rooms can leave it no other length, and then it would look narrower than it is.
        int length = Math.Max(Math.Max(3, NarrowestHallway + 2), along);
        return isTurned
            ? new PassagePiece(new Size(width, length), size => size.Width <= widest && size.Height == length, isStairwell)
            : new PassagePiece(new Size(length, width), size => size.Height <= widest && size.Width == length, isStairwell);
    }

    /// <summary>
    /// The open rooms in random order. An L-shape goes together with the room in its corner. The one with the stairs is first.
    /// </summary>
    /// <param name="corners">The corners with stairs.</param>
    private List<List<FloorPiece>> MakeUnits(SeededRandom random, Part part, List<HouseCorner> corners, bool isLargest)
    {
        // L-shapes choose first, while every other room can still go in their corner.
        List<PlannedRoom> left = part.Open.OrderByDescending(room => room.Shape == RoomShape.LShape).ToList();
        List<List<FloorPiece>> units = [];
        List<FloorPiece>? withStairs = null;

        while (left.Count > 0)
        {
            PlannedRoom room = left[0];
            left.RemoveAt(0);

            // If no room fits the corner, the L-shape is a rectangle. The room with the stairs has a corner of the house instead.
            Size needed = room == part.StairsRoom ? part.NeededForStairs : Size.Empty;
            List<PlannedRoom> fitting = room.Shape == RoomShape.LShape
                ? left.Where(other => other != part.StairsRoom && MakeLShape(room, other, new HouseCorner(false, false), needed, false).Count > 0)
                    .ToList()
                : [];

            if (fitting.Count == 0)
            {
                units.Add(MakeRoom(room, isLargest, needed));
            }
            else
            {
                // Another L-shape in the corner would become a rectangle, so it is only used if nothing else fits.
                List<PlannedRoom> others = fitting.Where(other => other.Shape != RoomShape.LShape).ToList();
                PlannedRoom inCorner = random.Pick(others.Count > 0 ? others : fitting);
                left.Remove(inCorner);

                // The missing corner is not the one with the stairs.
                List<HouseCorner> free = HouseCorner.All.Where(corner => room != part.StairsRoom || !corners.Contains(corner)).ToList();
                units.Add(MakeLShape(room, inCorner, random.Pick(free), needed, isLargest));
            }

            withStairs = room == part.StairsRoom ? units[^1] : withStairs;
        }

        // Shuffled again, so that L-shapes are not always on the same side.
        return Shuffle(random, units).OrderByDescending(unit => unit == withStairs).ToList();
    }

    /// <summary>Every way to lay out an L-shaped room around another one that keeps it in its range.</summary>
    /// <param name="missing">The corner that the L-shape does not have.</param>
    /// <param name="needed">What it needs for the stairs in it.</param>
    private List<FloorPiece> MakeLShape(PlannedRoom room, PlannedRoom corner, HouseCorner missing, Size needed, bool isLargest)
    {
        // The size of an L-shaped room is that of the rectangle around it.
        RoomRules rule = Rules.GetRoom(room.Purpose);
        RoomRules cornerRule = Rules.GetRoom(corner.Purpose);
        Size arm = new(rule.MinArmWidth + 1, rule.MinArmWidth + 1);

        return FloorPiece.KeepSmallest(
            from size in GetSizes(room, isLargest, needed)
            from cornerSize in GetSizes(corner, isLargest)
            where isLargest || RoomPiece.IsInRange(rule, cornerSize + arm)
            select new LShapePiece(
                new RoomPiece(room, size, next => RoomPiece.IsInRange(rule, next), GetLimit(room), isOpen: true),
                new RoomPiece(corner, cornerSize, next =>
                    RoomPiece.IsInRange(cornerRule, next) && RoomPiece.IsInRange(rule, next + arm), GetLimit(corner), isOpen: true),
                arm.Width, !missing.IsRight, !missing.IsBottom));
    }

    /// <summary>Cuts the open zone in two until every piece holds one room. An open room is always on both sides.</summary>
    /// <param name="corners">The corners with stairs. The first unit has them.</param>
    private static List<FloorPiece> SplitOpenZone(SeededRandom random, List<List<FloorPiece>> units, List<HouseCorner> corners)
    {
        if (units.Count == 1)
        {
            return units[0];
        }

        int count = random.NextInt(1, units.Count - 1);
        List<FloorPiece> first = SplitOpenZone(random, units.Take(count).ToList(), corners);
        List<FloorPiece> second = SplitOpenZone(random, units.Skip(count).ToList(), []);

        // Each cut can go either way. Whichever needs less space is used.
        return FloorPiece.KeepSmallest([.. Combine(isSideBySide: true), .. Combine(isSideBySide: false)]);

        // The first half has all corners with stairs, so it can be the one on the right or at the bottom.
        List<FloorPiece> Combine(bool isSideBySide) =>
            corners.Select(corner => isSideBySide ? corner.IsRight : corner.IsBottom).Distinct().ToList() switch
            {
                [true] => FloorPiece.Combine(second, first, isSideBySide, sharedWalls: 1),
                [] or [false] => FloorPiece.Combine(first, second, isSideBySide, sharedWalls: 1),
                _ => []
            };
    }
}
