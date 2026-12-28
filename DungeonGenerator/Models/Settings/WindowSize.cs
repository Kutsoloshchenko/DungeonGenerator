namespace DungeonGenerator;

/// <summary>A window size and how often it is picked.</summary>
public sealed class WindowSize
{
    /// <summary>Length in wall squares, 1 to 4.</summary>
    public int Size { get; set; }

    /// <summary>How often this size is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;
}
