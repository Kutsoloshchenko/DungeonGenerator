using System.Drawing;

namespace DungeonGenerator;

/// <summary>Divides the floor of a room into zones of about the same size, one for each light.</summary>
internal static class ZoneSplitter
{
    /// <summary>
    /// Cuts the floor in two, and then each half again, until there are enough zones. It counts squares, so it works for
    /// every room shape.
    /// </summary>
    public static List<HashSet<Point>> Split(HashSet<Point> floor, int zones)
    {
        // A single square cannot be cut, which only matters if nearly every square should have a light.
        if (zones == 1 || floor.Count == 1)
        {
            return [floor];
        }

        Rectangle bounds = SquareGeometry.GetBounds(floor);
        bool isWide = bounds.Width >= bounds.Height;
        int start = isWide ? bounds.Left : bounds.Top;
        int first = zones / 2;

        // The cut where the first half has the share of the squares that is closest to its share of the zones.
        int cut = Enumerable.Range(start + 1, Math.Max(bounds.Width, bounds.Height) - 1)
            .MinBy(line => Math.Abs(floor.Count(square => IsBefore(square, line)) * zones - floor.Count * first));
        ILookup<bool, Point> halves = floor.ToLookup(square => IsBefore(square, cut));

        return [.. Split([.. halves[true]], first), .. Split([.. halves[false]], zones - first)];

        bool IsBefore(Point square, int line) => (isWide ? square.X : square.Y) < line;
    }
}
