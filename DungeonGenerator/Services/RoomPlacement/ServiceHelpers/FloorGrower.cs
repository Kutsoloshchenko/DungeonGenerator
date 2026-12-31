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
            stack.Layouts[floor] = Grow(
                floor, map.GetSpace(floor, stack.Space.Size, other => stack.Layouts[other].Bounds.Size)).Layout;
        }

        return stack;
    }

    private (FloorLayout Layout, Size Size) Grow(int floor, Size start)
    {
        FloorDraft draft = map.Drafts[floor];
        return map.GetGenerator(floor).Grow(map, draft, floor, start, size => map.LayOut(draft, floor, size))
            ?? throw new InvalidOperationException($"Floor {floor} has no size where all of its rooms can be reached.");
    }
}
