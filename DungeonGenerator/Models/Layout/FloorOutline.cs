using System.Drawing;

namespace DungeonGenerator;

/// <summary>Where a floor shape lies on the map.</summary>
/// <param name="Parts">The rectangles that are cut into rooms. They only share walls.</param>
/// <param name="FloorSpaces">
/// Where the other floors can go: the largest rectangles that fit inside the shape. They can overlap.
/// </param>
internal sealed record FloorOutline(List<Rectangle> Parts, List<Rectangle> FloorSpaces)
{
    /// <summary>How many empty squares there are at least between the walls of the two wings of a UShape.</summary>
    private const int SmallestGap = 1;

    /// <summary>
    /// The least the shape itself needs, for a UShape that follows its rooms. The parts can need more than this.
    /// </summary>
    public Size Smallest { get; private init; } = new(1, 1);

    /// <summary>One of the corners of the map, at random.</summary>
    private Point Corner { get; init; }

    /// <summary>The corner with stairs. Null if there is none.</summary>
    public Point? StairsCorner { get; init; }

    /// <summary>
    /// Where the rooms of a part gather if they do not fill it: the middle of the wall it shares with the other parts. A
    /// shape with one part has a corner for this. With stairs, it is as close to those as possible.
    /// </summary>
    public Point GetMeetingPoint(Rectangle part)
    {
        List<Rectangle> walls = Parts.Where(other => other != part).Select(other => Rectangle.Intersect(other, part))
            .Where(wall => wall.Width > 1 || wall.Height > 1).ToList();

        if (walls.Count == 0)
        {
            return StairsCorner ?? Corner;
        }

        Rectangle all = walls.Aggregate(Rectangle.Union);
        return StairsCorner is { } stairs
            ? new Point(Math.Clamp(stairs.X, all.Left, all.Right - 1), Math.Clamp(stairs.Y, all.Top, all.Bottom - 1))
            : new Point(all.X + all.Width / 2, all.Y + all.Height / 2);
    }

    /// <summary>The number of the part that has a corner of a space. It is -1 if the shape has no corner there.</summary>
    public int FindPart(Rectangle space, HouseCorner corner)
    {
        Point square = corner.GetSquare(space);
        List<Rectangle> parts = Parts.Where(part => part.Contains(square)).ToList();
        return parts.Count == 1 && corner.GetSquare(parts[0]) == square ? Parts.IndexOf(parts[0]) : -1;
    }

    /// <summary>Lays the shape out on the whole map, turned and mirrored at random.</summary>
    /// <param name="pieces">
    /// The rooms of each part. The wings of a UShape follow them. Without them they have a fixed share of the map.
    /// </param>
    // The spec says how much of the map a shape covers, but not its proportions. They are rolled so that
    // the covered share stays the same and no part gets too narrow.
    public static FloorOutline Make(
        SeededRandom random, FloorShape shape, Size map, List<FloorPiece>? pieces = null)
    {
        bool isTurned = random.NextInt(0, 1) == 0;
        bool isMirrored = random.NextInt(0, 1) == 0;
        bool isUpsideDown = random.NextInt(0, 1) == 0;

        // Positions of walls, counted from the top left. The last ones are the outer walls.
        int right = (isTurned ? map.Height : map.Width) - 1;
        int bottom = (isTurned ? map.Width : map.Height) - 1;

        FloorOutline outline = shape switch
        {
            FloorShape.LShape => MakeL(right, bottom, random.NextInt(35, 65)),
            FloorShape.TShape => MakeT(right, bottom, random.NextInt(30, 50)),
            FloorShape.UShape when pieces is not null => MakeFittedU(right, bottom,
                [.. pieces.Select(piece => TurnSize(piece.Size))], TurnSize(pieces.FirstOrDefault()?.Largest ?? map).Width),
            FloorShape.UShape => MakeFixedU(right, bottom, random.NextInt(50, 70)),
            _ => new FloorOutline([Between(0, 0, right, bottom)], [Between(0, 0, right, bottom)])
        };

        return new FloorOutline(outline.Parts.Select(TurnAndMirror).ToList(), outline.FloorSpaces.Select(TurnAndMirror).ToList())
        {
            Smallest = TurnSize(outline.Smallest),
            Corner = TurnAndMirror(new Rectangle(0, 0, 1, 1)).Location
        };

        Size TurnSize(Size size) => isTurned ? new Size(size.Height, size.Width) : size;

        Rectangle TurnAndMirror(Rectangle part)
        {
            part.X = isMirrored ? right + 1 - part.Right : part.X;
            part.Y = isUpsideDown ? bottom + 1 - part.Bottom : part.Y;
            return isTurned ? Turn(part) : part;
        }
    }

    /// <summary>The top right corner is missing, a quarter of the map.</summary>
    /// <param name="missingWidth">In percent, like the other proportions here.</param>
    private static FloorOutline MakeL(int right, int bottom, int missingWidth)
    {
        int x = right - Percent(right, missingWidth);
        int y = Percent(bottom, 2500 / missingWidth);
        return new FloorOutline(
            [Between(0, 0, x, bottom), Between(x, y, right, bottom)],
            [Between(0, 0, x, bottom), Between(0, y, right, bottom)]);
    }

    /// <summary>A bar at the top and a stem below its middle.</summary>
    private static FloorOutline MakeT(int right, int bottom, int barHeight)
    {
        int y = Percent(bottom, barHeight);
        int stem = Percent(right, 100 * (70 - barHeight) / (100 - barHeight));
        int x = (right - stem) / 2;
        return new FloorOutline(
            [Between(0, 0, right, y), Between(x, y, x + stem, bottom)],
            [Between(0, 0, right, y), Between(x, 0, x + stem, bottom)]);
    }

    /// <summary>The middle of the top side is missing, a quarter of the map.</summary>
    private static FloorOutline MakeFixedU(int right, int bottom, int missingHeight)
    {
        int wing = (right - Percent(right, 2500 / missingHeight)) / 2;
        return MakeU(right, bottom, Percent(bottom, missingHeight), 0, right, new Point(wing, 0), new Point(wing, 0));
    }

    /// <summary>Each wing is as wide as its rooms need. Spare height is shared between the wings and the middle part.</summary>
    /// <param name="sizes">What the rooms of the middle part and the two wings need.</param>
    /// <param name="widestMiddle">The most width that the rooms of the middle part can use.</param>
    private static FloorOutline MakeFittedU(int right, int bottom, List<Size> sizes, int widestMiddle)
    {
        // Counted from wall to wall, because the parts share walls. A part without rooms yet needs nothing.
        Size[] lengths = Enumerable.Range(0, 3)
            .Select(part => part < sizes.Count ? sizes[part] - new Size(1, 1) : Size.Empty)
            .ToArray();
        (Size middle, Size first, Size second) = (lengths[0], lengths[1], lengths[2]);
        int wingHeight = Math.Max(first.Height, second.Height);
        int wingsWidth = first.Width + 1 + SmallestGap + second.Width;

        int extra = Math.Max(0, bottom - middle.Height - wingHeight) * wingHeight
            / Math.Max(1, middle.Height + wingHeight);

        // The wings do not stand further out than the rooms of the middle part reach.
        int width = Math.Min(right, Math.Max(wingsWidth, widestMiddle - 1));
        int left = (right - width) / 2;
        FloorOutline outline = MakeU(right, bottom, wingHeight + extra, left, left + width,
            new Point(first.Width, wingHeight - first.Height), new Point(second.Width, wingHeight - second.Height));

        return outline with
        {
            Smallest = new Size(
                Math.Max(middle.Width, wingsWidth) + 1, middle.Height + wingHeight + 1)
        };
    }

    /// <summary>The middle part at the bottom, and two wings on top of it.</summary>
    /// <param name="y">Where the wings meet the middle part.</param>
    /// <param name="start">Where the left wing starts.</param>
    /// <param name="end">Where the right wing ends.</param>
    /// <param name="first">The width of the left wing, and where its top is.</param>
    /// <param name="second">The same for the right wing.</param>
    private static FloorOutline MakeU(int right, int bottom, int y, int start, int end, Point first, Point second) => new(
        [Between(0, y, right, bottom), Between(start, first.Y, start + first.X, y), Between(end - second.X, second.Y, end, y)],
        [Between(0, y, right, bottom), Between(start, first.Y, start + first.X, bottom), Between(end - second.X, second.Y, end, bottom)]);

    /// <summary>The spaces for the other floors, the largest one first.</summary>
    public List<Rectangle> GetFloorSpacesBySize() =>
        FloorSpaces.OrderByDescending(space => space.Width * space.Height).ToList();

    /// <summary>How many rooms the largest floor needs for a shape. If it is more than one, one of them has to be open.</summary>
    public static int GetRoomsNeeded(FloorShape shape) => shape switch
    {
        FloorShape.None or FloorShape.Rectangle => 1,
        FloorShape.UShape => 3,
        _ => 2
    };

    /// <summary>Swaps the horizontal and vertical direction.</summary>
    public static Rectangle Turn(Rectangle rectangle) =>
        new(rectangle.Y, rectangle.X, rectangle.Height, rectangle.Width);

    /// <summary>The rectangle with its walls on these positions.</summary>
    private static Rectangle Between(int left, int top, int right, int bottom) =>
        Rectangle.FromLTRB(left, top, right + 1, bottom + 1);

    private static int Percent(int value, int percent) => (value * percent + 50) / 100;
}
