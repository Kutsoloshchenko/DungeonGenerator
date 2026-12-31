namespace DungeonGenerator;

/// <summary>A kind of rug that a room or hallway can have.</summary>
public sealed class RugEntry
{
    public RugSpot At { get; set; }

    /// <summary>The ID of the furniture that the rug belongs to. Only used by Under and InFrontOf.</summary>
    public string Item { get; set; } = "";

    /// <summary>Squares in one rug. Only used by InFrontOf. A missing Max means the same as Min.</summary>
    public IntRange Size { get; set; } = new();

    /// <summary>How many squares stay free between the rug and the squares along the walls. Only used by Middle.</summary>
    public int Gap { get; set; }

    /// <summary>How often it is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;
}
