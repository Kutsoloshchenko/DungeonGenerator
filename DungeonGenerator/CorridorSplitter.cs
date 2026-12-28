using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor where rooms stand apart. Every cut leaves a corridor between its two halves.</summary>
/// <param name="widths">The range that the width of each corridor is rolled from.</param>
internal sealed class CorridorSplitter(TypeRules rules, (int Min, int Max) widths) : FloorSplitter(rules)
{
    // Corridor floors already have gaps between their rooms.
    public override bool CanHavePaddings => false;

    public override bool SharesWalls => false;

    public override bool HasLandings => false;

    // Corridors already lead to every room.
    public override bool NeedsWayThrough(List<PlannedRoom> normal) => false;

    public override int? RollCoverage(SeededRandom random)
    {
        // A Min of 0 is the same as leaving it out. With only a Max, that coverage is used.
        int? highest = Rules.RoomCoverage.Max;
        int? lowest = Rules.RoomCoverage.Min > 0 ? Rules.RoomCoverage.Min : highest;
        return lowest is null ? null : random.NextInt(lowest.Value, highest ?? 100);
    }

    public override List<List<FloorPiece>> Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, int stairs, bool isLargest)
    {
        List<PlannedRoom> shuffled = Shuffle(random, rooms);

        // The first cut can go either way. Whichever needs less space is used.
        List<FloorPiece> sideBySide = SplitGroup(shuffled, true);
        return [FloorPiece.KeepSmallest([.. sideBySide, .. SplitGroup(shuffled, false)])];

        // The direction of the cuts always switches. So each corridor ends at an earlier one, and all are connected.
        List<FloorPiece> SplitGroup(List<PlannedRoom> group, bool isSideBySide)
        {
            if (group.Count == 1)
            {
                return MakeRoom(group[0], isLargest);
            }

            int count = random.NextInt(1, group.Count - 1);

            // The corridor starts at the narrowest width and grows up to the one it rolled, like a room.
            int widest = random.NextInt(widths.Min, widths.Max);
            int width = isLargest ? widths.Max : widths.Min;
            PassagePiece corridor = new(
                isSideBySide ? new Size(width, 1) : new Size(1, width),
                isSideBySide ? size => size.Width <= widest && size.Height == 1
                    : size => size.Height <= widest && size.Width == 1);

            List<FloorPiece> first = SplitGroup(group.Take(count).ToList(), !isSideBySide);
            List<FloorPiece> second = SplitGroup(group.Skip(count).ToList(), !isSideBySide);
            first = FloorPiece.Combine(first, [corridor], isSideBySide, sharedWalls: 0);
            return FloorPiece.Combine(first, second, isSideBySide, sharedWalls: 0);
        }
    }

    public override FloorLayout MakeLayout(SeededRandom random, Rectangle space, List<PlacedPiece> placed)
    {
        FloorLayout layout = new([]);

        // A corridor needs a wall where it reaches the edge of the floor.
        Rectangle inside = Rectangle.Inflate(space, -1, -1);

        foreach (PlacedPiece piece in placed)
        {
            if (piece.Piece is RoomPiece { Room: var room })
            {
                // The size the room has grown to is its target.
                room.Bounds = new Rectangle(Point.Empty, piece.Piece.Size);
                layout.Rooms[room] =
                    PlaceRoom(random, Rules, room, piece.Spaces[0], piece.ToCut, isCompact: false);
                continue;
            }

            layout.Corridors.Add(new PlannedCorridor
            {
                Width = piece.Width,
                IsHorizontal = piece.IsHorizontal,
                Squares = FloorLayout.GetSquares([Rectangle.Intersect(piece.Spaces[0], inside)])
            });
        }

        return layout;
    }

    /// <summary>Puts a room in its piece, with its target size if there is space for it.</summary>
    public static RoomPlace PlaceRoom(
        SeededRandom random, TypeRules rules, PlannedRoom room, Rectangle piece, Size toCorridor, bool isCompact)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        Size target = room.Bounds.Size;

        // Lying or standing, whichever keeps more of the target size. Random if both do.
        List<Size> sizes = new[] { target, new Size(target.Height, target.Width) }
            .Select(size => new Size(Math.Min(size.Width, piece.Width), Math.Min(size.Height, piece.Height)))
            .Where(size => Math.Min(size.Width, size.Height) >= rule.ShortSide.Min
                && Math.Max(size.Width, size.Height) >= rule.LongSide.Min)
            .ToList();
        int largest = sizes.Max(size => size.Width * size.Height);
        Size chosen = random.Pick(sizes.Where(size => size.Width * size.Height == largest).ToList());

        Rectangle bounds = new(
            PickPosition(piece.Left, piece.Right - chosen.Width, toCorridor.Width),
            PickPosition(piece.Top, piece.Bottom - chosen.Height, toCorridor.Height),
            chosen.Width, chosen.Height);

        if (isCompact)
        {
            return RoomPlace.FromPieces([bounds]);
        }

        // A shape that needs more space than the room got is not rolled. A Rectangle is always possible.
        bool canBeCurved = Math.Min(bounds.Width, bounds.Height) >= RoomPlace.SmallestCurvedSide;
        List<RoomShape> shapes = room.Shapes
            .Where(shape => canBeCurved || shape is not (RoomShape.Round or RoomShape.Cave))
            .DefaultIfEmpty(RoomShape.Rectangle)
            .ToList();

        return random.Pick(shapes) switch
        {
            RoomShape.LShape => MakeLShape(random, rule.MinArmWidth, bounds, toCorridor),
            RoomShape.Round => RoomPlace.MakeRound(bounds),
            RoomShape.Cave => RoomPlace.MakeCave(random, bounds, toCorridor),
            _ => RoomPlace.FromPieces([bounds])
        };

        int PickPosition(int lowest, int highest, int side) =>
            side > 0 ? highest : side < 0 ? lowest : random.NextInt(lowest, highest);
    }

    /// <summary>Leaves out one corner. Stays a rectangle if there is no space for both arms.</summary>
    private static RoomPlace MakeLShape(SeededRandom random, int minArmWidth, Rectangle bounds, Size toCorridor)
    {
        // An arm is its floor and both walls. A missing corner of one square would only look like a dent.
        int widest = bounds.Width - minArmWidth - 2;
        int highest = bounds.Height - minArmWidth - 2;

        if (widest < 2 || highest < 2)
        {
            return RoomPlace.FromPieces([bounds]);
        }

        // The missing corner is not on the side of the corridor, so there is always a place for the door.
        Size missing = new(random.NextInt(2, widest), random.NextInt(2, highest));
        bool isLeft = toCorridor.Width == 0 ? random.NextInt(0, 1) == 0 : toCorridor.Width > 0;
        bool isTop = toCorridor.Height == 0 ? random.NextInt(0, 1) == 0 : toCorridor.Height > 0;

        return RoomPlace.FromPieces(
        [
            // The full height beside the missing corner, and the rest above or below it.
            bounds with { X = isLeft ? bounds.X + missing.Width : bounds.X, Width = bounds.Width - missing.Width },
            new Rectangle(
                isLeft ? bounds.Left : bounds.Right - missing.Width, isTop ? bounds.Top + missing.Height : bounds.Top,
                missing.Width, bounds.Height - missing.Height)
        ]);
    }
}
