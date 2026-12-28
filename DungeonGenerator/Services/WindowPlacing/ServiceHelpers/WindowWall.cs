using System.Drawing;

namespace DungeonGenerator;

/// <summary>One straight side of a room or hallway, with its free squares.</summary>
/// <param name="rows">Free squares without a gap between them, in order. A door or stairs can split a wall into several.</param>
internal sealed class WindowWall(List<List<Point>> rows)
{
    public int FreeSquares { get; } = rows.Sum(row => row.Count);

    /// <summary>How many of its squares can be windows.</summary>
    public int Share { get; set; }

    /// <summary>Whether a window of this size fits in one of the rows, whatever the share is.</summary>
    public bool HasSpaceFor(WindowSize size) => rows.Exists(row => row.Count >= size.Size);

    public List<WindowSize> GetUsableSizes(List<WindowSize> sizes) =>
        sizes.Where(size => size.Size <= Share && HasSpaceFor(size)).ToList();

    /// <summary>The most windows of one size that the rows and the share allow.</summary>
    public int CountFitting(int size) => Math.Min(Share / size, rows.Sum(row => (row.Count + 1) / (size + 1)));

    /// <summary>Puts each window in the row with the most squares per window, and spreads the windows of a row evenly.</summary>
    /// <returns>The squares of each window.</returns>
    public List<List<Point>> Place(SeededRandom random, int size, int count)
    {
        // Shuffled, so that it is not always the same one that wins between equal rows.
        List<List<Point>> shuffled = rows.OrderBy(_ => random.NextUInt64()).ToList();
        int[] counts = new int[shuffled.Count];

        for (int i = 0; i < count; i++)
        {
            // The most free squares for each window, with the new one. Each window needs a wall square next to it.
            int best = Enumerable.Range(0, shuffled.Count)
                .Where(row => shuffled[row].Count + 1 >= (counts[row] + 1) * (size + 1))
                .MaxBy(row => (double)shuffled[row].Count / (counts[row] + 1));
            counts[best]++;
        }

        return shuffled.SelectMany((row, index) => Spread(row, size, counts[index])).ToList();
    }

    private static IEnumerable<List<Point>> Spread(List<Point> row, int size, int count)
    {
        int left = row.Count - count * size;
        int gap = Math.Max(1, left / (count + 1));

        // All gaps between windows are the same. What cannot be divided goes to the two ends.
        int start = (left - gap * (count - 1)) / 2;
        return Enumerable.Range(0, count).Select(index => row.GetRange(start + index * (size + gap), size));
    }
}
