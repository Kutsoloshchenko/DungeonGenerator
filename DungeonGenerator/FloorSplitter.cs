using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a floor into rooms, and turns the pieces into a layout. Each kind of floor has its own way.</summary>
internal abstract class FloorSplitter(TypeRules rules)
{
    protected TypeRules Rules => rules;

    /// <summary>Decides the order of the cuts. The same seed always gives the same order, whatever the room sizes are.</summary>
    /// <param name="outline">The parts of the floor shape. Their sizes only matter compared to each other.</param>
    /// <param name="stairs">How many stairs the landing of the floor has. 0 if it has no landing.</param>
    /// <param name="isLargest">Whether all rooms and passages have their largest size, instead of their smallest.</param>
    /// <returns>
    /// For each part of the floor shape, the ways to lay out its rooms that need the least space. Null if a room could
    /// not be reached.
    /// </returns>
    public abstract List<List<FloorPiece>>? Split(
        SeededRandom random, List<PlannedRoom> rooms, FloorOutline outline, int stairs, bool isLargest);

    /// <summary>Turns the placed pieces into rooms and passages. Null if a room cannot be reached.</summary>
    /// <param name="space">The whole floor.</param>
    public abstract FloorLayout? MakeLayout(SeededRandom random, Rectangle space, List<PlacedPiece> placed);

    /// <summary>Whether a room gets a part of the spare space. If not, the pieces next to it get it first.</summary>
    protected virtual bool TakesSpare(PlannedRoom room) => true;

    /// <summary>A room on its own, lying and standing.</summary>
    protected List<FloorPiece> MakeRoom(PlannedRoom room, bool isLargest) =>
        FloorPiece.KeepSmallest(GetSizes(room, isLargest)
            .Select(size => new RoomPiece(
                room, size, next => RoomPiece.IsInRange(rules.GetRoom(room.Purpose), next), TakesSpare(room))));

    /// <summary>The smallest or largest size of a room, lying and standing.</summary>
    protected List<Size> GetSizes(PlannedRoom room, bool isLargest)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);
        Size size = isLargest ? RoomPiece.GetLargest(rule) : RoomPiece.GetSmallest(rule, room);
        return [size, new Size(size.Height, size.Width)];
    }

    /// <summary>The items in random order, so the cuts are different for every seed.</summary>
    protected static List<T> Shuffle<T>(SeededRandom random, List<T> items) =>
        items.OrderBy(_ => random.NextUInt64()).ToList();
}
