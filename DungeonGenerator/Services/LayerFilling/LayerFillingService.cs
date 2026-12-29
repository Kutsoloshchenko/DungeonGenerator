using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Fills the layers of every floor from the plan, one step at a time. Each generation step has its own method here, which
/// is called when that step is finished. A later item replaces an earlier one on the same square of a layer.
/// </summary>
internal sealed class LayerFillingService(MapPlan plan)
{
    private const string Wall = "wall";
    private const string Floor = "solid_floor";

    /// <summary>The item ID on each square, by floor and layer.</summary>
    private readonly Dictionary<int, Dictionary<ObjectLayer, Dictionary<Point, string>>> _floors =
        Enumerable.Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor + 1).ToDictionary(floor => floor, _ => MakeLayers());

    /// <summary>Adds the walls, then the floors, and then the doors, stairs and ladders.</summary>
    public void AddPlan()
    {
        List<PlannedCorridor> passages = [.. plan.Hallways, .. plan.Corridors];

        // All walls come before all floors, because the walls around a corridor can be on the floor of another one.
        plan.Rooms.ForEach(room => AddArchitecture(room.Floor, Wall, room.WallSquares));
        plan.Hallways.ForEach(hallway => AddArchitecture(hallway.Floor, Wall, hallway.WallSquares));
        plan.Corridors.ForEach(corridor => AddArchitecture(corridor.Floor, Wall, SquareGeometry.GetWalls(corridor.Squares)));
        plan.Paddings.ForEach(padding => AddArchitecture(padding.Floor, Wall, SquareGeometry.GetSquares([padding.Bounds])));
        plan.SolidWalls.ForEach(wall => AddArchitecture(wall.Floor, Wall, wall.Squares));

        plan.Rooms.ForEach(room => AddArchitecture(room.Floor, Floor, room.FloorSquares));
        passages.ForEach(passage => AddArchitecture(passage.Floor, Floor, passage.Squares));
        plan.Paddings.ForEach(padding => AddArchitecture(
            padding.Floor, Floor, SquareGeometry.GetSquares([Rectangle.Inflate(padding.Bounds, -1, -1)])));

        plan.Rooms.ForEach(room => AddDoors(room.Floor, room.Connections));
        passages.ForEach(passage => AddDoors(passage.Floor, passage.Connections));
        plan.Stairs.ForEach(stairs => AddArchitecture(stairs.Floor, stairs.Item, stairs.Squares));
    }

    /// <summary>Replaces the walls that got a window.</summary>
    public void AddWindows()
    {
        plan.Rooms.ForEach(room => AddWindows(room.Floor, room.Windows));
        plan.Hallways.ForEach(hallway => AddWindows(hallway.Floor, hallway.Windows));
    }

    public void AddFurniture()
    {
        plan.Rooms.ForEach(room => AddObjects(room.Floor, ObjectLayer.Furniture, room.Objects));
        plan.Hallways.ForEach(hallway => AddObjects(hallway.Floor, ObjectLayer.Furniture, hallway.Objects));
    }

    public void AddLights()
    {
        plan.Rooms.ForEach(room => AddObjects(room.Floor, ObjectLayer.Lighting, room.Lights));
        plan.Hallways.ForEach(hallway => AddObjects(hallway.Floor, ObjectLayer.Lighting, hallway.Lights));
    }

    /// <summary>The map with everything that was added.</summary>
    public GeneratedMap GetMap() => new(plan.Width, plan.Height, _floors.ToDictionary(
        floor => floor.Key,
        floor => new GeneratedFloor(
            floor.Value.ToDictionary(layer => layer.Key, layer => (IReadOnlyDictionary<Point, string>)layer.Value),
            [.. plan.Rooms.Where(room => room.Floor == floor.Key).Select(room => new GeneratedRoom(room.Name, room.Squares))])));

    private static Dictionary<ObjectLayer, Dictionary<Point, string>> MakeLayers() =>
        Enum.GetValues<ObjectLayer>().Where(layer => layer != ObjectLayer.None)
            .ToDictionary(layer => layer, _ => new Dictionary<Point, string>());

    private void AddDoors(int floor, List<PlannedConnection> doors) =>
        doors.ForEach(door => AddArchitecture(floor, door.Door, door.Squares));

    private void AddWindows(int floor, List<PlannedWindow> windows) =>
        windows.ForEach(window => AddArchitecture(floor, window.Item, window.Squares));

    private void AddObjects(int floor, ObjectLayer layer, List<PlannedObject> objects) =>
        objects.ForEach(placed => Add(floor, layer, placed.Item, placed.Squares));

    private void AddArchitecture(int floor, string item, IEnumerable<Point> squares) =>
        Add(floor, ObjectLayer.Architecture, item, squares);

    private void Add(int floor, ObjectLayer layer, string item, IEnumerable<Point> squares)
    {
        foreach (Point square in squares)
        {
            _floors[floor][layer][square] = item;
        }
    }
}
