using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Turns a finished plan into what is drawn. It is the only part of the export that knows how a plan stores its walls, doors
/// and objects.
/// </summary>
internal static class PlanItems
{
    private const string Wall = "wall";
    private const string Floor = "solid_floor";

    /// <summary>
    /// The item ID on each square of a floor, for each layer. A square has one item in each layer, so a door replaces the
    /// wall it is in.
    /// </summary>
    public static Dictionary<ObjectLayer, Dictionary<Point, string>> Get(MapPlan plan, int floor)
    {
        List<PlannedRoom> rooms = plan.Rooms.Where(room => room.Floor == floor).ToList();
        List<PlannedCorridor> hallways = plan.Hallways.Where(hallway => hallway.Floor == floor).ToList();
        List<PlannedCorridor> corridors = plan.Corridors.Where(corridor => corridor.Floor == floor).ToList();
        List<Rectangle> paddings = plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList();
        List<Rectangle> insides = paddings.Select(padding => Rectangle.Inflate(padding, -1, -1)).ToList();

        // In this order, because later items replace earlier ones.
        Dictionary<Point, string> architecture = [];
        Add(architecture, Wall, rooms.SelectMany(room => room.WallSquares));
        Add(architecture, Wall, hallways.SelectMany(hallway => hallway.WallSquares));
        Add(architecture, Wall, SquareGeometry.GetWalls([.. corridors.SelectMany(corridor => corridor.Squares)]));
        Add(architecture, Wall, SquareGeometry.GetSquares(paddings));
        Add(architecture, Wall, plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares));

        Add(architecture, Floor, rooms.SelectMany(room => room.FloorSquares));
        Add(architecture, Floor, hallways.Concat(corridors).SelectMany(passage => passage.Squares));
        Add(architecture, Floor, SquareGeometry.GetSquares(insides));

        foreach (PlannedConnection door in rooms.SelectMany(room => room.Connections)
            .Concat(hallways.Concat(corridors).SelectMany(passage => passage.Connections)))
        {
            Add(architecture, door.Door, door.Squares);
        }

        foreach (PlannedWindow window in rooms.SelectMany(room => room.Windows).Concat(hallways.SelectMany(hallway => hallway.Windows)))
        {
            Add(architecture, window.Item, window.Squares);
        }

        foreach (PlannedStairs stairs in plan.GetStairs(floor))
        {
            Add(architecture, stairs.Item, stairs.Squares);
        }

        return new Dictionary<ObjectLayer, Dictionary<Point, string>>
        {
            [ObjectLayer.Architecture] = architecture,
            [ObjectLayer.Furniture] =
                GetObjects(rooms.SelectMany(room => room.Objects).Concat(hallways.SelectMany(hallway => hallway.Objects))),
            [ObjectLayer.Lighting] =
                GetObjects(rooms.SelectMany(room => room.Lights).Concat(hallways.SelectMany(hallway => hallway.Lights)))
        };
    }

    private static Dictionary<Point, string> GetObjects(IEnumerable<PlannedObject> objects)
    {
        Dictionary<Point, string> items = [];

        foreach (PlannedObject placed in objects)
        {
            Add(items, placed.Item, placed.Squares);
        }

        return items;
    }

    private static void Add(Dictionary<Point, string> items, string item, IEnumerable<Point> squares)
    {
        foreach (Point square in squares)
        {
            items[square] = item;
        }
    }
}
