using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Where everything on a map goes, before anything is drawn.
/// All floors share one coordinate system: 0,0 is the top left square of the map.
/// </summary>
internal sealed class MapPlan
{
    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>The lowest floor, hidden floors included.</summary>
    public int BottomFloor { get; set; }

    /// <summary>The highest floor, hidden floors included.</summary>
    public int TopFloor { get; set; }

    public List<PlannedRoom> Rooms { get; set; } = [];

    public List<PlannedPadding> Paddings { get; set; } = [];

    public List<PlannedCorridor> Corridors { get; set; } = [];

    /// <summary>Passages on adjacent floors, stairwells and landings included. They are stored like corridors and are not rooms.</summary>
    public List<PlannedCorridor> Hallways { get; set; } = [];

    public List<PlannedStairs> Stairs { get; set; } = [];

    /// <summary>Space on adjacent floors that has no use and could not be cut off.</summary>
    public List<PlannedWall> SolidWalls { get; set; } = [];

    /// <summary>
    /// Floors that only fit if a ladder to the next floor, on the side of the largest one, can be in any room on
    /// either floor. If it is in a dead end, the routes on that floor start there.
    /// </summary>
    // Not in the spec's table. The stairs are placed later, and must know that these cannot be normal stairs.
    public List<int> FloorsWithLadderInAnyRoom { get; set; } = [];

    /// <summary>Every room, and then every hallway.</summary>
    public List<PlannedSpace> GetRoomsAndHallways() => [.. Rooms, .. Hallways];

    /// <summary>
    /// Gives a room or hallway its own sub-seed. Hallways have no ID. Theirs are negative, so they are never the same as those
    /// of rooms.
    /// </summary>
    public int GetSeedId(PlannedSpace space) =>
        space is PlannedRoom room ? room.Id : -1 - Hallways.FindIndex(hallway => hallway == space);

    /// <summary>Every square of a floor that is used, solid wall included.</summary>
    public HashSet<Point> GetUsedSquares(int floor) =>
    [
        .. Rooms.Where(room => room.Floor == floor).SelectMany(room => room.Squares),
        .. Hallways.Concat(Corridors).Where(passage => passage.Floor == floor).SelectMany(passage => passage.Squares),
        .. SquareGeometry.GetSquares(Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList()),
        .. SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares)
    ];

    /// <summary>Whether a floor has a hallway that is not only there for stairs or a ladder.</summary>
    public bool HasHallway(int floor) => Hallways.Exists(hallway => hallway.Floor == floor && !hallway.IsLanding);

    /// <summary>The stairs and ladders of a floor.</summary>
    public IEnumerable<PlannedStairs> GetStairs(int floor) => Stairs.Where(stairs => stairs.Floor == floor);

    /// <summary>Every square of a floor with stairs or a ladder.</summary>
    public IEnumerable<Point> GetStairsSquares(int floor) => GetStairs(floor).SelectMany(stairs => stairs.Squares);

    /// <summary>Names every room and hallway after its kind, and counts each kind on its own.</summary>
    public void SetNames()
    {
        Dictionary<string, int> counts = [];

        foreach (PlannedRoom room in Rooms.OrderBy(room => room.Id))
        {
            room.Name = GetName(room.Purpose);
        }

        foreach (PlannedCorridor hallway in Hallways)
        {
            hallway.Name = GetName("Hallway");
        }

        string GetName(string kind) => $"{kind}{counts[kind] = counts.GetValueOrDefault(kind) + 1}";
    }

    /// <summary>Links a floor to the one above it.</summary>
    public void AddStairs(int lower, PlacedLink link, bool isLowerHidden, bool isUpperHidden)
    {
        string item = link.Kind == FloorLink.Stairs ? "stairs" : "ladder";
        PlannedStairs up = link.GetEnd(isUpper: false);
        PlannedStairs down = link.GetEnd(isUpper: true);

        // Only the end outside a hidden floor is secret.
        (up.Item, up.Floor, up.LeadsToFloor) = (isUpperHidden ? "secret_ladder_up" : $"{item}_up", lower, lower + 1);
        (down.Item, down.Floor, down.LeadsToFloor) = (isLowerHidden ? "secret_ladder_down" : $"{item}_down", lower + 1, lower);
        Stairs.AddRange([up, down]);
    }
}
