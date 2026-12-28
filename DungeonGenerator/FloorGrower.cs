using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Makes the rooms larger and the floors smaller until they match, the largest floor first. Planning step 11.
/// </summary>
internal sealed class FloorGrower(long seed, MapDraft map, CorridorGrower corridors)
{
    // The spec does not set this number. The first try nearly always works.
    public const int GrowTries = 5;

    /// <returns>Where every floor and its rooms are on the map.</returns>
    public FloorStack.Placed GrowAndShrink(MapPlan plan)
    {
        (plan.BottomFloor, plan.TopFloor) = (map.Floors.Min(), map.Floors.Max());
        FloorStack.Placed done = new([], []);
        Rectangle space = FinishLargestFloor(plan, done);

        foreach (int floor in map.Floors.Skip(1))
        {
            if (map.Stack.Links(floor, map.GetNeighbor(floor)))
            {
                FinishLinkedFloor(done, floor, space);
            }
            else
            {
                done.Layouts[floor] = corridors.FinishFloor(plan, done, floor, space);
            }
        }

        return done;
    }

    /// <returns>The space inside the largest floor that all others go in.</returns>
    private Rectangle FinishLargestFloor(MapPlan plan, FloorStack.Placed done)
    {
        FloorDraft draft = map.Largest;
        (FloorStack.Placed placed, Size size) = Grow(draft, map.LargestFloor, map.StartSize,
            size => map.StackAll(map.Drafts, size, draft.SpaceIndex))!.Value;

        (plan.Width, plan.Height) = (size.Width, size.Height);
        done.Layouts[map.LargestFloor] = placed.Layouts[map.LargestFloor];
        return draft.GetOutline(size).FloorSpaces[draft.SpaceIndex];
    }

    /// <summary>Finishes a floor inside the largest one, with its stairs or ladder over those of the floor next to it.</summary>
    private void FinishLinkedFloor(FloorStack.Placed done, int floor, Rectangle space)
    {
        int neighbor = map.GetNeighbor(floor);
        int lower = Math.Min(floor, neighbor);

        // This always works, because the floors before this one were only finished in a way where its smallest size does.
        FloorStack.Placed placed = Grow(map.Drafts[floor], floor, space.Size,
            size => map.StackRest(map.Drafts, done, space, floor, size))?.Result
            ?? throw new InvalidOperationException(
                $"There is no place for stairs or a ladder between floors {floor} and {neighbor}.");

        done.Layouts[floor] = placed.Layouts[floor];
        done.Links[lower] = placed.Links[lower];
    }

    /// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
    /// <returns>What <paramref name="layOut"/> gave for the last size that works. Null if there is none.</returns>
    private (T Result, Size Size)? Grow<T>(FloorDraft draft, int floor, Size start, Func<Size, T?> layOut) where T : class =>
        map.GetSplitter(floor).SharesWalls
            ? GrowSharedWalls(draft, floor, start, layOut)
            : corridors.Grow(draft, floor, start, layOut);

    /// <summary>
    /// Lets random rooms grow and halves the spare space, until there is none left. The smallest size always works if
    /// the start does, so a size in between that does not work is skipped.
    /// </summary>
    private (T Result, Size Size)? GrowSharedWalls<T>(
        FloorDraft draft, int floor, Size start, Func<Size, T?> layOut) where T : class
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Growth, floor);
        List<Size> smallest = draft.GetSizes();
        List<Size> bestSizes = smallest;
        (T, Size)? best = TrySize(start);
        Size space = start;

        while (true)
        {
            Size next = map.HalveSpare(draft, floor, space);
            bool isLast = next == space;

            (T, Size)? found = GrowInto(next, isLast);

            if (isLast)
            {
                return found ?? TrySmallest() ?? UseBest();
            }

            if (found is not null)
            {
                (best, bestSizes) = (found, draft.GetSizes());
            }

            space = next;
        }

        // Goes back to the sizes before if no try works.
        (T, Size)? GrowInto(Size size, bool isUntilFull)
        {
            List<Size> before = draft.GetSizes();

            for (int i = 0; i < GrowTries; i++)
            {
                map.GrowRooms(random, draft, floor, size, isUntilFull);

                if (TrySize(size) is { } found)
                {
                    return found;
                }

                draft.Restore(before);
            }

            return null;
        }

        (T, Size)? TrySmallest()
        {
            draft.Restore(smallest);
            return TrySize(map.KeepProportions(floor, draft.GetNeededSize(), start));
        }

        (T, Size)? UseBest()
        {
            draft.Restore(bestSizes);
            return best;
        }

        (T, Size)? TrySize(Size size) => layOut(size) is { } result ? (result, size) : null;
    }
}
