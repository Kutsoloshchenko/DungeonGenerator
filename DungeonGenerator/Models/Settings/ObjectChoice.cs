namespace DungeonGenerator;

/// <summary>One of the objects that an entry can be.</summary>
public sealed class ObjectChoice
{
    /// <summary>The object ID.</summary>
    public string Item { get; set; } = "";

    /// <summary>How often this one is rolled compared to the others. At least 1.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>The same as <see cref="ObjectEntry.Children"/>, for this one only.</summary>
    public List<ObjectEntry> Children { get; set; } = [];
}
