using System.Drawing;

namespace DungeonGenerator;

/// <summary>The part of growing and shrinking that is only for floors with corridors.</summary>
internal sealed class CorridorGrower(long seed, TypeRules rules, MapDraft map, DraftMaker maker)
{
    /// <summary>The squares on a floor that no other ladder can use, because one between two floors has no other place.</summary>
    private readonly Dictionary<int, HashSet<Point>> _reserved = map.Floors.ToDictionary(floor => floor, _ => new HashSet<Point>());

    /// <summary>
    /// Lets random rooms grow and halves the spare space, until there is none left or the rooms cover enough of the
    /// floor. If cutting it smaller stops working, the last size that did is used.
    /// </summary>
    /// <param name="layOut">Lays the floor out at a size. Null if that does not work.</param>
    /// <returns>What <paramref name="layOut"/> gave for the last size that works. Null if there is none.</returns>
    public (T Result, Size Size)? Grow<T>(FloorDraft draft, int floor, Size start, Func<Size, T?> layOut) where T : class
    {
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Growth, floor);
        int? coverage = floor == map.LargestFloor ? map.Coverage : null;
        Size space = start;
        (T, Size)? best = TrySize(start);

        // Rooms that already cover enough of the floor do not need a smaller one.
        while (!IsCovered(space))
        {
            Size next = map.HalveSpare(draft, floor, space);
            bool isLast = next == space;
            List<Size> before = draft.GetSizes();
            (T, Size)? found = null;

            for (int i = 0; i < FloorGrower.GrowTries && found is null; i++)
            {
                draft.Restore(before);
                map.GrowRooms(random, draft, floor, next, isUntilFull: isLast && coverage is null);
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

        (T, Size)? TrySize(Size size) => layOut(size) is { } result ? (result, size) : null;

        // Halving can go too far, so this goes back as long as the rooms still cover enough.
        Size EnlargeWhileCovered(Size size, Size largest)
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

        bool IsCovered(Size size) => draft.Growing.OfType<RoomPiece>().Sum(room => room.Size.Width * room.Size.Height)
            * 100 / (size.Width * size.Height) >= coverage;
    }

    /// <summary>Finishes a floor inside the largest one, over a place for stairs on the corridor floor next to it.</summary>
    /// <param name="space">Where the floor has to stay inside.</param>
    public FloorLayout FinishFloor(MapPlan plan, FloorStack.Placed done, int floor, Rectangle space)
    {
        int neighbor = map.GetNeighbor(floor);
        FloorDraft smallest = map.Drafts[floor];
        List<Size> sizes = smallest.GetSizes();

        // A ladder in any room is only used if stairs in an open one do not work, or to reach a hidden floor.
        foreach (bool inAnyRoom in map.IsHidden(floor) ? new[] { true } : [false, true])
        {
            smallest.Restore(sizes);
            HashSet<Point> neighborPlaces =
                [.. done.Layouts[neighbor].GetPlacesForStairs(rules, inAnyRoom).Except(_reserved[neighbor])];

            // Other cuts are only needed if the floor cannot get over the stairs with these. They are always chosen as
            // if the floor goes in the first space of the largest one.
            IEnumerable<FloorDraft> others = maker.CutOther(floor, smallest.Rooms, space.Size, 0)
                .Where(draft => map.CanStack(draft, floor, map.StartSize, map.Largest.SpaceIndex));

            foreach (FloorDraft draft in others.Prepend(smallest))
            {
                if (Grow(draft, floor, space.Size, size => PlaceOverStairs(draft, size))?.Result is not { } layout)
                {
                    continue;
                }

                if (inAnyRoom)
                {
                    plan.FloorsWithLadderInAnyRoom.Add(floor);
                }

                // If there is only one place for the ladder between two floors, the next floors cannot use it.
                if (layout.GetPlacesForStairs(rules, inAnyRoom).Where(neighborPlaces.Contains).ToList() is [var only])
                {
                    _reserved[floor].Add(only);
                    _reserved[neighbor].Add(only);
                }

                return layout;
            }

            FloorLayout? PlaceOverStairs(FloorDraft draft, Size size)
            {
                if (map.LayOut(draft, floor, new Rectangle(Point.Empty, size)) is not { } layout)
                {
                    return null;
                }

                HashSet<Point> places = layout.GetPlacesForStairs(rules, inAnyRoom);
                List<Point> corners =
                [
                    .. from y in Enumerable.Range(space.Y, space.Height - size.Height + 1)
                       from x in Enumerable.Range(space.X, space.Width - size.Width + 1)
                       where places.Any(place => neighborPlaces.Contains(place + new Size(x, y)))
                       select new Point(x, y)
                ];

                return corners.Count == 0
                    ? null
                    : map.LayOut(draft, floor, new Rectangle(
                        SeededRandom.ForRoom(seed, GenerationStage.Growth, floor).Pick(corners), size));
            }
        }

        throw new InvalidOperationException($"There is no place for a ladder between floors {floor} and {neighbor}.");
    }
}
