namespace DungeonGenerator;

/// <summary>Furniture, clutter or lights of a room or hallway, and how many there are.</summary>
public sealed class ObjectEntry
{
    /// <summary>Object IDs to choose from. One is rolled for each object.</summary>
    public List<string> AnyOf { get; set; } = [];

    /// <summary>How many there are. No Min means that none is required, and no Max means no limit.</summary>
    public IntRange Count { get; set; } = new();

    /// <summary>How often it is picked while the room is filled up. 0 means that only the minimum is placed.</summary>
    public int Weight { get; set; }

    /// <summary>Squares in one object. Not used by objects with a fixed size.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };
}
