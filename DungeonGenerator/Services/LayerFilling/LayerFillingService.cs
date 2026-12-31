using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Fills the layers of every floor from the plan, one step at a time, each when that step is finished. A later item
/// replaces an earlier one on the same square of a layer.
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
        List<PlannedSpace> spaces = [.. plan.GetRoomsAndHallways(), .. plan.Corridors];

        foreach (int floor in _floors.Keys)
        {
            AddWalls(floor);
        }

        spaces.ForEach(space => Add(space.Floor, Floor, space.Squares.Except(space.WallSquares)));
        plan.Paddings.ForEach(padding => Add(
            padding.Floor, Floor, SquareGeometry.GetSquares([Rectangle.Inflate(padding.Bounds, -1, -1)])));

        spaces.ForEach(space => AddDoors(space.Floor, space.Connections));
        plan.Stairs.ForEach(AddStairs);
    }

    public void AddWindows() =>
        plan.GetRoomsAndHallways().ForEach(space => AddObjects(space.Floor, space.Windows));

    /// <summary>Adds the objects of one layer.</summary>
    public void AddLayer(ObjectLayer layer) =>
        plan.GetRoomsAndHallways().ForEach(space => AddObjects(space.Floor, space.Objects.GetValueOrDefault(layer, [])));

    /// <summary>The map with everything that was added.</summary>
    public GeneratedMap GetMap() => new(plan.Width, plan.Height, _floors.ToDictionary(
        floor => floor.Key,
        floor => new GeneratedFloor(
            floor.Value.ToDictionary(layer => layer.Key, layer => (IReadOnlyDictionary<Point, string>)layer.Value),
            [
                .. plan.GetRoomsAndHallways().Where(space => space.Floor == floor.Key)
                    .Select(space => new GeneratedRoom(space.Name, space.Squares))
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

    private void AddStairs(PlannedStairs stairs)
    {
        // A ladder has no entrance.
        bool hasParts = stairs.Entrance.Count > 0;
        Add(stairs.Floor, hasParts ? $"{stairs.Item}_middle" : stairs.Item, stairs.Squares.Except(stairs.Entrance));
        Add(stairs.Floor, $"{stairs.Item}_entrance", stairs.Entrance);
    }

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
