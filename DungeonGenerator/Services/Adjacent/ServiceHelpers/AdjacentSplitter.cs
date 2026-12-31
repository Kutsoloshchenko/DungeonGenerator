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

        /// <summary>The spaces for stairs that go in it.</summary>
        public List<StairsPiece> Stairs { get; } = [];
    }

    /// <summary>The way the zones of a part are stacked.</summary>
    /// <param name="IsTurned">Whether they go from left to right, instead of from top to bottom.</param>
    /// <param name="CanStart">Whether a strip can be at the start.</param>
    /// <param name="CanEnd">Whether a strip can be at the end.</param>
    private sealed record Direction(bool IsTurned, bool CanStart, bool CanEnd);

    /// <summary>Whether the type has hallways.</summary>
    public bool HasHallways => Rules.HallwayWidth is not { Min: null, Max: null };

    /// <summary>Whether a floor needs a hallway or hall, so its dead ends do not block the way.</summary>
    /// <param name="normal">The rooms on the floor that are not secret.</param>
    public bool NeedsWayThrough(List<PlannedRoom> normal) =>
        (normal.Count >= Rules.MinRoomsForHallway && !normal.Exists(room => Rules.GetRoom(room.Purpose).IsHall))
        || (normal.Count > 1 && !normal.Exists(room => Rules.GetRoom(room.Purpose).PassThrough));

    /// <summary>
    /// Each side can be a little over the range, because neighbors can share one depth. Not for a secret room or padding,
    /// because a large one gives itself away.
    /// </summary>
    protected override Size GetLimit(PlannedRoom room) =>
        RoomPiece.GetLargest(Rules.GetRoom(room.Purpose)) + (room.IsSecret ? Size.Empty : new Size(MostOverRange, MostOverRange));

    public override List<List<FloorPiece>>? Split(
        SeededRandom random, List<PlannedRoom> rooms, List<StairsPiece> stairs, FloorOutline outline, bool isLargest)
    {
        // A floor with a single room has no zones.
        if (rooms.Count == 1 && stairs.Count == 0 && outline.Parts.Count == 1)
        {
            return [MakeRoom(rooms[0], isLargest)];
        }

        List<PlannedRoom> normal = rooms.Where(room => !room.IsSecret).ToList();
        List<PlannedRoom> shuffled = Shuffle(random, rooms);
        List<PlannedRoom> open = shuffled.Where(room => Rules.IsOpen(room, rooms)).ToList();

        // Secret ones last, so that a wing of a floor shape does not end up with only one of those.
        List<PlannedRoom> deadEnds = shuffled.Except(open).OrderBy(room => room.IsSecret).ToList();

        bool hasHallway = HasHallways && NeedsWayThrough(normal);

        // The middle part of a floor shape needs an open room, and each wing any room. Dead ends on a floor without a
        // shape need something to reach them through.
        if (rooms.Count < outline.Parts.Count || (open.Count == 0 && !(outline.Parts.Count == 1 && hasHallway)))
        {
            return null;
        }

        List<Part> parts = outline.Parts.Select(space => new Part(space, [], [])).ToList();
        Part? hallwayPart = hasHallway ? random.Pick(parts) : null;
        DivideRooms(random, parts, open, deadEnds, hallwayPart);

        // The stairs need an open room or the hallway beside them, like a dead end.
        random.Pick(parts.Where(part => part.Open.Count > 0 || part == hallwayPart).ToList()).Stairs.AddRange(stairs);

        List<List<FloorPiece>> pieces = [];

        foreach (Part part in parts)
        {
            // A wing can be a single dead end, which is reached from the middle part.
            List<FloorPiece>? options = part.Open.Count == 0 && part != hallwayPart
                ? MakeRoom(part.DeadEnds[0], isLargest)
                : SplitPart(random, part, parts, part == hallwayPart, isLargest);

            if (options is null)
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
        Dictionary<int, Rectangle> stairs = [];

        foreach (PlacedPiece piece in placed)
        {
            if (piece.Piece is RoomPiece { Room: var room })
            {
                rooms[room] = RoomPlace.FromPieces(piece.Spaces);
                continue;
            }

            if (piece.Piece is StairsPiece { Lower: var lower })
            {
                stairs[lower] = piece.Spaces[0];
                continue;
            }

            // The piece of a hallway includes its walls.
            Rectangle floor = Rectangle.Inflate(piece.Spaces[0], -1, -1);
            hallways.Add(new PlannedCorridor { Width = piece.Width - 2, Squares = SquareGeometry.GetSquares([floor]) });
        }

        // An L-shape can be over its limit, because it is as large as the room in its corner needs.
        FloorLayout layout = new(rooms) { Hallways = hallways, StairSpaces = stairs, Space = parts };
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
    /// strip. Any of them can be missing. The spaces for stairs are at the ends of a strip, or at an end of the hallway if
    /// that is as wide as they are.
    /// </summary>
    /// <returns>Null if there is no side for a strip or hallway.</returns>
    private List<FloorPiece>? SplitPart(SeededRandom random, Part part, List<Part> parts, bool hasHallway, bool isLargest)
    {
        // The hallway is next to a strip.
        List<Direction> directions = GetDirections(part, parts)
            .Where(way => way.CanStart || way.CanEnd || (part.DeadEnds.Count == 0 && part.Stairs.Count == 0 && !hasHallway))
            .ToList();

        if (directions.Count == 0)
        {
            return null;
        }

        Direction direction = random.Pick(directions);
        bool isFlipped = !direction.CanStart || (direction.CanEnd && random.NextInt(0, 1) == 0);
        (List<PlannedRoom> firstStrip, List<PlannedRoom> secondStrip) = DivideDeadEnds(random, part, direction);
        List<List<FloorPiece>> zones = [];

        StairsPiece? inHallway = hasHallway ? part.Stairs.Find(piece => FitsHallway(piece, direction.IsTurned)) : null;
        AddStrip(firstStrip, part.Stairs.Where(piece => piece != inHallway));

        if (hasHallway)
        {
            zones.Add([MakeHallway(direction.IsTurned, isLargest, inHallway, isAtStart: random.NextInt(0, 1) == 0)]);
        }

        List<List<FloorPiece>> units = MakeUnits(random, part.Open, isLargest);

        if (units.Count > 0)
        {
            zones.Add(SplitOpenZone(random, units));
        }

        AddStrip(secondStrip, []);

        if (isFlipped)
        {
            zones.Reverse();
        }

        return zones.Aggregate((first, second) => FloorPiece.Combine(first, second, direction.IsTurned, sharedWalls: 1));

        // Strips are only cut crosswise, so each dead end has a full side against the zone next to it.
        void AddStrip(List<PlannedRoom> strip, IEnumerable<StairsPiece> stairs)
        {
            List<List<FloorPiece>> pieces = strip.Select(room => MakeRoom(room, isLargest)).ToList();

            foreach (StairsPiece piece in stairs)
            {
                pieces.Insert(random.NextInt(0, 1) == 0 ? 0 : pieces.Count, [piece]);
            }

            if (pieces.Count > 0)
            {
                zones.Add(pieces.Aggregate((first, second) => FloorPiece.Combine(first, second, !direction.IsTurned, sharedWalls: 1)));
            }
        }
    }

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

    /// <summary>Whether a space for stairs is as wide as the hallway, so the two make one longer hallway.</summary>
    private bool FitsHallway(StairsPiece stairs, bool isTurned) =>
        (isTurned ? stairs.Size.Width : stairs.Size.Height) == NarrowestHallway + 2;

    /// <summary>A hallway with its walls, across the direction the zones are stacked in. It grows wider with the rooms.</summary>
    private PassagePiece MakeHallway(bool isTurned, bool isLargest, StairsPiece? stairs, bool isAtStart)
    {
        int widest = Math.Max(Rules.HallwayWidth.Max ?? NarrowestHallway, NarrowestHallway);
        int width = (isLargest ? widest : NarrowestHallway) + 2;
        int length = 3 + (stairs is null ? 0 : (isTurned ? stairs.Size.Height : stairs.Size.Width) - 1);
        return isTurned
            ? new PassagePiece(new Size(width, length), size => size.Width <= widest + 2 && size.Height == length, stairs, isAtStart)
            : new PassagePiece(new Size(length, width), size => size.Height <= widest + 2 && size.Width == length, stairs, isAtStart);
    }

    /// <summary>The open rooms in random order. An L-shape goes together with the room in its corner.</summary>
    private List<List<FloorPiece>> MakeUnits(SeededRandom random, List<PlannedRoom> rooms, bool isLargest)
    {
        // L-shapes choose first, while every other room can still go in their corner.
        List<PlannedRoom> left = rooms.OrderByDescending(room => room.Shape == RoomShape.LShape).ToList();
        List<List<FloorPiece>> units = [];

        while (left.Count > 0)
        {
            PlannedRoom room = left[0];
            left.RemoveAt(0);

            // If no room fits the corner, the L-shape is a rectangle.
            List<PlannedRoom> corners = room.Shape == RoomShape.LShape
                ? left.Where(corner => MakeLShape(room, corner, true, true, false).Count > 0).ToList()
                : [];

            if (corners.Count == 0)
            {
                units.Add(MakeRoom(room, isLargest));
                continue;
            }

            // Another L-shape in the corner would become a rectangle, so it is only used if nothing else fits.
            List<PlannedRoom> others = corners.Where(corner => corner.Shape != RoomShape.LShape).ToList();
            PlannedRoom inCorner = random.Pick(others.Count > 0 ? others : corners);
            left.Remove(inCorner);
            units.Add(MakeLShape(room, inCorner, random.NextInt(0, 1) == 0, random.NextInt(0, 1) == 0, isLargest));
        }

        // Shuffled again, so that L-shapes are not always on the same side.
        return Shuffle(random, units);
    }

    /// <summary>Every way to lay out an L-shaped room around another one that keeps it in its range.</summary>
    private List<FloorPiece> MakeLShape(PlannedRoom room, PlannedRoom corner, bool isLeft, bool isTop, bool isLargest)
    {
        // The size of an L-shaped room is that of the rectangle around it.
        RoomRules rule = Rules.GetRoom(room.Purpose);
        RoomRules cornerRule = Rules.GetRoom(corner.Purpose);
        Size arm = new(rule.MinArmWidth + 1, rule.MinArmWidth + 1);

        return FloorPiece.KeepSmallest(
            from size in GetSizes(room, isLargest)
            from cornerSize in GetSizes(corner, isLargest)
            where isLargest || RoomPiece.IsInRange(rule, cornerSize + arm)
            select new LShapePiece(
                new RoomPiece(room, size, next => RoomPiece.IsInRange(rule, next), GetLimit(room), isOpen: true),
                new RoomPiece(corner, cornerSize, next =>
                    RoomPiece.IsInRange(cornerRule, next) && RoomPiece.IsInRange(rule, next + arm), GetLimit(corner), isOpen: true),
                arm.Width, isLeft, isTop));
    }

    /// <summary>Cuts the open zone in two until every piece holds one room. An open room is always on both sides.</summary>
    private static List<FloorPiece> SplitOpenZone(SeededRandom random, List<List<FloorPiece>> units)
    {
        if (units.Count == 1)
        {
            return units[0];
        }

        int count = random.NextInt(1, units.Count - 1);
        List<FloorPiece> first = SplitOpenZone(random, units.Take(count).ToList());
        List<FloorPiece> second = SplitOpenZone(random, units.Skip(count).ToList());

        // Each cut can go either way. Whichever needs less space is used.
        return FloorPiece.KeepSmallest(
        [
            .. FloorPiece.Combine(first, second, true, sharedWalls: 1),
            .. FloorPiece.Combine(first, second, false, sharedWalls: 1)
        ]);
    }
}
