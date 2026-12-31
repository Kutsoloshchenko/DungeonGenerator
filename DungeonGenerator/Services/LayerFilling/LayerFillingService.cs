using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Fills the layers of every floor from the plan, one step at a time. Each generation step has its own method here, which
/// is called when that step is finished. A later item replaces an earlier one on the same square of a layer.
/// </summary>
/// <param name="objects">The items of Objects.json, for their layers.</param>
internal sealed class LayerFillingService(MapPlan plan, Dictionary<string, ObjectRules> objects)
{
    private const string OutsideWall = "outside_wall";
    private const string InsideWall = "inside_wall";
    private const string Floor = "solid_floor";

    /// <summary>The item ID on each square, by floor and layer.</summary>
    private readonly Dictionary<int, Dictionary<ObjectLayer, Dictionary<Point, string>>> _floors =
        Enumerable.Range(plan.BottomFloor, plan.TopFloor - plan.BottomFloor + 1).ToDictionary(floor => floor, _ => MakeLayers());

    /// <summary>Adds the walls, then the floors, and then the doors, stairs and ladders.</summary>
    public void AddPlan()
    {
        List<PlannedCorridor> passages = [.. plan.Hallways, .. plan.Corridors];

        foreach (int floor in _floors.Keys)
        {
            AddWalls(floor);
        }

        plan.Rooms.ForEach(room => Add(room.Floor, Floor, room.FloorSquares));
        passages.ForEach(passage => Add(passage.Floor, Floor, passage.Squares.Except(passage.WallSquares)));
        plan.Paddings.ForEach(padding => Add(
            padding.Floor, Floor, SquareGeometry.GetSquares([Rectangle.Inflate(padding.Bounds, -1, -1)])));

        plan.Rooms.ForEach(room => AddDoors(room.Floor, room.Connections));
        passages.ForEach(passage => AddDoors(passage.Floor, passage.Connections));
        plan.Stairs.ForEach(stairs => Add(stairs.Floor, stairs.Item, stairs.Squares));
    }

    public void AddWindows()
    {
        plan.Rooms.ForEach(room => AddWindows(room.Floor, room.Windows));
        plan.Hallways.ForEach(hallway => AddWindows(hallway.Floor, hallway.Windows));
    }

    public void AddFurniture()
    {
        plan.Rooms.ForEach(room => AddObjects(room.Floor, room.Objects));
        plan.Hallways.ForEach(hallway => AddObjects(hallway.Floor, hallway.Objects));
    }

    public void AddLights()
    {
        plan.Rooms.ForEach(room => AddObjects(room.Floor, room.Lights));
        plan.Hallways.ForEach(hallway => AddObjects(hallway.Floor, hallway.Lights));
    }

    public void AddClutter()
    {
        plan.Rooms.ForEach(room => AddObjects(room.Floor, room.Clutter));
        plan.Hallways.ForEach(hallway => AddObjects(hallway.Floor, hallway.Clutter));
    }

    /// <summary>The map with everything that was added.</summary>
    public GeneratedMap GetMap() => new(plan.Width, plan.Height, _floors.ToDictionary(
        floor => floor.Key,
        floor => new GeneratedFloor(
            floor.Value.ToDictionary(layer => layer.Key, layer => (IReadOnlyDictionary<Point, string>)layer.Value),
            [
                .. plan.Rooms.Where(room => room.Floor == floor.Key).Select(room => new GeneratedRoom(room.Name, room.Squares)),
                .. plan.Hallways.Where(hallway => hallway.Floor == floor.Key)
                    .Select(hallway => new GeneratedRoom(hallway.Name, hallway.Squares))
            ])));

    private static Dictionary<ObjectLayer, Dictionary<Point, string>> MakeLayers() =>
        Enum.GetValues<ObjectLayer>().Where(layer => layer != ObjectLayer.None)
            .ToDictionary(layer => layer, _ => new Dictionary<Point, string>());

    /// <summary>Makes every used square a wall. The floors replace the ones that are not.</summary>
    private void AddWalls(int floor)
    {
        HashSet<Point> used = plan.GetUsedSquares(floor);
        HashSet<Point> outside = SquareGeometry.GetOutside(used);

        Add(floor, InsideWall, used);
        Add(floor, OutsideWall, used.Where(square => SquareGeometry.Directions.Any(step => outside.Contains(square + step))));
    }

    private void AddDoors(int floor, List<PlannedConnection> doors) =>
        doors.ForEach(door => Add(floor, door.Door, door.Squares));

    private void AddWindows(int floor, List<PlannedWindow> windows) =>
        windows.ForEach(window => Add(floor, window.Item, window.Squares));

    private void AddObjects(int floor, List<PlannedObject> placed) =>
        placed.ForEach(item => Add(floor, item.Item, item.Squares));

    /// <summary>Puts an item on its own layer.</summary>
    private void Add(int floor, string item, IEnumerable<Point> squares)
    {
        foreach (Point square in squares)
        {
            _floors[floor][objects[item].Layer][square] = item;
        }
    }
}
