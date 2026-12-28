namespace DungeonGenerator;

/// <summary>The lights in a room. A hearth counts as one.</summary>
public sealed class LightRules
{
    /// <summary>Light IDs to choose from.</summary>
    public List<string> AnyOf { get; set; } = [];

    public int Min { get; set; }

    public int Max { get; set; }
}
