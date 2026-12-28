namespace DungeonGenerator;

/// <summary>An inclusive range. A missing end has no limit.</summary>
public sealed class IntRange
{
    public int? Min { get; set; }

    public int? Max { get; set; }
}
