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

    /// <summary>Passages on adjacent floors, landings included. They are stored like corridors and are not rooms.</summary>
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

    /// <summary>Links a floor to the one above it.</summary>
    /// <param name="squares">Where the stairs or ladder are, on both floors.</param>
    public void AddStairs(int lower, FloorLink link, List<Point> squares, bool isLowerHidden, bool isUpperHidden)
    {
        string item = link == FloorLink.Stairs ? "stairs" : "ladder";

        // Only the end outside a hidden floor is secret.
        Stairs.Add(new PlannedStairs
        {
            Item = isUpperHidden ? "secret_ladder_up" : $"{item}_up", Floor = lower, LeadsToFloor = lower + 1, Squares = [.. squares]
        });
        Stairs.Add(new PlannedStairs
        {
            Item = isLowerHidden ? "secret_ladder_down" : $"{item}_down", Floor = lower + 1, LeadsToFloor = lower, Squares = [.. squares]
        });
    }
}

internal sealed class PlannedRoom
{
    /// <summary>Unique on the whole map, not only on its floor.</summary>
    public int Id { get; set; }

    public string Purpose { get; set; } = "";

    public int Floor { get; set; }

    public bool IsSecret { get; set; }

    /// <summary>Whether this is a sealed decoy. It is planned like a secret room, and then listed as a padding.</summary>
    public bool IsPadding { get; set; }

    /// <summary>Position and size, walls included.</summary>
    public Rectangle Bounds { get; set; }

    /// <summary>The shape it should get. Once it has its place, the shape it has there.</summary>
    public RoomShape Shape { get; set; }

    /// <summary>Every square of the room, walls included. Neighbors that share a wall both list its squares.</summary>
    // Not in the spec's table. Position, size and shape do not say which corner an LShape is missing.
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>One per door. What is on the other side lists it too.</summary>
    public List<PlannedConnection> Connections { get; set; } = [];

    /// <summary>Wall squares that windows can go in. Empty means the room has no outside wall.</summary>
    public List<Point> OutsideWalls { get; set; } = [];
}

/// <summary>A door of any kind, seen from one side.</summary>
internal sealed class PlannedConnection
{
    /// <summary>Door ID, such as "door" or "secret_door".</summary>
    public string Door { get; set; } = "";

    /// <summary>The wall squares the door takes up.</summary>
    // The spec's table has one position, but a double_door is 1x2 and a gate is 1x4.
    public List<Point> Squares { get; set; } = [];

    public ConnectionTarget LeadsTo { get; set; }

    /// <summary>The room on the other side. Null if the door leads to a corridor, a hallway or outside.</summary>
    // Not in the spec's table, but the manifest has to name the rooms a door connects.
    public int? RoomId { get; set; }
}

/// <summary>A sealed decoy space without a door.</summary>
internal sealed class PlannedPadding
{
    public int Floor { get; set; }

    /// <summary>Position and size, walls included.</summary>
    public Rectangle Bounds { get; set; }
}

/// <summary>All solid wall of one floor. The walls of the rooms around it are not part of it.</summary>
internal sealed class PlannedWall
{
    public int Floor { get; set; }

    public HashSet<Point> Squares { get; set; } = [];
}

/// <summary>A corridor or a hallway.</summary>
internal sealed class PlannedCorridor
{
    public int Floor { get; set; }

    /// <summary>The floor squares, without the walls around them.</summary>
    // The spec does not say whether these include the walls. They do not, because corridors
    // that cross have no wall between them.
    public HashSet<Point> Squares { get; set; } = [];

    /// <summary>Width of the floor, without the walls.</summary>
    public int Width { get; set; }

    /// <summary>Whether this is a landing: a small hallway for stairs or a ladder at the edge of a floor.</summary>
    public bool IsLanding { get; init; }

    /// <summary>Whether a corridor runs from left to right. Not used by hallways.</summary>
    // Not in the spec's table. A short, wide corridor does not show which way it can be shortened.
    public bool IsHorizontal { get; set; }

    /// <summary>One per door, listed like the ones of a room.</summary>
    // Not in the spec's table, but the way into the map can be in a hallway, and then no room lists it.
    public List<PlannedConnection> Connections { get; set; } = [];
}

/// <summary>One end of a staircase or ladder. The other end is on <see cref="LeadsToFloor"/>, on the same squares.</summary>
internal sealed class PlannedStairs
{
    /// <summary>Item ID, such as "stairs_up" or "secret_ladder_down".</summary>
    // Not in the spec's table, which does not tell stairs, ladders and secret ladders apart.
    public string Item { get; set; } = "";

    public int Floor { get; set; }

    public int LeadsToFloor { get; set; }

    /// <summary>Two squares for stairs, one for a ladder.</summary>
    public List<Point> Squares { get; set; } = [];
}
