using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Finishes floors with corridors that are next to another one, so that both have a place for stairs or a ladder in
/// common. The other floors are linked by <see cref="FloorLinker"/>.
/// </summary>
internal sealed class CorridorStacker(long seed, TypeRules rules, MapDraft map, DraftMaker maker)
{
    /// <summary>The squares on a floor that no other ladder can use, because one between two floors has no other place.</summary>
    private readonly Dictionary<int, HashSet<Point>> _reserved = map.Floors.ToDictionary(floor => floor, _ => new HashSet<Point>());

    /// <summary>Finishes a floor inside the largest one, over a place for stairs on the corridor floor next to it.</summary>
    public FloorLayout FinishFloor(MapPlan plan, FloorStack stack, int floor)
    {
        Rectangle space = stack.Space;
        int neighbor = map.GetNeighbor(floor);
        FloorDraft smallest = map.Drafts[floor];
        List<Size> sizes = smallest.GetSizes();

        // A ladder in any room is only used if stairs in an open one do not work, or to reach a hidden floor.
        foreach (bool inAnyRoom in map.IsHidden(floor) ? new[] { true } : [false, true])
        {
            smallest.Restore(sizes);
            HashSet<Point> neighborPlaces =
                [.. GetPlaces(stack.Layouts[neighbor], inAnyRoom).Except(_reserved[neighbor])];

            // Other cuts are only needed if the floor cannot get over the stairs with these. They are always chosen as
            // if the floor goes in the first space of the largest one.
            IEnumerable<FloorDraft> others = maker.CutOther(floor, smallest.Rooms, space.Size, 0);

            foreach (FloorDraft draft in others.Prepend(smallest))
            {
                if (map.GetGenerator(floor).Grow(map, draft, floor, space.Size, size => PlaceOverStairs(draft, size))?.Layout is not { } layout)
                {
                    continue;
                }

                if (inAnyRoom)
                {
                    plan.FloorsWithLadderInAnyRoom.Add(floor);
                }

                // If there is only one place for the ladder between two floors, the next floors cannot use it.
                if (GetPlaces(layout, inAnyRoom).Where(neighborPlaces.Contains).ToList() is [var only])
                {
                    _reserved[floor].Add(only);
                    _reserved[neighbor].Add(only);
                }

                return layout;
            }

            FloorLayout? PlaceOverStairs(FloorDraft draft, Size size)
            {
                if (map.LayOut(draft, floor, size) is not { } layout)
                {
                    return null;
                }

                List<Point> places = GetPlaces(layout, inAnyRoom).ToList();
                List<Point> corners =
                [
                    .. from y in Enumerable.Range(space.Y, space.Height - size.Height + 1)
                       from x in Enumerable.Range(space.X, space.Width - size.Width + 1)
                       where places.Any(place => neighborPlaces.Contains(place + new Size(x, y)))
                       select new Point(x, y)
                ];

                return corners.Count == 0
                    ? null
                    : layout.Move(new Size(SeededRandom.ForRoom(seed, GenerationStage.Growth, floor).Pick(corners)));
            }
        }

        throw new InvalidOperationException($"There is no place for a ladder between floors {floor} and {neighbor}.");

        IEnumerable<Point> GetPlaces(FloorLayout layout, bool inAnyRoom) =>
            Area.FindForStairs(layout.GetAreas(rules), inAnyRoom).SelectMany(area => area.Floor);
    }
}
