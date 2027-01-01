using System.Drawing;

namespace DungeonGenerator;

/// <summary>One of the four corners of a floor.</summary>
internal sealed record HouseCorner(bool IsRight, bool IsBottom)
{
    public static readonly HouseCorner[] All = [new(false, false), new(true, false), new(false, true), new(true, true)];

    /// <summary>The corner diagonally across.</summary>
    public HouseCorner Opposite => new(!IsRight, !IsBottom);

    /// <summary>The square of a rectangle that is in this corner.</summary>
    public Point GetSquare(Rectangle space) =>
        new(IsRight ? space.Right - 1 : space.Left, IsBottom ? space.Bottom - 1 : space.Top);
}
