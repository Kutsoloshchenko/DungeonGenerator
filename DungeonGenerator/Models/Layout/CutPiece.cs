using System.Drawing;

namespace DungeonGenerator;

/// <summary>Two pieces next to each other.</summary>
internal sealed class CutPiece(FloorPiece first, FloorPiece second, bool isSideBySide, int sharedWalls) : FloorPiece
{
    public override Size Size => Join(first.Size, second.Size, isSideBySide, sharedWalls);

    public override Size Largest => Join(
        GetLargest(first, second), GetLargest(second, first), isSideBySide, sharedWalls);

    public override bool IsOpen => first.IsOpen || second.IsOpen;

    public override IEnumerable<GrowingPiece> Growing => first.Growing.Concat(second.Growing);

    public override int GetShare(bool isWidth) => isWidth == isSideBySide
        ? first.GetShare(isWidth) + second.GetShare(isWidth)
        : Math.Max(first.GetShare(isWidth), second.GetShare(isWidth));

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed)
    {
        // Along the cut, each side limits itself, because a passage takes all of that length.
        Size size = Largest;
        (Size firstLargest, Size secondLargest) = (GetLargest(first, second), GetLargest(second, first));
        space = Limit(space, isSideBySide ? size with { Height = space.Height } : size with { Width = space.Width }, target);

        int needed = isSideBySide ? first.Size.Width : first.Size.Height;
        int spare = isSideBySide ? space.Width - Size.Width : space.Height - Size.Height;
        int firstShare = first.GetShare(isSideBySide);
        int allShares = firstShare + second.GetShare(isSideBySide);
        int length = needed + (allShares == 0 ? 0 : spare * firstShare / allShares);

        // What one side cannot use goes to the other one.
        length = isSideBySide
            ? Math.Clamp(length, space.Width + sharedWalls - secondLargest.Width, firstLargest.Width)
            : Math.Clamp(length, space.Height + sharedWalls - secondLargest.Height, firstLargest.Height);

        Rectangle firstSpace = isSideBySide ? space with { Width = length } : space with { Height = length };
        Rectangle secondSpace = isSideBySide
            ? Rectangle.FromLTRB(firstSpace.Right - sharedWalls, space.Top, space.Right, space.Bottom)
            : Rectangle.FromLTRB(space.Left, firstSpace.Bottom - sharedWalls, space.Right, space.Bottom);
        Size toSecond = isSideBySide ? new Size(1, 0) : new Size(0, 1);

        // Both sides stay at the cut.
        target = isSideBySide ? target with { X = secondSpace.Left } : target with { Y = secondSpace.Top };

        firstSpace = first.IsOpen ? firstSpace : Limit(firstSpace, firstLargest, target);
        secondSpace = second.IsOpen ? secondSpace : Limit(secondSpace, secondLargest, target);

        // Corridors go first, because each one has to be listed after the corridor it ends at.
        if (second is PassagePiece)
        {
            second.Place(secondSpace, target, Size.Empty - toSecond, placed);
            first.Place(firstSpace, target, toSecond, placed);
        }
        else
        {
            first.Place(firstSpace, target, toSecond, placed);
            second.Place(secondSpace, target, Size.Empty - toSecond, placed);
        }
    }

    /// <summary>
    /// The most space one side can use. Dead ends next to open rooms do not reach further along the cut than those,
    /// because a way in would be missing there. Next to a passage they can, because it is as long as the floor.
    /// </summary>
    private Size GetLargest(FloorPiece side, FloorPiece other)
    {
        Size largest = side.Largest;
        return side.IsOpen || !other.IsOpen || other is PassagePiece ? largest
            : isSideBySide ? largest with { Height = Math.Min(largest.Height, Math.Max(side.Size.Height, other.Largest.Height)) }
            : largest with { Width = Math.Min(largest.Width, Math.Max(side.Size.Width, other.Largest.Width)) };
    }

    public static Size Join(Size first, Size second, bool isSideBySide, int sharedWalls) => isSideBySide
        ? new Size(first.Width + second.Width - sharedWalls, Math.Max(first.Height, second.Height))
        : new Size(Math.Max(first.Width, second.Width), first.Height + second.Height - sharedWalls);
}
