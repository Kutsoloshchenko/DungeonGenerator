using System.Drawing;

namespace DungeonGenerator;

/// <summary>A place on a floor, and the space something needs there.</summary>
/// <param name="Where">Finds the place on the outline of the floor.</param>
internal sealed record SpaceNeed(Func<FloorOutline, Rectangle> Where, Size Size)
{
    /// <param name="spaceIndex">Which of <see cref="FloorOutline.FloorSpaces"/> the other floor goes in.</param>
    public static SpaceNeed ForFloor(int spaceIndex, Size size) => new(outline => outline.FloorSpaces[spaceIndex], size);
}

/// <summary>A floor with the order of its cuts, before its size is final.</summary>
/// <param name="outlineSeed">The proportions of the floor shape are rolled from this, and stay the same at every size.</param>
/// <param name="pieces">One for each part of the floor shape.</param>
internal sealed class FloorDraft(
    long outlineSeed, FloorShape shape, List<PlannedRoom> rooms, List<FloorPiece> pieces)
{
    public List<PlannedRoom> Rooms => rooms;

    /// <summary>The rooms and passages, which can grow.</summary>
    public List<GrowingPiece> Growing { get; } = pieces.SelectMany(piece => piece.Growing).ToList();

    /// <summary>What the other floors need inside the largest one, by floor number. Empty for the other floors.</summary>
    public Dictionary<int, Size> OtherFloors { get; set; } = [];

    /// <summary>Which of <see cref="FloorOutline.FloorSpaces"/> all other floors go in.</summary>
    public int SpaceIndex { get; set; }

    private IEnumerable<SpaceNeed> Needs => pieces
        .Select((piece, index) => new SpaceNeed(outline => outline.Parts[index], piece.Size))
        .Concat(OtherFloors.Values.Select(size => SpaceNeed.ForFloor(SpaceIndex, size)));

    public FloorOutline GetOutline(Size size) =>
        FloorOutline.Make(new SeededRandom(outlineSeed), shape, size, pieces);

    public bool FitsIn(Size size)
    {
        FloorOutline outline = GetOutline(size);
        return Fits(outline.Smallest, new Rectangle(Point.Empty, size))
            && Needs.All(need => Fits(need.Size, need.Where(outline)));
    }

    /// <summary>The smallest size of this floor.</summary>
    /// <param name="more">Something that has to fit too.</param>
    public Size GetNeededSize(params SpaceNeed[] more)
    {
        List<SpaceNeed> needs = [.. Needs, .. more];

        // A smaller size can never work.
        Size size = new(needs.Max(need => need.Size.Width), needs.Max(need => need.Size.Height));

        // The width of the floor only changes the width of its parts, and the same goes for the height.
        while (true)
        {
            FloorOutline outline = GetOutline(size);
            bool isTooNarrow = outline.Smallest.Width > size.Width
                || needs.Exists(need => need.Size.Width > need.Where(outline).Width);
            bool isTooLow = outline.Smallest.Height > size.Height
                || needs.Exists(need => need.Size.Height > need.Where(outline).Height);

            if (!isTooNarrow && !isTooLow)
            {
                return size;
            }

            size += new Size(isTooNarrow ? 1 : 0, isTooLow ? 1 : 0);
        }
    }

    public static bool Fits(Size size, Rectangle space) => size.Width <= space.Width && size.Height <= space.Height;

    /// <summary>The sizes of all rooms and passages, to go back to.</summary>
    public List<Size> GetSizes() => Growing.Select(piece => piece.Size).ToList();

    /// <summary>Goes back to earlier sizes.</summary>
    public void Restore(List<Size> sizes)
    {
        foreach ((GrowingPiece piece, Size size) in Growing.Zip(sizes))
        {
            piece.Restore(size);
        }
    }

    /// <summary>Lets random rooms and passages grow by a row or column.</summary>
    /// <param name="isUntilFull">Whether all of them grow until none can, instead of about half of them once.</param>
    /// <param name="works">Whether the floor still works after one of them has grown.</param>
    public void Grow(SeededRandom random, bool isUntilFull, Func<bool> works)
    {
        bool hasGrown;

        do
        {
            hasGrown = false;

            foreach (GrowingPiece piece in Growing.OrderBy(_ => random.NextUInt64()).ToList())
            {
                if (isUntilFull || random.NextInt(0, 1) == 0)
                {
                    hasGrown |= piece.TryGrow(random, works);
                }
            }
        }
        while (isUntilFull && hasGrown);
    }

    /// <summary>Lays the floor out. The spare space is shared between the pieces, as far as they can use it.</summary>
    /// <param name="corner">The corner with stairs, which the rooms stay at. Null if there is none.</param>
    /// <returns>Null if a room cannot be reached.</returns>
    public FloorLayout? LayOut(SeededRandom random, FloorSplitter splitter, Size size, HouseCorner? corner)
    {
        FloorOutline outline = GetOutline(size);
        outline = outline with { StairsCorner = corner?.GetSquare(outline.FloorSpaces[SpaceIndex]) };
        return splitter.MakeLayout(random, outline.Parts, PlacePieces(outline));
    }

    /// <summary>
    /// How many squares of a floor with shared walls are over the ranges of its rooms, or in no room at all.
    /// </summary>
    public int GetExcess(TypeRules rules, Size size)
    {
        FloorOutline outline = GetOutline(size);
        List<PlacedPiece> placed = PlacePieces(outline);
        int unused = outline.Parts.Take(pieces.Count).Sum(part => RoomPiece.GetArea(part.Size))
            - placed.SelectMany(piece => piece.Spaces).Sum(space => RoomPiece.GetArea(space.Size));
        return unused + placed.Sum(place => place.Piece is RoomPiece { Room: var room }
            ? RoomPiece.GetExcess(rules.GetRoom(room.Purpose), place.Spaces.Aggregate(Rectangle.Union).Size)
            : 0);
    }

    private List<PlacedPiece> PlacePieces(FloorOutline outline)
    {
        List<PlacedPiece> placed = [];

        foreach ((FloorPiece piece, Rectangle part) in pieces.Zip(outline.Parts))
        {
            Point target = outline.GetMeetingPoint(part);
            piece.Place(FloorPiece.Limit(part, piece.Largest, target), target, Size.Empty, placed);
        }

        return placed;
    }
}
