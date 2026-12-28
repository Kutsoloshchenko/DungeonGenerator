using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Lets the rooms of one floor grow while the floor shrinks, until no spare space is left or the rooms cover enough of it.
/// Planning step 11.
/// </summary>
/// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
internal sealed class CorridorGrower(
    long seed, MapDraft map, FloorDraft draft, int floor, Func<Size, FloorLayout?> layOut)
{
    private readonly int? _coverage = floor == map.LargestFloor ? map.Coverage : null;

    /// <summary>
    /// Lets random rooms grow and halves the spare space. If cutting the floor smaller stops working, the last size that
    /// did is used.
    /// </summary>
    /// <returns>The last size that works, and what the floor looks like there. Null if there is none.</returns>
    public (FloorLayout Layout, Size Size)? Grow(Size start)
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Growth, floor);
        Size space = start;
        (FloorLayout, Size)? best = TrySize(start);

        // Rooms that already cover enough of the floor do not need a smaller one.
        while (!IsCovered(space))
        {
            Size next = map.HalveSpare(draft, floor, space);
            bool isLast = next == space;
            List<Size> before = draft.GetSizes();
            (FloorLayout, Size)? found = null;

            for (int i = 0; i < FloorGrower.GrowTries && found is null; i++)
            {
                draft.Restore(before);
                map.GrowRooms(random, draft, floor, next, isUntilFull: isLast && _coverage is null);
                isLast |= IsCovered(next);
                found = TrySize(IsCovered(next) ? EnlargeWhileCovered(next, space) : next);
            }

            if (isLast || (found is null && best is not null))
            {
                return found ?? best;
            }

            if (found is null)
            {
                draft.Restore(before);
            }

            best = found;
            space = next;
        }

        return best;
    }

    private (FloorLayout, Size)? TrySize(Size size) => layOut(size) is { } result ? (result, size) : null;

    /// <summary>Halving can go too far, so this goes back as long as the rooms still cover enough.</summary>
    private Size EnlargeWhileCovered(Size size, Size largest)
    {
        while (size != largest)
        {
            Size spare = largest - size;
            Size larger = size + (spare.Width >= spare.Height ? new Size(1, 0) : new Size(0, 1));

            if (!IsCovered(larger))
            {
                break;
            }

            size = larger;
        }

        return size;
    }

    private bool IsCovered(Size size) => draft.Growing.OfType<RoomPiece>().Sum(room => room.Size.Width * room.Size.Height)
        * 100 / (size.Width * size.Height) >= _coverage;
}
