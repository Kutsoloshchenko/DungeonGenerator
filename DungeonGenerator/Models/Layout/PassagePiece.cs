using System.Drawing;

namespace DungeonGenerator;

/// <summary>A corridor without its walls, or a hallway with them. It only grows wider, not longer.</summary>
/// <param name="isStairwell">Whether it is a hallway that is only there for stairs.</param>
internal sealed class PassagePiece(Size size, Predicate<Size> canBe, bool isStairwell = false) : GrowingPiece(size, canBe)
{
    public bool IsStairwell => isStairwell;

    public override Size Largest => Size;

    public override bool IsOpen => true;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed) =>
        placed.Add(new PlacedPiece(this, [space], toCut));

    public override int GetShare(bool isWidth) => 0;
}
