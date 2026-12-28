using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Everything that is different between floors where rooms share walls and floors where corridors link them, in the order
/// of the planning steps. <see cref="MapPlannerService"/> runs the steps for the whole map, because the floors depend
/// on each other. <see cref="FloorGenerators"/> chooses the generator of each floor.
/// </summary>
internal abstract class FloorGeneratorService
{
    /// <summary>
    /// Whether rooms share walls, so they can come out a little larger than their range. Paddings, landings and virtual
    /// rooms can be here, and no door opens onto stairs or a ladder.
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

    /// <summary>Lets the rooms of a floor grow while the floor shrinks, until they match.</summary>
    /// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
    /// <returns>What <paramref name="layOut"/> gave for the last size that works. Null if there is none.</returns>
    public abstract (FloorLayout Layout, Size Size)? Grow(
        MapDraft map, FloorDraft draft, int floor, Size start, Func<Size, FloorLayout?> layOut);

    /// <summary>Finds a use for the space that no room may take, once all floors are linked.</summary>
    public virtual void FillVirtualRooms(MapDraft map, FloorStack stack, int floor)
    {
    }

    /// <summary>Cuts off the space that is still left, once every floor has filled what it can.</summary>
    public virtual void CutOffVirtualRooms(MapDraft map, FloorStack stack, int floor, List<string> warnings)
    {
    }

    /// <summary>Adds the doors inside a floor that has its rooms and stairs.</summary>
    public abstract void AddDoors(DoorPlanner doors);
}
