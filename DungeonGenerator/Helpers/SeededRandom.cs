namespace DungeonGenerator;

/// <summary>
/// The library's own random number generator. The same seed gives the same numbers on every
/// platform and .NET version, which System.Random does not promise.
/// </summary>
// The spec does not name an algorithm. This is SplitMix64: short, uses only whole numbers,
// and has published values to test against.
internal sealed class SeededRandom
{
    private const ulong Step = 0x9E3779B97F4A7C15;

    private ulong _state;

    public SeededRandom(long seed)
    {
        _state = unchecked((ulong)seed);
    }

    /// <summary>A generator for one stage, independent of every other stage.</summary>
    public static SeededRandom ForStage(long seed, GenerationStage stage) =>
        new(DeriveSeed(seed, (int)stage));

    /// <summary>A generator for one room within a stage, independent of every other room.</summary>
    public static SeededRandom ForRoom(long seed, GenerationStage stage, int roomId) =>
        new(DeriveSeed(DeriveSeed(seed, (int)stage), roomId));

    /// <summary>The next number from the full 64-bit range.</summary>
    public ulong NextUInt64()
    {
        _state = unchecked(_state + Step);
        return Mix(_state);
    }

    /// <summary>A number from min to max, both included, with every value equally likely.</summary>
    public int NextInt(int min, int max)
    {
        if (min > max)
        {
            throw new ArgumentException($"The range {min} to {max} is empty.");
        }

        ulong count = (ulong)((long)max - min + 1);

        // Numbers at or above the last full multiple of count are thrown away,
        // because keeping them would make some results slightly more likely.
        ulong limit = ulong.MaxValue - ulong.MaxValue % count;
        ulong value;

        do
        {
            value = NextUInt64();
        }
        while (value >= limit);

        return (int)(min + (long)(value % count));
    }

    /// <summary>One of the items, with every item equally likely.</summary>
    public T Pick<T>(IReadOnlyList<T> items) => items[NextInt(0, items.Count - 1)];

    /// <summary>One of the items. An item with twice the weight is picked twice as often.</summary>
    public T PickWeighted<T>(IReadOnlyCollection<T> items, Func<T, int> weight)
    {
        int roll = NextInt(1, items.Sum(weight));

        foreach (T item in items)
        {
            roll -= weight(item);

            if (roll <= 0)
            {
                return item;
            }
        }

        throw new InvalidOperationException("A weight is negative.");
    }

    /// <summary>Picks a group by weight, and then a count inside it. Without any groups, the count is 0.</summary>
    public int RollCount(List<RoomCountGroup> groups)
    {
        if (groups.Count == 0)
        {
            return 0;
        }

        RoomCountGroup picked = PickWeighted(groups, group => group.Weight);
        return NextInt(picked.Min, picked.Max);
    }

    /// <summary>Makes a sub-seed. Different indexes under one seed never give the same sub-seed.</summary>
    private static long DeriveSeed(long seed, int index)
    {
        unchecked
        {
            // Mixing the seed first keeps neighboring seeds, such as 1 and 2, unrelated.
            ulong mixedSeed = Mix((ulong)seed + Step);
            return (long)Mix(mixedSeed + Step * ((ulong)index + 1));
        }
    }

    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }
}
