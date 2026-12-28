namespace DungeonGenerator;

/// <summary>An object the room may have.</summary>
public sealed class OptionalObject
{
    public string Id { get; set; } = "";

    /// <summary>How often this object is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>Pixels in one object. Only used by continuous items.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };
}
