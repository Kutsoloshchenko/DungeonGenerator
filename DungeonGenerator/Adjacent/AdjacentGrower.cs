using System.Drawing;

namespace DungeonGenerator;

/// <summary>Lets the rooms of one floor grow while the floor shrinks, until no spare space is left. Planning step 11.</summary>
/// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
internal sealed class AdjacentGrower(
    long seed, MapDraft map, FloorDraft draft, int floor, Func<Size, FloorLayout?> layOut)
{
    private readonly SeededRandom _random = SeededRandom.ForRoom(seed, GenerationStage.Growth, floor);

    /// <summary>
    /// Lets random rooms grow and halves the spare space, until there is none left. The smallest size always works if
    /// the start does, so a size in between that does not work is skipped.
    /// </summary>
    /// <returns>The last size that works, and what the floor looks like there. Null if there is none.</returns>
    public (FloorLayout Layout, Size Size)? Grow(Size start)
    {
        List<Size> smallest = draft.GetSizes();
        List<Size> bestSizes = smallest;
        (FloorLayout, Size)? best = TrySize(start);
        Size space = start;

        while (map.HalveSpare(draft, floor, space) is var next && next != space)
        {
            if (GrowInto(next, isUntilFull: false) is { } found)
            {
                (best, bestSizes) = (found, draft.GetSizes());
            }

            space = next;
        }

        if (GrowInto(space, isUntilFull: true) is { } full)
        {
            return full;
        }

        draft.Restore(smallest);

        if (TrySize(map.KeepProportions(floor, draft.GetNeededSize(), start)) is { } atSmallest)
        {
            return atSmallest;
        }

        draft.Restore(bestSizes);
        return best;
    }

    /// <summary>Lets rooms grow inside a size of the floor. If no try works, they go back to the sizes before.</summary>
    private (FloorLayout, Size)? GrowInto(Size size, bool isUntilFull)
    {
        List<Size> before = draft.GetSizes();

        for (int i = 0; i < FloorGrower.GrowTries; i++)
        {
            map.GrowRooms(_random, draft, floor, size, isUntilFull);

            if (TrySize(size) is { } found)
            {
                return found;
            }

            draft.Restore(before);
        }

        return null;
    }

    private (FloorLayout, Size)? TrySize(Size size) => layOut(size) is { } result ? (result, size) : null;
}
