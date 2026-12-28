using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// A part of a floor that is cut into rooms: one room, a corridor or hallway, or two pieces with a cut between them.
/// The order of the cuts never changes. The size a piece needs follows from the rooms in it, so a room that grows
/// moves the cuts, and rooms never run into each other.
/// </summary>
internal abstract class FloorPiece
{
    /// <summary>The smallest space that everything in it fits in, walls included.</summary>
    public abstract Size Size { get; }

    /// <summary>
    /// The most space it can use. For a passage, that is only true across its direction: it is as long as its neighbors.
    /// </summary>
    public abstract Size Largest { get; }

    /// <summary>Whether something in it leads on to other rooms.</summary>
    public abstract bool IsOpen { get; }

    /// <summary>The rooms and passages in it, which can grow.</summary>
    public abstract IEnumerable<GrowingPiece> Growing { get; }

    /// <summary>How much of the spare space it takes compared to other pieces. A corridor or hallway takes none.</summary>
    public abstract int GetShare(bool isWidth);

    /// <summary>
    /// Divides a space of at least <see cref="Size"/>, and adds the place of every room and passage. What is more than
    /// <see cref="Largest"/> stays empty.
    /// </summary>
    /// <param name="target">
    /// A piece that does not fill its space is as close to this as possible. Neighbors have the same one along the wall
    /// they share, so they still meet there.
    /// </param>
    /// <param name="toCut">The side of the last cut, as a step towards it.</param>
    public abstract void Place(Rectangle space, Point target, Size toCut, List<PlacedPiece> placed);

    /// <summary>The part of a space that something with a largest size takes, as close to the target as possible.</summary>
    public static Rectangle Limit(Rectangle space, Size largest, Point target)
    {
        Size size = new(Math.Min(space.Width, largest.Width), Math.Min(space.Height, largest.Height));
        return new Rectangle(
            Math.Clamp(target.X - size.Width / 2, space.Left, space.Right - size.Width),
            Math.Clamp(target.Y - size.Height / 2, space.Top, space.Bottom - size.Height),
            size.Width, size.Height);
    }

    /// <summary>Every way to put two pieces next to each other that needs no more space than another one.</summary>
    /// <param name="first">The ways to lay out the first piece.</param>
    /// <param name="sharedWalls">1 if the pieces share the wall between them, 0 if not.</param>
    public static List<FloorPiece> Combine(
        List<FloorPiece> first, List<FloorPiece> second, bool isSideBySide, int sharedWalls)
    {
        List<(FloorPiece Piece, Size Size)> seconds = second.Select(piece => (piece, piece.Size)).ToList();
        return KeepSmallest(
            from one in first.Select(piece => (Piece: piece, piece.Size)).ToList()
            from other in seconds
            select ((FloorPiece)new CutPiece(one.Piece, other.Piece, isSideBySide, sharedWalls),
                CutPiece.Join(one.Size, other.Size, isSideBySide, sharedWalls)));
    }

    public static List<FloorPiece> KeepSmallest(IEnumerable<FloorPiece> pieces) =>
        KeepSmallest(pieces.Select(piece => (piece, piece.Size)));

    /// <summary>Drops every piece that is not smaller than another one in at least one direction.</summary>
    private static List<FloorPiece> KeepSmallest(IEnumerable<(FloorPiece Piece, Size Size)> pieces)
    {
        List<FloorPiece> smallest = [];
        int lowest = int.MaxValue;

        foreach ((FloorPiece piece, Size size) in pieces.OrderBy(pair => pair.Size.Width).ThenBy(pair => pair.Size.Height))
        {
            if (size.Height < lowest)
            {
                smallest.Add(piece);
                lowest = size.Height;
            }
        }

        return smallest;
    }
}
