using System.Drawing;

namespace DungeonGenerator;

/// <summary>Where a room, corridor, hallway or the space for stairs goes.</summary>
/// <param name="Spaces">One rectangle, or two that together make an L-shape.</param>
/// <param name="ToCut">The side of the cut next to it, as a step towards it. Empty if the floor has no cuts.</param>
internal sealed record PlacedPiece(FloorPiece Piece, List<Rectangle> Spaces, Size ToCut)
{
    /// <summary>Whether a corridor or hallway runs from left to right. It runs along the cut it is in.</summary>
    public bool IsHorizontal => ToCut.Width == 0;

    /// <summary>The size across the direction of a corridor or hallway.</summary>
    public int Width => IsHorizontal ? Piece.Size.Height : Piece.Size.Width;
}
