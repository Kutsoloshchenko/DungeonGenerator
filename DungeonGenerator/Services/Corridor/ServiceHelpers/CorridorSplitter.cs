using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor where rooms stand apart. Every cut leaves a corridor between its two halves.</summary>
/// <param name="widths">The range that the width of each corridor is rolled from.</param>
internal sealed class CorridorSplitter(TypeRules rules, (int Min, int Max) widths) : FloorSplitter(rules)
{
    public override List<List<FloorPiece>> Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, Rectangle space, List<StairsSpot> stairs, bool isLargest)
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

    // More than any floor has. A room takes what it needs of its space, and the rest stays empty.
    protected override Size GetLimit(PlannedRoom room) => new(1_000_000, 1_000_000);

    public override FloorLayout MakeLayout(SeededRandom random, List<Rectangle> parts, List<PlacedPiece> placed)
    {
        FloorLayout layout = new([]);

        // A corridor needs a wall where it reaches the edge of the floor, which is always a rectangle.
        Rectangle inside = Rectangle.Inflate(parts[0], -1, -1);

        foreach (PlacedPiece piece in placed)
        {
            if (piece.Piece is RoomPiece { Room: var room })
            {
                layout.Rooms[room] = PlaceRoom(random, room, piece);
                continue;
            }

            layout.Corridors.Add(new PlannedCorridor
            {
                Width = piece.Width,
                IsHorizontal = piece.IsHorizontal,
                Squares = SquareGeometry.GetSquares([Rectangle.Intersect(piece.Spaces[0], inside)])
            });
        }

        return layout;
    }

    /// <summary>Puts a room in its piece, with the size it has grown to if there is space for it.</summary>
    private RoomPlace PlaceRoom(SeededRandom random, PlannedRoom room, PlacedPiece placed)
    {
        RoomRules rule = Rules.GetRoom(room.Purpose);
        Rectangle space = placed.Spaces[0];
        Size target = placed.Piece.Size;

        // Lying or standing, whichever keeps more of the target size. Random if both do.
        List<Size> sizes = new[] { target, new Size(target.Height, target.Width) }
            .Select(size => new Size(Math.Min(size.Width, space.Width), Math.Min(size.Height, space.Height)))
            .Where(size => Math.Min(size.Width, size.Height) >= rule.ShortSide.Min
                && Math.Max(size.Width, size.Height) >= rule.LongSide.Min)
            .ToList();
        int largest = sizes.Max(size => size.Width * size.Height);
        Size chosen = random.Pick(sizes.Where(size => size.Width * size.Height == largest).ToList());

        // The corridor is on the side of the cut.
        Rectangle bounds = new(
            PickPosition(space.Left, space.Right - chosen.Width, placed.ToCut.Width),
            PickPosition(space.Top, space.Bottom - chosen.Height, placed.ToCut.Height),
            chosen.Width, chosen.Height);

        // The shape is already chosen. This number is not used, but without it, the same seed would give another map.
        random.NextInt(0, 0);

        // A shape that needs more space than the room got becomes a rectangle.
        bool canBeCurved = Math.Min(bounds.Width, bounds.Height) >= RoomPlace.SmallestCurvedSide;

        return room.Shape switch
        {
            RoomShape.LShape => MakeLShape(random, rule.MinArmWidth, bounds, placed.ToCut),
            RoomShape.Round when canBeCurved => RoomPlace.MakeRound(bounds),
            RoomShape.Cave when canBeCurved => RoomPlace.MakeCave(random, bounds, placed.ToCut),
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
