using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor into rooms, and turns the pieces into a layout. Each kind of floor has its own way.</summary>
internal abstract class FloorSplitter(TypeRules rules)
{
    protected TypeRules Rules => rules;

    /// <summary>Decides the order of the cuts. The same seed always gives the same order, whatever the room sizes are.</summary>
    /// <param name="outline">The parts of the floor shape. Their sizes only matter compared to each other.</param>
    /// <param name="space">The one of <see cref="FloorOutline.FloorSpaces"/> that has the corners of the stairs.</param>
    /// <param name="stairs">Where the stairs stand that link this floor.</param>
    /// <param name="isLargest">Whether all rooms and passages have their largest size, instead of their smallest.</param>
    /// <returns>
    /// For each part of the floor shape, the ways to lay out its rooms that need the least space. Null if a room could
    /// not be reached.
    /// </returns>
    public abstract List<List<FloorPiece>>? Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, Rectangle space, List<StairsSpot> stairs, bool isLargest);

    /// <summary>Turns the placed pieces into rooms and passages. Null if a room cannot be reached.</summary>
    /// <param name="parts">The parts of the floor shape at their final size.</param>
    public abstract FloorLayout? MakeLayout(SeededRandom random, List<Rectangle> parts, List<PlacedPiece> placed);

    /// <summary>The most space a room can be given, with the short side as the width.</summary>
    protected abstract Size GetLimit(PlannedRoom room);

    /// <summary>A room on its own, lying and standing.</summary>
    /// <param name="needed">What the room needs for the stairs in it.</param>
    protected List<FloorPiece> MakeRoom(PlannedRoom room, bool isLargest, Size needed = default) =>
        FloorPiece.KeepSmallest(GetSizes(room, isLargest, needed)
            .Select(size => new RoomPiece(
                room, size, next => RoomPiece.IsInRange(rules.GetRoom(room.Purpose), next), GetLimit(room),
                !room.IsSecret && rules.GetRoom(room.Purpose).PassThrough)));

    /// <summary>The smallest or largest size of a room, lying and standing.</summary>
    protected List<Size> GetSizes(PlannedRoom room, bool isLargest, Size needed = default)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        Size size = isLargest ? RoomPiece.GetLargest(rule) : RoomPiece.GetSmallest(rule, room);
        return new[] { size, new Size(size.Height, size.Width) }
            .Select(size => new Size(Math.Max(size.Width, needed.Width), Math.Max(size.Height, needed.Height)))
            .Where(size => needed.IsEmpty || RoomPiece.IsInRange(rule, size)).ToList();
    }

    /// <summary>The items in random order, so the cuts are different for every seed.</summary>
    protected static List<T> Shuffle<T>(SeededRandom random, List<T> items) =>
        items.OrderBy(_ => random.NextUInt64()).ToList();
}
