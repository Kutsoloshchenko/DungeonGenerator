using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// What is different between floors where rooms share walls and floors where corridors link them, in the
/// "smallest first" workflow. <see cref="FloorWorkflow"/> has one for each kind of floor.
/// </summary>
internal abstract class FloorSplitter(TypeRules rules)
{
    protected TypeRules Rules => rules;

    /// <summary>Whether secret paddings can be on this kind of floor.</summary>
    public abstract bool CanHavePaddings { get; }

    /// <summary>
    /// Whether rooms share walls, so they fill the floor and can come out larger than their range. No door opens onto
    /// stairs or a ladder here.
    /// </summary>
    public abstract bool SharesWalls { get; }

    /// <summary>Whether stairs stand in a landing here.</summary>
    public abstract bool HasLandings { get; }

    /// <summary>Whether the floor needs a hallway or hall, so its dead ends do not block the way.</summary>
    /// <param name="normal">The rooms on the floor that are not secret.</param>
    public abstract bool NeedsWayThrough(List<PlannedRoom> normal);

    /// <summary>
    /// How much of the largest floor its rooms cover when it stops shrinking, in percent. Null if it shrinks as far
    /// as the rooms allow.
    /// </summary>
    public abstract int? RollCoverage(SeededRandom random);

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

    /// <summary>A room on its own, lying and standing.</summary>
    protected List<FloorPiece> MakeRoom(PlannedRoom room, bool isLargest) =>
        FloorPiece.KeepSmallest(GetSizes(room, isLargest)
            .Select(size => new RoomPiece(room, size, next => RoomPiece.IsInRange(rules.GetRoom(room.Purpose), next),
                takesSpare: !(SharesWalls && room.IsSecret))));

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
