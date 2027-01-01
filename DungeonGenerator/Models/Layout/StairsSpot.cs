using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Where stairs stand, measured from a corner that both floors share. It is chosen before the rooms are placed, so the stairs
/// are on the same squares of both floors whatever size those get.
/// </summary>
/// <param name="IsTurned">Whether they stand along the left or right wall, instead of the top or bottom one.</param>
/// <param name="Distance">The squares between the corner and the drawing of the stairs.</param>
/// <param name="IsReversed">Whether the two entrances are swapped.</param>
internal sealed record StairsSpot(FloorLinkEntry Kind, HouseCorner Corner, bool IsTurned, int Distance, bool IsReversed)
{
    /// <summary>How much of the wall is needed, from the corner on.</summary>
    public int Length => Distance + Kind.Length;

    /// <summary>The size of a room with nothing but these stairs and a way past them, with shared walls.</summary>
    public Size RoomSize => (IsTurned ? new Size(Kind.Depth, Length) : new Size(Length, Kind.Depth)) + new Size(1, 1);

    /// <param name="space">The space that has the corner, with shared walls.</param>
    public PlacedLink Place(Rectangle space)
    {
        Size right = new(Corner.IsRight ? -1 : 1, 0);
        Size down = new(0, Corner.IsBottom ? -1 : 1);
        (Size along, Size away) = IsTurned ? (down, right) : (right, down);
        return PlacedLink.MakeStairs(Kind, Corner.GetSquare(WallSplitter.Split(space)) + along * Distance, along, away, IsReversed);
    }
}
