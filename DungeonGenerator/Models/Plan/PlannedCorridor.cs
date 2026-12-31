namespace DungeonGenerator;

/// <summary>A corridor or a hallway.</summary>
internal sealed class PlannedCorridor : PlannedSpace
{
    /// <summary>Without walls, like in the type file. In the layout, a hallway is 1 narrower and a corridor 1 wider.</summary>
    public int Width { get; set; }

    /// <summary>Whether this is a landing: a small hallway for stairs or a ladder at the edge of a floor.</summary>
    public bool IsLanding { get; init; }

    /// <summary>Whether a corridor runs from left to right. Not used by hallways.</summary>
    // Not in the spec's table. A short, wide corridor does not show which way it can be shortened.
    public bool IsHorizontal { get; set; }
}
