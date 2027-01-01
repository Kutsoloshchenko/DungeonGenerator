using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Makes the rooms larger and the floors smaller until they match, the largest floor first. Planning step 11.
/// </summary>
internal sealed class FloorGrower(MapDraft map)
{
    // The spec does not set this number. The first try nearly always works.
    public const int GrowTries = 5;

    /// <returns>
    /// Every floor at its final size, not yet over each other. Without those that <see cref="CorridorStacker"/> finishes.
    /// </returns>
    public FloorStack GrowAndShrink()
    {
        (FloorLayout largest, Size size) = Grow(map.LargestFloor, map.StartSize);
        FloorStack stack = new(map, size) { Layouts = { [map.LargestFloor] = largest } };

        foreach (int floor in map.Floors.Skip(1).Where(floor => map.GetLinker(floor) is not null))
        {
            Size space = map.GetSpace(floor, stack.Space.Size, other => stack.Layouts[other].Bounds.Size);
            stack.Layouts[floor] = (TryGrow(floor, StayOverNeighbor(stack, floor, space)) ?? Grow(floor, space)).Layout;
        }

        return stack;
    }

    /// <summary>
    /// The space of an upper floor without what would stick out over the edge of the floor below it, as far as its rooms can do
    /// without that.
    /// </summary>
    private Size StayOverNeighbor(FloorStack stack, int floor, Size space)
    {
        if (floor < map.LargestFloor)
        {
            return space;
        }

        Size below = stack.Layouts[map.GetNeighbor(floor)].Bounds.Size;
        Size needed = map.Drafts[floor].GetNeededSize();
        return new Size(
            Math.Min(space.Width, Math.Max(below.Width, needed.Width)),
            Math.Min(space.Height, Math.Max(below.Height, needed.Height)));
    }

    private (FloorLayout Layout, Size Size) Grow(int floor, Size start) => TryGrow(floor, start)
        ?? throw new InvalidOperationException($"Floor {floor} has no size where all of its rooms can be reached.");

    private (FloorLayout Layout, Size Size)? TryGrow(int floor, Size start)
    {
        FloorDraft draft = map.Drafts[floor];
        return map.GetGenerator(floor).Grow(map, draft, floor, start, size => map.LayOut(draft, floor, size));
    }
}
