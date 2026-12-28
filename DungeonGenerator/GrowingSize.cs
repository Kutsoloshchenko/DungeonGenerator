using System.Drawing;

namespace DungeonGenerator;

/// <summary>The size of a floor, which can grow if the rooms do not fit in it.</summary>
/// <param name="isWidthSet">Whether the caller set the width, so it cannot grow.</param>
/// <param name="isHeightSet">Whether the caller set the height, so it cannot grow.</param>
/// <param name="limits">The floor has to fit in one of these. Null means there is no limit.</param>
[Obsolete(OldWorkflow.Message)]
internal sealed class GrowingSize(
    TypeRules rules, Size size, bool isWidthSet, bool isHeightSet, List<Rectangle>? limits)
{
    private readonly int _largestArea = 2 * size.Width * size.Height;

    public Size Size { get; private set; } = size;

    public bool IsSetByCaller => isWidthSet || isHeightSet;

    /// <summary>Makes one side a square longer. False if the floor cannot grow any more.</summary>
    public bool TryGrow()
    {
        Size wider = Size + new Size(1, 0);
        Size higher = Size + new Size(0, 1);
        (Size shortGrown, Size longGrown) = Size.Width <= Size.Height ? (wider, higher) : (higher, wider);

        // The shorter side grows, unless that takes the floor further from LengthToWidth.
        List<Size> grown = rules.GetLengthMiss(longGrown) < rules.GetLengthMiss(shortGrown)
            ? [longGrown, shortGrown]
            : [shortGrown, longGrown];

        // The spec does not say what happens if the side that should grow has no space left. The other one grows then.
        foreach (Size next in grown.Where(next => !(isWidthSet && next == wider) && !(isHeightSet && next == higher)))
        {
            if (SizePlanner.Fits(next, limits))
            {
                bool isAllowed = next.Width * next.Height <= _largestArea;
                Size = isAllowed ? next : Size;
                return isAllowed;
            }
        }

        return false;
    }
}
