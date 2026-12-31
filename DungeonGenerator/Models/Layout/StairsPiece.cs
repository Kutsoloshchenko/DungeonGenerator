using System.Drawing;

namespace DungeonGenerator;

/// <summary>The space that is set aside for stairs, walls included. It never grows.</summary>
/// <param name="lower">The lower one of the two floors that the stairs link.</param>
internal sealed class StairsPiece(int lower, Size size) : FloorPiece
{
    public int Lower => lower;

    public override Size Size => size;

    public override Size Largest => size;

    public override bool IsOpen => false;

    public override IEnumerable<GrowingPiece> Growing => [];

    public override int GetShare(bool isWidth) => 0;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed) =>
        placed.Add(new PlacedPiece(this, [Limit(space, size, target)], toCut));
}
