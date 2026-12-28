namespace DungeonGenerator;

/// <summary>An object the room must have.</summary>
public sealed class RequiredObject
{
    /// <summary>Object IDs to choose from.</summary>
    public List<string> AnyOf { get; set; } = [];

    public IntRange Count { get; set; } = new() { Min = 1, Max = 1 };

    /// <summary>Pixels in one object. Only used by continuous items.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };
}
