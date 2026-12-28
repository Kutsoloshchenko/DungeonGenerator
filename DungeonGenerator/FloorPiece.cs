using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// A part of a floor that is cut into rooms: one room, a corridor or hallway, or two pieces with a cut between them.
/// The order of the cuts never changes. The size a piece needs follows from the rooms in it, so a room that grows
/// moves the cuts, and rooms never run into each other.
/// </summary>
internal abstract class FloorPiece
{
    /// <summary>The smallest space that everything in it fits in, walls included.</summary>
    public abstract Size Size { get; }

    /// <summary>The rooms and passages in it, which can grow.</summary>
    public abstract IEnumerable<GrowingPiece> Growing { get; }

    /// <summary>How much of the spare space it takes compared to other pieces. A corridor or hallway takes none.</summary>
    public abstract int GetShare(bool isWidth);

    /// <summary>Divides a space of at least <see cref="Size"/>, and adds the place of every room and passage.</summary>
    /// <param name="toCut">The side of the last cut, as a step towards it.</param>
    public abstract void Place(Rectangle space, Size toCut, List<PlacedPiece> placed);

    /// <summary>Every way to put two pieces next to each other that needs no more space than another one.</summary>
    /// <param name="first">The ways to lay out the first piece.</param>
    /// <param name="sharedWalls">1 if the pieces share the wall between them, 0 if not.</param>
    public static List<FloorPiece> Combine(
        List<FloorPiece> first, List<FloorPiece> second, bool isSideBySide, int sharedWalls)
    {
        List<(FloorPiece Piece, Size Size)> seconds = second.Select(piece => (piece, piece.Size)).ToList();
        return KeepSmallest(
            from one in first.Select(piece => (Piece: piece, piece.Size)).ToList()
            from other in seconds
            select ((FloorPiece)new CutPiece(one.Piece, other.Piece, isSideBySide, sharedWalls),
                CutPiece.Join(one.Size, other.Size, isSideBySide, sharedWalls)));
    }

    public static List<FloorPiece> KeepSmallest(IEnumerable<FloorPiece> pieces) =>
        KeepSmallest(pieces.Select(piece => (piece, piece.Size)));

    /// <summary>Drops every piece that is not smaller than another one in at least one direction.</summary>
    private static List<FloorPiece> KeepSmallest(IEnumerable<(FloorPiece Piece, Size Size)> pieces)
    {
        List<FloorPiece> smallest = [];
        int lowest = int.MaxValue;

        foreach ((FloorPiece piece, Size size) in pieces.OrderBy(pair => pair.Size.Width).ThenBy(pair => pair.Size.Height))
        {
            if (size.Height < lowest)
            {
                smallest.Add(piece);
                lowest = size.Height;
            }
        }

        return smallest;
    }
}

/// <summary>Where a room, corridor or hallway goes.</summary>
/// <param name="Spaces">One rectangle, or two that together make an L-shape.</param>
/// <param name="ToCut">The side of the cut next to it, as a step towards it. Empty if the floor has no cuts.</param>
internal sealed record PlacedPiece(GrowingPiece Piece, List<Rectangle> Spaces, Size ToCut)
{
    /// <summary>Whether a corridor or hallway runs from left to right. It runs along the cut it is in.</summary>
    public bool IsHorizontal => ToCut.Width == 0;

    /// <summary>The size across the direction of a corridor or hallway.</summary>
    public int Width => IsHorizontal ? Piece.Size.Height : Piece.Size.Width;
}

/// <summary>A piece that can grow by a row or a column.</summary>
/// <param name="canBe">Whether it can have a size.</param>
internal abstract class GrowingPiece(Size size, Predicate<Size> canBe) : FloorPiece
{
    private Size _size = size;

    public override Size Size => _size;

    public override IEnumerable<GrowingPiece> Growing => [this];

    public override void Place(Rectangle space, Size toCut, List<PlacedPiece> placed) =>
        placed.Add(new PlacedPiece(this, [space], toCut));

    /// <summary>Goes back to an earlier size.</summary>
    public void Restore(Size size) => _size = size;

    /// <summary>Makes it one square wider or higher.</summary>
    /// <param name="fits">Whether the floor still fits in its space.</param>
    public bool TryGrow(SeededRandom random, Func<bool> fits)
    {
        Size before = _size;
        Size[] steps = random.NextInt(0, 1) == 0 ? [new(1, 0), new(0, 1)] : [new(0, 1), new(1, 0)];

        foreach (Size step in steps.Where(step => canBe(before + step)))
        {
            _size = before + step;

            if (fits())
            {
                return true;
            }
        }

        _size = before;
        return false;
    }
}

/// <summary>A room that lies or stands. It stays that way when it grows.</summary>
/// <param name="takesSpare">Whether it gets a part of the spare space. Other pieces get it first if not.</param>
internal sealed class RoomPiece(PlannedRoom room, Size size, Predicate<Size> canBe, bool takesSpare = true) : GrowingPiece(size, canBe)
{
    public PlannedRoom Room => room;

    public override int GetShare(bool isWidth) => !takesSpare ? 0 : isWidth ? Size.Width : Size.Height;

    /// <summary>The area without the walls on two sides, because neighbors share them.</summary>
    public static int GetArea(Size size) => (size.Width - 1) * (size.Height - 1);

    /// <summary>The smallest size in the range of a room, with the short side as the width.</summary>
    public static Size GetSmallest(RoomRules rule)
    {
        int shortSide = rule.ShortSide.Min!.Value;
        return new Size(shortSide, Math.Max(shortSide, rule.LongSide.Min!.Value));
    }

    /// <summary>The smallest size of a room with the shape it has. A curved shape needs 7x7.</summary>
    public static Size GetSmallest(RoomRules rule, PlannedRoom room)
    {
        Size smallest = GetSmallest(rule);
        int shortest = room.Shape is RoomShape.Round or RoomShape.Cave ? RoomPlace.SmallestCurvedSide : 0;
        return new Size(Math.Max(smallest.Width, shortest), Math.Max(smallest.Height, shortest));
    }

    /// <summary>The largest size of a room, with the short side as the width.</summary>
    public static Size GetLargest(RoomRules rule) =>
        new(Math.Min(rule.ShortSide.Max!.Value, rule.LongSide.Max!.Value), rule.LongSide.Max.Value);

    /// <param name="smallest">With the short side as the width.</param>
    public static bool IsLargeEnough(Size smallest, Size size) =>
        Math.Min(size.Width, size.Height) >= smallest.Width && Math.Max(size.Width, size.Height) >= smallest.Height;

    /// <summary>Whether a size is not over the range of a room, lying or standing.</summary>
    public static bool IsInRange(RoomRules rule, Size size) => GetExcess(rule, size) == 0;

    /// <summary>
    /// The next size that can be filled with one or more spaces in the range of a room, which share walls. For example,
    /// if the sides are 4 to 5 long, a side of 6 has no such spaces, but a side of 7 has two.
    /// </summary>
    public static Size GetNextToDivide(RoomRules rule, Size size)
    {
        Size smallest = GetSmallest(rule);
        Size largest = GetLargest(rule);
        bool isWide = size.Width > size.Height;
        return new Size(
            isWide ? GetNext(size.Width, smallest.Height, largest.Height) : GetNext(size.Width, smallest.Width, largest.Width),
            isWide ? GetNext(size.Height, smallest.Width, largest.Width) : GetNext(size.Height, smallest.Height, largest.Height));

        static int GetNext(int side, int shortest, int longest)
        {
            int count = (side - 2) / (longest - 1) + 1;
            return Math.Max(side, count * (shortest - 1) + 1);
        }
    }

    /// <summary>Whether a size can be filled with one or more spaces in the range of a room.</summary>
    public static bool CanDivide(RoomRules rule, Size size) => GetNextToDivide(rule, size) == size;

    /// <summary>How many squares the sides are longer than the range of a room allows, lying or standing.</summary>
    public static int GetExcess(RoomRules rule, Size size)
    {
        Size largest = GetLargest(rule);
        return Math.Max(0, Math.Min(size.Width, size.Height) - largest.Width)
            + Math.Max(0, Math.Max(size.Width, size.Height) - largest.Height);
    }
}

/// <summary>A corridor without its walls, or a hallway with them. It only grows wider, not longer.</summary>
internal sealed class PassagePiece(Size size, Predicate<Size> canBe) : GrowingPiece(size, canBe)
{
    public override int GetShare(bool isWidth) => 0;
}

/// <summary>An L-shaped room, and the room in its missing corner.</summary>
/// <param name="arm">How much larger the L is than its corner: the floor of an arm and one wall. The other is shared.</param>
internal sealed class LShapePiece(RoomPiece room, RoomPiece corner, int arm, bool isLeft, bool isTop) : FloorPiece
{
    public override Size Size => new(
        Math.Max(room.Size.Width, corner.Size.Width + arm), Math.Max(room.Size.Height, corner.Size.Height + arm));

    public override IEnumerable<GrowingPiece> Growing => [room, corner];

    public override int GetShare(bool isWidth) => isWidth ? Size.Width : Size.Height;

    public override void Place(Rectangle space, Size toCut, List<PlacedPiece> placed)
    {
        Rectangle inCorner = new(
            isLeft ? space.Left : space.Right - corner.Size.Width,
            isTop ? space.Top : space.Bottom - corner.Size.Height,
            corner.Size.Width, corner.Size.Height);

        placed.Add(new PlacedPiece(corner, [inCorner], toCut));
        placed.Add(new PlacedPiece(room,
        [
            // The full height beside the corner, and the rest above or below it. They share walls with the corner.
            Rectangle.FromLTRB(
                isLeft ? inCorner.Right - 1 : space.Left, space.Top, isLeft ? space.Right : inCorner.Left + 1, space.Bottom),
            Rectangle.FromLTRB(
                inCorner.Left, isTop ? inCorner.Bottom - 1 : space.Top,
                inCorner.Right, isTop ? space.Bottom : inCorner.Top + 1)
        ], toCut));
    }
}

/// <summary>Two pieces next to each other.</summary>
internal sealed class CutPiece(FloorPiece first, FloorPiece second, bool isSideBySide, int sharedWalls) : FloorPiece
{
    public override Size Size => Join(first.Size, second.Size, isSideBySide, sharedWalls);

    public override IEnumerable<GrowingPiece> Growing => first.Growing.Concat(second.Growing);

    public override int GetShare(bool isWidth) => isWidth == isSideBySide
        ? first.GetShare(isWidth) + second.GetShare(isWidth)
        : Math.Max(first.GetShare(isWidth), second.GetShare(isWidth));

    public override void Place(Rectangle space, Size toCut, List<PlacedPiece> placed)
    {
        int needed = isSideBySide ? first.Size.Width : first.Size.Height;
        int spare = isSideBySide ? space.Width - Size.Width : space.Height - Size.Height;
        int firstShare = first.GetShare(isSideBySide);
        int allShares = firstShare + second.GetShare(isSideBySide);
        int length = needed + (allShares == 0 ? 0 : spare * firstShare / allShares);

        Rectangle firstSpace = isSideBySide ? space with { Width = length } : space with { Height = length };
        Rectangle secondSpace = isSideBySide
            ? Rectangle.FromLTRB(firstSpace.Right - sharedWalls, space.Top, space.Right, space.Bottom)
            : Rectangle.FromLTRB(space.Left, firstSpace.Bottom - sharedWalls, space.Right, space.Bottom);
        Size toSecond = isSideBySide ? new Size(1, 0) : new Size(0, 1);

        // Corridors go first, because each one has to be listed after the corridor it ends at.
        if (second is PassagePiece)
        {
            second.Place(secondSpace, Size.Empty - toSecond, placed);
            first.Place(firstSpace, toSecond, placed);
        }
        else
        {
            first.Place(firstSpace, toSecond, placed);
            second.Place(secondSpace, Size.Empty - toSecond, placed);
        }
    }

    public static Size Join(Size first, Size second, bool isSideBySide, int sharedWalls) => isSideBySide
        ? new Size(first.Width + second.Width - sharedWalls, Math.Max(first.Height, second.Height))
        : new Size(Math.Max(first.Width, second.Width), first.Height + second.Height - sharedWalls);
}
