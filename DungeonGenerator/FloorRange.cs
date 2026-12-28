namespace DungeonGenerator;

/// <summary>All floors from the bottom one to the top one.</summary>
internal readonly record struct FloorRange(int Bottom, int Top)
{
    public IEnumerable<int> Floors => Enumerable.Range(Bottom, Top - Bottom + 1);

    public bool Contains(int floor) => floor >= Bottom && floor <= Top;
}
