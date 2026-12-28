using System.Drawing;

namespace DungeonGenerator;

/// <summary>A corridor without its walls, or a hallway with them. It only grows wider, not longer.</summary>
internal sealed class PassagePiece(Size size, Predicate<Size> canBe) : GrowingPiece(size, canBe)
{
    public override Size Largest => Size;

    public override bool IsOpen => true;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed) =>
        placed.Add(new PlacedPiece(this, [space], toCut));

    public override int GetShare(bool isWidth) => 0;
}
