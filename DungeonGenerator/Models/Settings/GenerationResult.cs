namespace DungeonGenerator;

/// <summary>Everything that was generated, held in memory.</summary>
/// <param name="Map">The finished map, with the item on every square.</param>
/// <param name="Files">The contents of every file, by name.</param>
/// <param name="Warnings">What did not go as asked, such as a padding that was left out.</param>
public sealed record GenerationResult(
    GeneratedMap Map, IReadOnlyDictionary<string, byte[]> Files, IReadOnlyList<string> Warnings)
{
    /// <summary>The plan of the map, for the test app and the tests.</summary>
    internal MapPlan? Plan { get; init; }
}
