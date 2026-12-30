using System.Drawing;

namespace DungeonGenerator;

/// <summary>A room that lies or stands. It stays that way when it grows.</summary>
/// <param name="limit">The most space it can be given, with the short side as the width.</param>
/// <param name="isOpen">Whether a route to another room can lead through it.</param>
internal sealed class RoomPiece(PlannedRoom room, Size size, Predicate<Size> canBe, Size limit, bool isOpen) : GrowingPiece(size, canBe)
{
    public PlannedRoom Room => room;

    public override Size Largest => GetLargestLike(Size);

    public override bool IsOpen => isOpen;

    public override int GetShare(bool isWidth) => isWidth ? Size.Width : Size.Height;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed) =>
        placed.Add(new PlacedPiece(this, [Limit(space, Largest, target)], toCut));

    /// <summary>The most space it can be given if it lies or stands like this size.</summary>
    public Size GetLargestLike(Size size) => TurnLike(size, limit);

    /// <summary>The area without the walls on two sides, because neighbors share them.</summary>
    public static int GetArea(Size size) => (size.Width - 1) * (size.Height - 1);

    /// <summary>The smallest size in the range of a room, with the short side as the width.</summary>
    public static Size GetSmallest(RoomRules rule)
    {
        int shortSide = rule.ShortSide.Min!.Value;
        return new Size(shortSide, Math.Max(shortSide, rule.LongSide.Min!.Value));
    }

    /// <summary>The smallest size of a room with the shape it has. A curved shape needs 8x8 with shared walls.</summary>
    public static Size GetSmallest(RoomRules rule, PlannedRoom room)
    {
        Size smallest = GetSmallest(rule);
        int shortest = RoomPlace.IsCurved(room.Shape) ? RoomPlace.SmallestCurvedSide : 0;
        return new Size(Math.Max(smallest.Width, shortest), Math.Max(smallest.Height, shortest));
    }

    /// <summary>The largest size of a room, with the short side as the width.</summary>
    public static Size GetLargest(RoomRules rule) =>
        new(Math.Min(rule.ShortSide.Max!.Value, rule.LongSide.Max!.Value), rule.LongSide.Max.Value);

    /// <summary>Every size in the range of a room, lying and standing.</summary>
    public static IEnumerable<Size> GetSizesInRange(RoomRules rule) =>
        from width in Enumerable.Range(1, GetLargest(rule).Height)
        from height in Enumerable.Range(1, GetLargest(rule).Height)
        let size = new Size(width, height)
        where IsLargeEnough(GetSmallest(rule), size) && IsInRange(rule, size)
        select size;

    /// <param name="smallest">With the short side as the width.</param>
    public static bool IsLargeEnough(Size smallest, Size size) =>
        Math.Min(size.Width, size.Height) >= smallest.Width && Math.Max(size.Width, size.Height) >= smallest.Height;

    /// <summary>Whether a size is not over the range of a room, lying or standing.</summary>
    public static bool IsInRange(RoomRules rule, Size size) => IsWithin(GetLargest(rule), size);

    /// <summary>How many squares of a size are over the range of a room.</summary>
    public static int GetExcess(RoomRules rule, Size size)
    {
        Size largest = TurnLike(size, GetLargest(rule));
        return GetArea(size) - GetArea(new Size(Math.Min(size.Width, largest.Width), Math.Min(size.Height, largest.Height)));
    }

    /// <summary>Whether a size is not over another one that has the short side as the width.</summary>
    public static bool IsWithin(Size largest, Size size) =>
        TurnLike(size, largest) is var turned && size.Width <= turned.Width && size.Height <= turned.Height;

    /// <param name="shortAndLong">With the short side as the width.</param>
    private static Size TurnLike(Size size, Size shortAndLong) =>
        size.Width < size.Height ? shortAndLong : new Size(shortAndLong.Height, shortAndLong.Width);
}
