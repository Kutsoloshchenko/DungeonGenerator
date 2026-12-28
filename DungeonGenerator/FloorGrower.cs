using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Makes the rooms larger and the floors smaller until they match, the largest floor first. Planning step 11.
/// </summary>
internal sealed class FloorGrower(MapDraft map, CorridorStacker corridors)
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
        (FloorStack.Placed placed, Size size) = map.GetWorkflow(map.LargestFloor).Grow(map, draft, map.LargestFloor, map.StartSize,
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
        FloorStack.Placed placed = map.GetWorkflow(floor).Grow(map, map.Drafts[floor], floor, space.Size,
            size => map.StackRest(map.Drafts, done, space, floor, size))?.Result
            ?? throw new InvalidOperationException(
                $"There is no place for stairs or a ladder between floors {floor} and {neighbor}.");

        done.Layouts[floor] = placed.Layouts[floor];
        done.Links[lower] = placed.Links[lower];
    }
}
