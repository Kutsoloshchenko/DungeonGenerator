using Newtonsoft.Json;

namespace DungeonGenerator;

/// <summary>Furniture, clutter or lights of a room or hallway, and how many there are.</summary>
public sealed class ObjectEntry
{
    /// <summary>The object ID. Not used together with <see cref="AnyOf"/>.</summary>
    public string Item { get; set; } = "";

    /// <summary>Objects to choose from, instead of <see cref="Item"/>. One is rolled for each object.</summary>
    public List<ObjectChoice> AnyOf { get; set; } = [];

    /// <summary>What the entry can be, for both ways to write it.</summary>
    [JsonIgnore]
    public List<ObjectChoice> Choices => AnyOf.Count > 0 ? AnyOf : [new() { Item = Item, Children = Children }];

    /// <summary>
    /// How many there are. No Min means that none is required, and no Max means no limit. For children, it is how many each
    /// parent has, and no Max means the same as Min.
    /// </summary>
    public IntRange Count { get; set; } = new();

    /// <summary>How often it is picked while the room is filled up. 0 means that only the minimum is placed.</summary>
    public int Weight { get; set; }

    /// <summary>Squares in one object. Not used by objects with a fixed size.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };

    /// <summary>
    /// Furniture that is placed right after each <see cref="Item"/> and only beside it, such as the chairs of a table.
    /// Children have no Weight and no children of their own. With <see cref="AnyOf"/>, each choice has its own.
    /// </summary>
    public List<ObjectEntry> Children { get; set; } = [];
}
