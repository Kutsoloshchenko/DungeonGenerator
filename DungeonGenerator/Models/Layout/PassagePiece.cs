using System.Drawing;

namespace DungeonGenerator;

/// <summary>A corridor without its walls, or a hallway with them. It only grows wider, not longer.</summary>
/// <param name="stairs">The space for stairs at one end of a hallway, if there is one. The size includes it.</param>
/// <param name="isAtStart">Whether that is the left or top end.</param>
internal sealed class PassagePiece(
    Size size, Predicate<Size> canBe, StairsPiece? stairs = null, bool isAtStart = false) : GrowingPiece(size, canBe)
{
    public override Size Largest => Size;

    public override bool IsOpen => true;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed)
    {
        if (stairs is not null)
        {
            // It runs along the cut. The two share a wall.
            Size along = toCut.Width == 0 ? new Size(1, 0) : new Size(0, 1);
            int length = (toCut.Width == 0 ? stairs.Size.Width : stairs.Size.Height) - 1;
            Rectangle rest = new(isAtStart ? space.Location + along * length : space.Location, space.Size - along * length);
            Point end = isAtStart ? space.Location : space.Location + (space.Size - stairs.Size);
            stairs.Place(new Rectangle(end, stairs.Size), target, toCut, placed);
            space = rest;
        }

        placed.Add(new PlacedPiece(this, [space], toCut));
    }

    public override int GetShare(bool isWidth) => 0;
}
