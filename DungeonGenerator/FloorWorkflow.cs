using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Everything that is different between floors where rooms share walls and floors where corridors link them, in the order
/// of the planning steps. <see cref="SmallestFirstPlanner"/> runs the steps for the whole map, because the floors depend
/// on each other. <see cref="FloorWorkflows"/> chooses the workflow of each floor.
/// </summary>
internal abstract class FloorWorkflow
{
    /// <summary>
    /// Whether rooms share walls, so they fill the floor and can come out larger than their range. Paddings can be here,
    /// stairs stand in a landing, and no door opens onto stairs or a ladder.
    /// </summary>
    public abstract bool SharesWalls { get; }

    /// <summary>Cuts this kind of floor into rooms.</summary>
    public abstract FloorSplitter Splitter { get; }

    /// <summary>The shapes the type allows for the largest floor. Empty if this kind of floor has none.</summary>
    public virtual List<FloorShape> GetFloorShapes() => [];

    /// <summary>Turns an optional room into a hall if this floor needs one.</summary>
    public virtual void AddHall(MapRooms rooms, int floor)
    {
    }

    /// <summary>The shapes a room can have on this kind of floor. A room without any cannot go there.</summary>
    // The spec does not say what a type file without shapes means. It is a rectangle.
    public List<RoomShape> GetShapes(RoomRules room) =>
        room.Shapes.Count == 0 ? [RoomShape.Rectangle] : room.Shapes.Where(CanHave).ToList();

    protected abstract bool CanHave(RoomShape shape);

    /// <summary>
    /// How much of the largest floor its rooms cover when it stops shrinking, in percent. Null if it shrinks as far
    /// as the rooms allow.
    /// </summary>
    public virtual int? RollCoverage(SeededRandom random) => null;

    /// <summary>
    /// Gives secret rooms and paddings more space if their neighbors make them too large, but not large enough to
    /// become two. <see cref="DivideLargeRooms"/> divides them.
    /// </summary>
    public virtual void StretchSecretRooms(MapDraft map, FloorDraft draft, int floor, Size largest)
    {
    }

    /// <summary>Lets the rooms of a floor grow while the floor shrinks, until they match.</summary>
    /// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
    /// <returns>What <paramref name="layOut"/> gave for the last size that works. Null if there is none.</returns>
    public abstract (T Result, Size Size)? Grow<T>(
        MapDraft map, FloorDraft draft, int floor, Size start, Func<Size, T?> layOut) where T : class;

    /// <summary>Divides the rooms that came out too large.</summary>
    public virtual void DivideLargeRooms(MapDraft map, FloorStack.Placed placed, int floor)
    {
    }

    /// <summary>Adds the doors inside a floor that has its rooms and stairs.</summary>
    public abstract void AddDoors(DoorPlanner doors);
}
