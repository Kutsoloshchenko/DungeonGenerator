namespace DungeonGenerator;

/// <summary>A range of room counts and how often it is picked.</summary>
public sealed class RoomCountGroup
{
    /// <summary>How often this group is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    public int Min { get; set; }

    public int Max { get; set; }
}
