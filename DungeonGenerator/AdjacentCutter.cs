using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor where rooms share walls: open rooms together, and strips of dead ends along them.</summary>
[Obsolete(OldWorkflow.Message)]
internal static class AdjacentCutter
{
    /// <summary>A part of the floor shape and the rooms that go in it.</summary>
    private sealed record Part(Rectangle Space, List<PlannedRoom> OpenRooms, List<PlannedRoom> DeadEnds);

    /// <param name="isCompact">Whether to leave as much space as possible: rectangular rooms and shallow strips.</param>
    /// <returns>Null if a room would be too small or could not be reached, so the caller can try again.</returns>
    public static FloorLayout? Cut(
        SeededRandom random, TypeRules rules, List<PlannedRoom> rooms, List<Rectangle> spaces, int? hallwayWidth,
        bool isCompact)
    {
        Dictionary<PlannedRoom, List<Rectangle>> pieces = [];
        PlannedCorridor? passage = null;

        // A floor with a single room has no zones.
        if (rooms.Count == 1)
        {
            return SpaceCutter.Cut(random, rules, rooms, spaces[0]) is { } single ? MakeLayout(single) : null;
        }

        List<Part> parts = spaces.Select(space => new Part(space, [], [])).ToList();
        Part? hallwayPart = hallwayWidth is null ? null : random.Pick(parts);
        DivideRooms(random, rules, rooms, parts, hallwayPart, hallwayWidth);

        foreach (Part part in parts)
        {
            List<Rectangle> others = spaces.Where(space => space != part.Space).ToList();
            int? width = part == hallwayPart ? hallwayWidth : null;

            if (CutPart(random, rules, part, others, width, isCompact, pieces) is not { } hallway)
            {
                return null;
            }

            if (width is not null)
            {
                passage = new PlannedCorridor
                {
                    Width = width.Value, Squares = FloorLayout.GetSquares([Rectangle.Inflate(hallway, -1, -1)])
                };
            }
        }

        FloorLayout layout = MakeLayout(pieces);
        return layout.CanReachAllRooms(rules) ? layout : null;

        FloorLayout MakeLayout(Dictionary<PlannedRoom, List<Rectangle>> rooms) =>
            new(rooms.ToDictionary(pair => pair.Key, pair => RoomPlace.FromPieces(pair.Value))) { Hallway = passage };
    }

    /// <summary>Gives every part an open room, and then each room to the part with the most space left.</summary>
    private static void DivideRooms(
        SeededRandom random, TypeRules rules, List<PlannedRoom> rooms, List<Part> parts,
        Part? hallwayPart, int? hallwayWidth)
    {
        List<PlannedRoom> shuffled = rooms.OrderBy(_ => random.NextUInt64()).ToList();
        Queue<PlannedRoom> openRooms = new(shuffled.Where(room => rules.GetRoom(room.Purpose).PassThrough));
        Queue<PlannedRoom> deadEnds = new(shuffled.Except(openRooms));

        if (parts.Count > 1)
        {
            parts.ForEach(part => part.OpenRooms.Add(openRooms.Dequeue()));
        }

        // The hallway has dead ends on at least one side.
        if (hallwayPart is not null && deadEnds.TryDequeue(out PlannedRoom? first))
        {
            hallwayPart.DeadEnds.Add(first);
        }

        foreach (PlannedRoom room in openRooms)
        {
            parts.MaxBy(GetSpaceLeft)!.OpenRooms.Add(room);
        }

        foreach (PlannedRoom room in deadEnds)
        {
            parts.MaxBy(GetSpaceLeft)!.DeadEnds.Add(room);
        }

        int GetSpaceLeft(Part part)
        {
            int hallway = part == hallwayPart
                ? (Math.Max(part.Space.Width, part.Space.Height) - 1) * (hallwayWidth!.Value + 1)
                : 0;
            return RoomPiece.GetArea(part.Space.Size) - hallway
                - part.OpenRooms.Concat(part.DeadEnds).Sum(room => RoomPiece.GetArea(room.Bounds.Size));
        }
    }

    /// <summary>
    /// Stacks the zones of one part from one side to the other: a strip, the hallway, the open rooms and
    /// a second strip. Any of them can be missing.
    /// </summary>
    /// <returns>The place of the hallway, which is empty without one. Null if a room does not fit.</returns>
    private static Rectangle? CutPart(
        SeededRandom random, TypeRules rules, Part part, List<Rectangle> otherParts, int? hallwayWidth,
        bool isCompact, Dictionary<PlannedRoom, List<Rectangle>> pieces)
    {
        // The zones are always stacked from top to bottom, and then turned and flipped into place.
        bool isTurned = random.NextInt(0, 1) == 0;
        Rectangle space = isTurned ? FloorOutline.Turn(part.Space) : part.Space;
        List<Rectangle> others = isTurned ? otherParts.Select(FloorOutline.Turn).ToList() : otherParts;

        // Strips do not go where the parts of a floor shape meet. Touching with only a corner does not count.
        bool canUseTop = !others.Any(other => Rectangle.Intersect(other, space with { Height = 1 }).Width > 1);
        bool canUseBottom = !others.Any(other =>
            Rectangle.Intersect(other, space with { Y = space.Bottom - 1, Height = 1 }).Width > 1);

        if (!canUseTop && !canUseBottom && (part.DeadEnds.Count > 0 || hallwayWidth is not null))
        {
            return null;
        }

        bool isFlipped = !canUseTop || (canUseBottom && random.NextInt(0, 1) == 0);
        bool hasOpenRooms = part.OpenRooms.Count > 0;

        bool hasTwoStrips = canUseTop && canUseBottom && part.DeadEnds.Count > 1 && random.NextInt(0, 1) == 0;
        List<PlannedRoom> firstStrip = [];
        List<PlannedRoom> secondStrip = [];

        foreach (PlannedRoom room in part.DeadEnds)
        {
            bool isSecond = hasTwoStrips
                && secondStrip.Sum(other => other.Bounds.Height) < firstStrip.Sum(other => other.Bounds.Height);
            (isSecond ? secondStrip : firstStrip).Add(room);
        }

        int top = space.Top;
        int bottom = space.Bottom;
        Rectangle hallway = Rectangle.Empty;
        int hallwayDepth = hallwayWidth + 1 ?? 0;

        if (firstStrip.Count > 0)
        {
            // Without open rooms, the last strip takes all the space that is left.
            int left = space.Height - hallwayDepth;
            int? depth = hasOpenRooms || hasTwoStrips ? RollDepth(firstStrip, left) : left;

            if (depth is null || !TryCutStrip(firstStrip, space with { Height = depth.Value }))
            {
                return null;
            }

            top += depth.Value - 1;
        }

        if (hallwayWidth is not null)
        {
            hallway = Place(space with { Y = top, Height = hallwayDepth + 1 });
            top += hallwayDepth;
        }

        if (secondStrip.Count > 0)
        {
            int left = bottom - top;
            int? depth = hasOpenRooms ? RollDepth(secondStrip, left) : left;

            if (depth is null || !TryCutStrip(secondStrip, space with { Y = bottom - depth.Value, Height = depth.Value }))
            {
                return null;
            }

            bottom -= depth.Value - 1;
        }

        if (hasOpenRooms)
        {
            Rectangle zone = space with { Y = top, Height = bottom - top };

            if (zone.Height < 1 || SpaceCutter.Cut(random, rules, part.OpenRooms, zone, isCompact) is not { } openPieces)
            {
                return null;
            }

            foreach ((PlannedRoom room, List<Rectangle> roomPieces) in openPieces)
            {
                pieces[room] = roomPieces.Select(Place).ToList();
            }
        }

        return hallway;

        // From as shallow as the rooms allow to a bit over their target sizes. Null if they do not fit.
        int? RollDepth(List<PlannedRoom> rooms, int highest)
        {
            for (int depth = 1; depth <= highest; depth++)
            {
                int? needed = rooms.Aggregate((int?)1, (sum, room) =>
                    sum + SpaceCutter.GetSmallestSide(rules, room, depth) - 1);

                if (needed <= space.Width)
                {
                    int target = rooms.Sum(room => RoomPiece.GetArea(room.Bounds.Size)) / (space.Width - 1) + 2;
                    return isCompact ? depth : random.NextInt(depth, Math.Clamp(target, depth, highest));
                }
            }

            return null;
        }

        // Cuts crosswise only.
        bool TryCutStrip(List<PlannedRoom> rooms, Rectangle strip)
        {
            if (SpaceCutter.ShareLength(rules, rooms, strip.Height, strip.Width - 1, sharedWalls: 1) is not { } widths)
            {
                return false;
            }

            int x = strip.X;

            foreach ((PlannedRoom room, int width) in rooms.Zip(widths))
            {
                pieces[room] = [Place(strip with { X = x, Width = width + 1 })];
                x += width;
            }

            return true;
        }

        Rectangle Place(Rectangle piece)
        {
            piece.Y = isFlipped ? space.Top + space.Bottom - piece.Bottom : piece.Y;
            return isTurned ? FloorOutline.Turn(piece) : piece;
        }
    }
}
