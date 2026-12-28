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
    // More than the excess of all other rooms of a floor.
    private const int SecretWeight = 1000;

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
        FloorOutline.Make(new SeededRandom(outlineSeed), shape, size, pieces.Select(piece => piece.Size).ToList());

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
        Size size = new(1, 1);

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

    /// <summary>Lays the floor out. All spare space is shared between the pieces.</summary>
    /// <returns>Null if a room cannot be reached.</returns>
    public FloorLayout? LayOut(
        SeededRandom random, FloorSplitter splitter, Rectangle space, bool isMirrored, bool isUpsideDown)
    {
        return splitter.MakeLayout(random, space, PlacePieces(space.Size).Select(Move).ToList());

        PlacedPiece Move(PlacedPiece piece) => piece with
        {
            Spaces = piece.Spaces.Select(part => part with
            {
                X = space.X + (isMirrored ? space.Width - part.Right : part.X),
                Y = space.Y + (isUpsideDown ? space.Height - part.Bottom : part.Y)
            }).ToList(),
            ToCut = new Size(isMirrored ? -piece.ToCut.Width : piece.ToCut.Width, isUpsideDown ? -piece.ToCut.Height : piece.ToCut.Height)
        };
    }

    /// <summary>
    /// How many squares the space for the rooms is over their ranges at a size of the floor. A secret room or padding
    /// that is too large gives itself away, so one that cannot be divided counts more than all others together.
    /// </summary>
    public int GetExcess(TypeRules rules, Size size) => PlaceRooms(size).Sum(place =>
    {
        RoomRules rule = rules.GetRoom(place.Piece.Room.Purpose);
        bool isStuck = place.Piece.Room.IsSecret && !RoomPiece.CanDivide(rule, place.Size);
        return RoomPiece.GetExcess(rule, place.Size) + (isStuck ? SecretWeight : 0);
    });

    /// <summary>The space every room gets at a size of the floor.</summary>
    public IEnumerable<(RoomPiece Piece, Size Size)> PlaceRooms(Size size) =>
        from place in PlacePieces(size)
        where place.Piece is RoomPiece
        select ((RoomPiece)place.Piece, place.Spaces.Aggregate(Rectangle.Union).Size);

    private List<PlacedPiece> PlacePieces(Size size)
    {
        List<PlacedPiece> placed = [];

        foreach ((FloorPiece piece, Rectangle part) in pieces.Zip(GetOutline(size).Parts))
        {
            piece.Place(part, Size.Empty, placed);
        }

        return placed;
    }
}
