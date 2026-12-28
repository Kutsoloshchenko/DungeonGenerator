using System.Drawing;

namespace DungeonGenerator;

/// <summary>An L-shaped room, and the room in its missing corner.</summary>
/// <param name="arm">How much larger the L is than its corner: the floor of an arm and one wall. The other is shared.</param>
internal sealed class LShapePiece(RoomPiece room, RoomPiece corner, int arm, bool isLeft, bool isTop) : FloorPiece
{
    public override Size Size => new(
        Math.Max(room.Size.Width, corner.Size.Width + arm), Math.Max(room.Size.Height, corner.Size.Height + arm));

    public override Size Largest => room.GetLargestLike(Size);

    public override bool IsOpen => true;

    public override IEnumerable<GrowingPiece> Growing => [room, corner];

    public override int GetShare(bool isWidth) => isWidth ? Size.Width : Size.Height;

    public override void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed)
    {
        space = Limit(space, Largest, target);
        Rectangle inCorner = new(
            isLeft ? space.Left : space.Right - corner.Size.Width,
            isTop ? space.Top : space.Bottom - corner.Size.Height,
            corner.Size.Width, corner.Size.Height);

        placed.Add(new PlacedPiece(corner, [inCorner], toCut));
        placed.Add(new PlacedPiece(room,
        [
            // The full height beside the corner, and the rest above or below it. They share walls with the corner.
            Rectangle.FromLTRB(
                isLeft ? inCorner.Right - 1 : space.Left, space.Top, isLeft ? space.Right : inCorner.Left + 1, space.Bottom),
            Rectangle.FromLTRB(
                inCorner.Left, isTop ? inCorner.Bottom - 1 : space.Top,
                inCorner.Right, isTop ? space.Bottom : inCorner.Top + 1)
        ], toCut));
    }
}
