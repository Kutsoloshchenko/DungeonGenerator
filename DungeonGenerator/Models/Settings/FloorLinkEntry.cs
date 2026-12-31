using System.Drawing;

namespace DungeonGenerator;

/// <summary>One kind of stairs or ladder between two floors, and how often it is picked.</summary>
public sealed class FloorLinkEntry
{
    /// <summary>The narrowest space for stairs, so that there is a way past them.</summary>
    private const int NarrowestSpace = 2;

    public FloorLink Item { get; set; }

    /// <summary>How often this kind is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>How many squares wide stairs are. Not used by a ladder.</summary>
    public int Width { get; set; } = 1;

    /// <summary>How many squares long stairs are, with the first and the last step. Not used by a ladder.</summary>
    public int Length { get; set; } = 2;

    /// <summary>The space that is set aside for stairs, with one more square in front. It has shared walls.</summary>
    internal Size GetSpace() => new(Math.Max(Width, NarrowestSpace) + 1, Length + 2);
}
