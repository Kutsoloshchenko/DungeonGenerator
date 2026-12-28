using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor where rooms share walls: open rooms together, and strips of dead ends along them.</summary>
internal sealed class AdjacentSplitter(TypeRules rules) : FloorSplitter(rules)
{
    /// <summary>A part of the floor shape and the rooms that go in it.</summary>
    private sealed record Part(Rectangle Space, List<PlannedRoom> Open, List<PlannedRoom> DeadEnds)
    {
        /// <summary>The area for its rooms.</summary>
        public int Area { get; set; }
    }

    private bool HasHallways => Rules.HallwayWidth is not { Min: null, Max: null };

    public override bool CanHavePaddings => true;

    public override bool SharesWalls => true;

    public override bool HasLandings => true;

    public override int? RollCoverage(SeededRandom random) => null;

    public override bool NeedsWayThrough(List<PlannedRoom> normal) =>
        (normal.Count >= Rules.MinRoomsForHallway && !normal.Exists(room => Rules.GetRoom(room.Purpose).IsHall))
        || (normal.Count > 1 && !normal.Exists(room => Rules.GetRoom(room.Purpose).PassThrough));

    public override List<List<FloorPiece>>? Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, int stairs, bool isLargest)
    {
        // A floor with a single room has no zones.
        if (rooms.Count == 1 && outline.Parts.Count == 1 && stairs == 0)
        {
            return [MakeRoom(rooms[0], isLargest)];
        }

        List<PlannedRoom> normal = rooms.Where(room => !room.IsSecret).ToList();
        List<PlannedRoom> shuffled = Shuffle(random, rooms);
        List<PlannedRoom> open = shuffled.Where(room => Rules.IsOpen(room, rooms, hasHallway: stairs > 0)).ToList();

        // Secret ones last, so that a wing of a floor shape does not end up with only one of those.
        List<PlannedRoom> deadEnds = shuffled.Except(open).OrderBy(room => room.IsSecret).ToList();

        // The landing becomes the hallway if the floor needs one. Otherwise it is a small part of the open zone.
        bool hasHallway = (HasHallways && NeedsWayThrough(normal)) || (stairs > 0 && open.Count == 0);
        bool hasLanding = stairs > 0 && !hasHallway;

        // The middle part of a floor shape needs an open room, and each wing any room. Dead ends on a floor without a
        // shape need something to reach them through.
        if (rooms.Count < outline.Parts.Count || (open.Count == 0 && !(outline.Parts.Count == 1 && hasHallway)))
        {
            return null;
        }

        List<Part> parts = outline.Parts.Select(space => new Part(space, [], [])).ToList();
        Part? passagePart = hasHallway || hasLanding ? random.Pick(parts) : null;
        DivideRooms(random, parts, open, deadEnds, passagePart);

        List<List<FloorPiece>> pieces = [];

        foreach (Part part in parts)
        {
            // A wing can be a single dead end, which is reached from the middle part.
            List<FloorPiece>? options = part.Open.Count == 0 && part != passagePart
                ? MakeRoom(part.DeadEnds[0], isLargest)
                : SplitPart(random, part, parts,
                    hasHallway && part == passagePart ? turned => MakeHallway(turned, stairs, isLargest) : null,
                    hasLanding && part == passagePart ? MakeLanding(stairs) : null, isLargest);

            if (options is null)
            {
                return null;
            }

            pieces.Add(options);
        }

        return pieces;
    }

    public override FloorLayout? MakeLayout(SeededRandom random, Rectangle space, List<PlacedPiece> placed)
    {
        PlannedCorridor? hallway = null;
        Dictionary<PlannedRoom, RoomPlace> rooms = [];

        foreach (PlacedPiece piece in placed)
        {
            if (piece.Piece is RoomPiece { Room: var room })
            {
                rooms[room] = RoomPlace.FromPieces(piece.Spaces);
                continue;
            }

            // The piece of a hallway or landing includes its walls.
            Rectangle floor = Rectangle.Inflate(piece.Spaces[0], -1, -1);
            hallway = new PlannedCorridor { Width = piece.Width - 2, Squares = FloorLayout.GetSquares([floor]) };
        }

        FloorLayout layout = new(rooms) { Hallway = hallway };
        return layout.CanReachAllRooms(Rules) ? layout : null;
    }

    /// <summary>Gives every part the room it needs, and then each room to the part with the most space left.</summary>
    private void DivideRooms(
        SeededRandom random, List<Part> parts, List<PlannedRoom> open, List<PlannedRoom> deadEnds, Part? passagePart)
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
            // The hallway has a dead end next to it if there is one. Another one needs an open room or a passage too.
            bool isDeadEnd = i >= open.Count;
            Part part = i < order.Count && order.Count > 1 ? order[i]
                : i == open.Count && passagePart is not null ? passagePart
                : parts.Where(part => !isDeadEnd || part.Open.Count > 0 || part == passagePart).MaxBy(part => part.Area)!;
            (isDeadEnd ? part.DeadEnds : part.Open).Add(rooms[i]);
            part.Area -= GetArea(rooms[i]);
        }
    }

    private int GetArea(PlannedRoom room) =>
        RoomPiece.GetArea(RoomPiece.GetSmallest(Rules.GetRoom(room.Purpose), room));

    /// <summary>
    /// Stacks the zones of one part from one side to the other: a strip, the hallway, the open rooms and a second
    /// strip. Any of them can be missing.
    /// </summary>
    /// <param name="makeHallway">Makes the hallway, turned or not. Null if this part has none.</param>
    /// <param name="landing">Every way to lay out the landing. Null if this part has none.</param>
    private List<FloorPiece>? SplitPart(
        SeededRandom random, Part part, List<Part> parts, Func<bool, PassagePiece>? makeHallway, List<FloorPiece>? landing,
        bool isLargest)
    {
        // Strips do not go where the parts of a floor shape meet, and the hallway is next to a strip.
        List<(bool IsTurned, bool CanStart, bool CanEnd)> ways = new[] { false, true }
            .Select(isTurned => (isTurned, IsFree(isTurned, false), IsFree(isTurned, true)))
            .Where(way => way.Item2 || way.Item3 || (part.DeadEnds.Count == 0 && makeHallway is null))
            .ToList();

        if (ways.Count == 0)
        {
            return null;
        }

        (bool isTurned, bool canStart, bool canEnd) = random.Pick(ways);
        bool isFlipped = !canStart || (canEnd && random.NextInt(0, 1) == 0);
        bool hasTwoStrips = canStart && canEnd && part.DeadEnds.Count > 1 && random.NextInt(0, 1) == 0;
        List<PlannedRoom> firstStrip = [];
        List<PlannedRoom> secondStrip = [];

        foreach (PlannedRoom room in part.DeadEnds)
        {
            bool isSecond = hasTwoStrips && secondStrip.Sum(GetArea) < firstStrip.Sum(GetArea);
            (isSecond ? secondStrip : firstStrip).Add(room);
        }

        List<List<FloorPiece>> zones = [];
        AddStrip(firstStrip);

        if (makeHallway is not null)
        {
            zones.Add([makeHallway(isTurned)]);
        }

        List<List<FloorPiece>> units = MakeUnits(random, part.Open, isLargest);

        if (landing is not null)
        {
            units.Insert(random.NextInt(0, units.Count), landing);
        }

        if (units.Count > 0)
        {
            zones.Add(SplitOpenZone(random, units));
        }

        AddStrip(secondStrip);

        if (isFlipped)
        {
            zones.Reverse();
        }

        return zones.Aggregate((first, second) => FloorPiece.Combine(first, second, isTurned, sharedWalls: 1));

        // Strips are only cut crosswise, so each dead end has a full side against the zone next to it.
        void AddStrip(List<PlannedRoom> strip)
        {
            if (strip.Count > 0)
            {
                zones.Add(strip.Select(room => MakeRoom(room, isLargest))
                    .Aggregate((first, second) => FloorPiece.Combine(first, second, !isTurned, sharedWalls: 1)));
            }
        }

        // Touching another part with only a corner does not count.
        bool IsFree(bool turned, bool isEnd)
        {
            Rectangle space = turned ? FloorOutline.Turn(part.Space) : part.Space;
            Rectangle side = space with { Y = isEnd ? space.Bottom - 1 : space.Y, Height = 1 };
            return parts.Where(other => other != part)
                .Select(other => turned ? FloorOutline.Turn(other.Space) : other.Space)
                .All(other => Rectangle.Intersect(other, side).Width <= 1);
        }
    }

    /// <summary>A hallway with its walls, across the direction the zones are stacked in. It grows wider with the rooms.</summary>
    private PassagePiece MakeHallway(bool isTurned, int stairs, bool isLargest)
    {
        Size smallest = GetSmallestLanding(stairs);
        int narrowest = Math.Max(Rules.HallwayWidth.Min ?? 1, smallest.Height);
        int widest = Math.Max(Rules.HallwayWidth.Max ?? narrowest, narrowest);
        int width = (isLargest ? widest : narrowest) + 2;
        int length = smallest.Width + 2;
        return isTurned
            ? new PassagePiece(new Size(width, length), size => size.Width <= widest + 2 && size.Height == length)
            : new PassagePiece(new Size(length, width), size => size.Height <= widest + 2 && size.Width == length);
    }

    /// <summary>A landing with its walls, lying and standing. It never grows by itself.</summary>
    private static List<FloorPiece> MakeLanding(int stairs)
    {
        Size size = GetSmallestLanding(stairs) + new Size(2, 2);
        return FloorPiece.KeepSmallest(new[] { size, new Size(size.Height, size.Width) }.Select(size => new PassagePiece(size, _ => false)));
    }

    /// <summary>The squares inside the walls: all stairs in a row, and the same space next to them to stand on.</summary>
    private static Size GetSmallestLanding(int stairs) => stairs == 0 ? new Size(1, 1) : new Size(2 * stairs, 2);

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
                new RoomPiece(room, size, next => RoomPiece.IsInRange(rule, next)),
                new RoomPiece(corner, cornerSize, next =>
                    RoomPiece.IsInRange(cornerRule, next) && RoomPiece.IsInRange(rule, next + arm)),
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
