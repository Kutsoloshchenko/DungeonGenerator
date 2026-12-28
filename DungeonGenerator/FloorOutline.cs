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
    public Size Smallest { get; private init; }

    /// <summary>Lays the shape out on the whole map, turned and mirrored at random.</summary>
    /// <param name="partSizes">
    /// What the rooms of each part need. The wings of a UShape follow it. Without it they have a fixed share of the map.
    /// </param>
    // The spec says how much of the map a shape covers, but not its proportions. They are rolled so that
    // the covered share stays the same and no part gets too narrow.
    public static FloorOutline Make(
        SeededRandom random, FloorShape shape, Size map, List<Size>? partSizes = null)
    {
        bool isTurned = random.NextInt(0, 1) == 0;
        bool isMirrored = random.NextInt(0, 1) == 0;
        bool isUpsideDown = random.NextInt(0, 1) == 0;

        // Positions of walls, counted from the top left. The last ones are the outer walls.
        int right = (isTurned ? map.Height : map.Width) - 1;
        int bottom = (isTurned ? map.Width : map.Height) - 1;

        Size smallest = new(1, 1);

        (List<Rectangle> parts, List<Rectangle> floorSpaces) = shape switch
        {
            FloorShape.LShape => MakeL(random.NextInt(35, 65)),
            FloorShape.TShape => MakeT(random.NextInt(30, 50)),
            FloorShape.UShape when partSizes is not null => MakeFittedU([.. partSizes.Select(size => isTurned ? Turn(size) : size)]),
            FloorShape.UShape => MakeFixedU(random.NextInt(50, 70)),
            _ => ([Between(0, 0, right, bottom)], [Between(0, 0, right, bottom)])
        };

        return new FloorOutline(parts.Select(TurnAndMirror).ToList(), floorSpaces.Select(TurnAndMirror).ToList())
        {
            Smallest = isTurned ? Turn(smallest) : smallest
        };

        // The top right corner is missing, a quarter of the map.
        (List<Rectangle>, List<Rectangle>) MakeL(int missingWidth)
        {
            int x = right - Percent(right, missingWidth);
            int y = Percent(bottom, 2500 / missingWidth);
            return ([Between(0, 0, x, bottom), Between(x, y, right, bottom)],
                [Between(0, 0, x, bottom), Between(0, y, right, bottom)]);
        }

        // A bar at the top and a stem below its middle.
        (List<Rectangle>, List<Rectangle>) MakeT(int barHeight)
        {
            int y = Percent(bottom, barHeight);
            int stem = Percent(right, 100 * (70 - barHeight) / (100 - barHeight));
            int x = (right - stem) / 2;
            return ([Between(0, 0, right, y), Between(x, y, x + stem, bottom)],
                [Between(0, 0, right, y), Between(x, 0, x + stem, bottom)]);
        }

        // The middle of the top side is missing, a quarter of the map.
        (List<Rectangle>, List<Rectangle>) MakeFixedU(int missingHeight)
        {
            int leg = (right - Percent(right, 2500 / missingHeight)) / 2;
            return MakeU(Percent(bottom, missingHeight), leg, 0, leg, 0);
        }

        // Each wing is as wide as its rooms need. Spare height is shared between the wings and the middle part.
        (List<Rectangle>, List<Rectangle>) MakeFittedU(List<Size> sizes)
        {
            // Counted from wall to wall, because the parts share walls. A part without rooms yet needs nothing.
            Size[] lengths = Enumerable.Range(0, 3)
                .Select(part => part < sizes.Count ? sizes[part] - new Size(1, 1) : Size.Empty)
                .ToArray();
            (Size middle, Size first, Size second) = (lengths[0], lengths[1], lengths[2]);
            int wingHeight = Math.Max(first.Height, second.Height);
            smallest = new Size(
                Math.Max(middle.Width, first.Width + 1 + SmallestGap + second.Width) + 1, middle.Height + wingHeight + 1);

            int extra = Math.Max(0, bottom - middle.Height - wingHeight) * wingHeight
                / Math.Max(1, middle.Height + wingHeight);
            int y = wingHeight + extra;
            return MakeU(y, first.Width, wingHeight - first.Height, second.Width, wingHeight - second.Height);
        }

        // The middle part at the bottom, and a wing at each end of it.
        (List<Rectangle>, List<Rectangle>) MakeU(int y, int firstWidth, int firstTop, int secondWidth, int secondTop) =>
            ([Between(0, y, right, bottom), Between(0, firstTop, firstWidth, y), Between(right - secondWidth, secondTop, right, y)],
                [Between(0, y, right, bottom), Between(0, firstTop, firstWidth, bottom),
                    Between(right - secondWidth, secondTop, right, bottom)]);

        Rectangle TurnAndMirror(Rectangle part)
        {
            part.X = isMirrored ? right + 1 - part.Right : part.X;
            part.Y = isUpsideDown ? bottom + 1 - part.Bottom : part.Y;
            return isTurned ? Turn(part) : part;
        }
    }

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

    /// <summary>One for each rectangle the shape is made of. A single rectangle works without one.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static int GetOpenRoomsNeeded(FloorShape shape) =>
        shape == FloorShape.Rectangle ? 0 : GetRoomsNeeded(shape);

    /// <summary>How much of the map a floor shape covers. This is part of what the shapes mean.</summary>
    [Obsolete(OldWorkflow.Message)]
    public static int GetCoveredPercent(FloorShape shape) => shape switch
    {
        FloorShape.LShape => 75,
        FloorShape.TShape => 70,
        FloorShape.UShape => 75,
        _ => 100
    };

    /// <summary>Swaps the horizontal and vertical direction.</summary>
    public static Rectangle Turn(Rectangle rectangle) =>
        new(rectangle.Y, rectangle.X, rectangle.Height, rectangle.Width);

    private static Size Turn(Size size) => new(size.Height, size.Width);

    /// <summary>The rectangle with its walls on these positions.</summary>
    private static Rectangle Between(int left, int top, int right, int bottom) =>
        Rectangle.FromLTRB(left, top, right + 1, bottom + 1);

    private static int Percent(int value, int percent) => (value * percent + 50) / 100;
}
