using System.Drawing;

namespace DungeonGenerator;

/// <summary>Cuts a space into rooms in one way. Null if they do not fit, so the caller can try another seed.</summary>
[Obsolete(OldWorkflow.Message)]
internal delegate FloorLayout? FloorCut(SeededRandom random, List<PlannedRoom> rooms, List<Rectangle> spaces);

/// <summary>The ways to cut one floor.</summary>
/// <param name="Compact">The ways that leave more space, in the order they are tried.</param>
[Obsolete(OldWorkflow.Message)]
internal sealed record FloorCuts(FloorCut Normal, List<FloorCut> Compact);

/// <summary>
/// What is different between floors where rooms share walls and floors where corridors link them.
/// <see cref="FloorWorkflows"/> chooses the workflow of each floor. Nothing else checks the connection type.
/// </summary>
internal abstract class FloorWorkflow
{
    /// <summary>The shape of the largest floor.</summary>
    public abstract FloorShape FloorShape { get; }

    /// <summary>How many rows of outer wall the area of the rooms does not count, in each direction.</summary>
    [Obsolete(OldWorkflow.Message)]
    public abstract int UncountedWalls { get; }

    /// <summary>Cuts this kind of floor for the "smallest first" workflow.</summary>
    public abstract FloorSplitter Splitter { get; }

    /// <summary>The shapes a room can have on this kind of floor. A room without any cannot go there.</summary>
    // The spec does not say what a type file without shapes means. It is a rectangle.
    public List<RoomShape> GetShapes(RoomRules room) =>
        room.Shapes.Count == 0 ? [RoomShape.Rectangle] : room.Shapes.Where(CanHave).ToList();

    /// <summary>The shapes the type allows for the largest floor. Empty if this kind of floor has none.</summary>
    public virtual List<FloorShape> GetFloorShapes() => [];

    /// <summary>Chooses the shape of the largest floor if there is a choice.</summary>
    [Obsolete(OldWorkflow.Message)]
    public virtual void ChooseFloorShape(List<PlannedRoom> onLargestFloor)
    {
    }

    /// <summary>The area the largest floor needs for the target sizes of its rooms.</summary>
    [Obsolete(OldWorkflow.Message)]
    public abstract int PlanMapArea(SeededRandom random, List<PlannedRoom> rooms);

    /// <summary>The area any other floor needs for the target sizes of its rooms.</summary>
    [Obsolete(OldWorkflow.Message)]
    public abstract int GetFloorArea(List<PlannedRoom> rooms);

    /// <summary>The shortest side a floor can have.</summary>
    [Obsolete(OldWorkflow.Message)]
    public abstract int GetNarrowest(List<PlannedRoom> rooms);

    /// <summary>Makes sure every room can be reached.</summary>
    /// <returns>The ways to cut the floor. Null if there is no way to reach every room, however large it is.</returns>
    [Obsolete(OldWorkflow.Message)]
    public abstract FloorCuts? PrepareFloor(RoomPool pool, int floor);

    /// <summary>Adds the doors inside a floor that has its rooms and stairs.</summary>
    public abstract void AddDoors(DoorPlanner doors);

    protected abstract bool CanHave(RoomShape shape);

    /// <summary>The target sizes of all rooms, with this many squares added to each side.</summary>
    [Obsolete(OldWorkflow.Message)]
    protected static int GetTotalArea(List<PlannedRoom> rooms, int extra) =>
        rooms.Sum(room => (room.Bounds.Width + extra) * (room.Bounds.Height + extra));
}
