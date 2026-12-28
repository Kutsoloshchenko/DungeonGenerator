namespace DungeonGenerator;

/// <summary>Everything that was generated, held in memory.</summary>
/// <param name="Files">The contents of every file, by name.</param>
/// <param name="Warnings">What did not go as asked, such as a padding that was left out.</param>
public sealed record GenerationResult(IReadOnlyDictionary<string, byte[]> Files, IReadOnlyList<string> Warnings)
{
    /// <summary>The plan of the map, for the test app. There are no images of it yet.</summary>
    internal MapPlan? Plan { get; init; }
}
