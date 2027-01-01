using System.Drawing;

namespace DungeonGenerator;

/// <summary>Every floor of a map before its size is final, and what the planning steps share.</summary>
internal sealed class MapDraft
{
    private readonly long _seed;
    private readonly FloorGenerators _generators;

    public MapDraft(long seed, TypeRules rules, FloorGenerators generators, MapRooms rooms)
    {
        (_seed, Rules, _generators, Rooms) = (seed, rules, generators, rooms);
        LargestFloor = rooms.Floors.Largest;
        Shape = GetGenerator(LargestFloor).GetFloorShapes().Count > 0 ? rooms.Floors.Shape : FloorShape.Rectangle;
        Coverage = GetGenerator(LargestFloor).RollCoverage(SeededRandom.ForStage(seed, GenerationStage.Coverage));
    }

    public TypeRules Rules { get; }

    public MapRooms Rooms { get; }

    public int LargestFloor { get; }

    /// <summary>The shape of the largest floor. All others are rectangles.</summary>
    public FloorShape Shape { get; }

    /// <summary>The largest floor stops shrinking once its rooms cover this much of it, in percent. Null if it does not.</summary>
    public int? Coverage { get; }

    /// <summary>
    /// The number of every floor with rooms, extra ones included. The largest one is first, then the ones closest to it.
    /// </summary>
    // An extra floor is gone once all of its rooms are left out.
    public List<int> Floors => Rooms.All.Select(room => room.Floor).Distinct()
        .OrderBy(floor => Math.Abs(floor - LargestFloor)).ThenBy(floor => floor)
        .ToList();

    /// <summary>
    /// Where stairs stand on both floors, by the number of the lower one. <see cref="StairsPlanner"/> chooses it. Any other
    /// pair of floors gets a ladder, or has corridors.
    /// </summary>
    public Dictionary<int, StairsSpot> Stairs { get; } = [];

    /// <summary>The floors that are placed at their smallest, by floor number.</summary>
    public Dictionary<int, FloorDraft> Drafts { get; } = [];

    public FloorDraft Largest => Drafts[LargestFloor];

    /// <summary>The size the floors start with, before they shrink. <see cref="StartSizeChooser"/> sets it.</summary>
    public Size StartSize { get; set; }

    public FloorGeneratorService GetGenerator(int floor) => _generators.Get(floor);

    /// <summary>The floor next to it, on the side of the largest one.</summary>
    public int GetNeighbor(int floor) => floor + Math.Sign(LargestFloor - floor);

    public bool IsHidden(int floor) => MapRooms.IsHidden(Rooms.GetRooms(floor));

    /// <summary>The number of the lower one of a floor and its neighbor.</summary>
    public int GetLower(int floor) => Math.Min(floor, GetNeighbor(floor));

    /// <summary>The stairs on a floor.</summary>
    public List<StairsSpot> GetStairs(int floor) => new[] { floor - 1, floor }.Where(Stairs.ContainsKey).Select(lower => Stairs[lower]).ToList();

    /// <summary>
    /// How large a floor can get. All floors stay inside the largest one, and stairs hold a floor in a corner of its neighbor.
    /// So it can only be larger than its neighbor on a side where that is in the same corner itself.
    /// </summary>
    /// <param name="space">The space inside the largest floor.</param>
    /// <param name="getSize">The size of a floor that is closer to the largest one.</param>
    public Size GetSpace(int floor, Size space, Func<int, Size> getSize)
    {
        int neighbor = GetNeighbor(floor);

        if (neighbor == LargestFloor || !Stairs.TryGetValue(GetLower(floor), out StairsSpot? stairs))
        {
            return space;
        }

        HouseCorner? inner = Stairs.GetValueOrDefault(GetLower(neighbor))?.Corner;
        Size around = GetSpace(neighbor, space, getSize);
        return new Size(
            inner?.IsRight == stairs.Corner.IsRight ? around.Width : getSize(neighbor).Width,
            inner?.IsBottom == stairs.Corner.IsBottom ? around.Height : getSize(neighbor).Height);
    }

    /// <summary>
    /// The generator that links a floor to its neighbor. Null if both have corridors: <see cref="CorridorStacker"/> puts
    /// those over each other while the floor shrinks, and <see cref="ConnectionService"/> adds the stairs.
    /// </summary>
    public AdjacentGeneratorService? GetLinker(int floor) =>
        GetGenerator(floor) as AdjacentGeneratorService ?? GetGenerator(GetNeighbor(floor)) as AdjacentGeneratorService;

    /// <summary>
    /// Lays a floor out at a size, with its stairs. Null if a room cannot be reached, the stairs are in the way, or there is no
    /// place for the way into the map.
    /// </summary>
    public FloorLayout? LayOut(FloorDraft draft, int floor, Size size)
    {
        // Always the same sub-seed, so a layout that was tried is the one that is used.
        SeededRandom random = SeededRandom.ForRoom(_seed, GenerationStage.Layout, floor);
        List<StairsSpot> stairs = GetStairs(floor);
        FloorLayout? layout = draft.LayOut(random, GetGenerator(floor).Splitter, size, stairs.FirstOrDefault()?.Corner);

        if (layout is null || stairs.Count == 0)
        {
            return layout is not null && (floor != 0 || FloorChecks.HasPlaceForEntrance(layout, Rules)) ? layout : null;
        }

        FloorOutline outline = draft.GetOutline(size);
        Rectangle space = outline.FloorSpaces[draft.SpaceIndex];
        layout = layout with
        {
            // By floor number, because stairs elsewhere in the house can have the same spot.
            Links = Stairs.Where(pair => pair.Key == floor || pair.Key == floor - 1)
                .ToDictionary(pair => pair.Key, pair => pair.Value.Place(space))
        };
        return stairs.TrueForAll(spot => outline.FindPart(space, spot.Corner) >= 0)
            && FloorChecks.CanHold(layout, Rules, layout.GetLinkEnds(floor), needsEntrance: floor == 0) ? layout : null;
    }

    /// <summary>Lets half of the rooms and passages of a floor grow, or all of them until none can.</summary>
    /// <param name="space">What the floor has to fit in.</param>
    public void GrowRooms(SeededRandom random, FloorDraft draft, int floor, Size space, bool isUntilFull)
    {
        // Where rooms share walls, a room that grows can make others longer too. That must not take them over their
        // ranges, or leave more space that no room may take.
        int excess = GetExcess(draft, floor);
        draft.Grow(random, isUntilFull, () => draft.FitsIn(space) && GetExcess(draft, floor) <= excess);
    }

    /// <summary>Halves the space that the rooms of a floor do not use.</summary>
    public Size HalveSpare(FloorDraft draft, int floor, Size space)
    {
        Size used = draft.GetNeededSize();
        return KeepProportions(floor, used + (space - used) / 2, space);
    }

    /// <summary>Keeps a floor at the proportions of the type where there is space for it.</summary>
    public Size KeepProportions(int floor, Size size, Size largest)
    {
        // They are meant for the map. A smaller floor where rooms share walls would only get empty space.
        if (floor != LargestFloor && GetGenerator(floor).SharesWalls)
        {
            return size;
        }

        while (true)
        {
            Size better = new[] { size + new Size(1, 0), size + new Size(0, 1) }
                .Where(next => next.Width <= largest.Width && next.Height <= largest.Height)
                .Where(next => Rules.GetLengthMiss(next) < Rules.GetLengthMiss(size))
                .FirstOrDefault();

            if (better.IsEmpty)
            {
                return size;
            }

            size = better;
        }
    }

    /// <summary>
    /// How many squares of a floor are over the ranges of its rooms, or in no room, at its smallest size. Always 0 for a
    /// floor with corridors.
    /// </summary>
    /// <param name="more">Something that has to fit too.</param>
    public int GetExcess(FloorDraft draft, int floor, params SpaceNeed[] more) => GetGenerator(floor).SharesWalls
        ? draft.GetExcess(Rules, GetSmallestSize(draft, floor, more))
        : 0;

    /// <summary>
    /// How many squares of an upper floor stick out over the edge of the floor below it, with both at their smallest and in the
    /// same corner. Always 0 for other floors, and where floors have corridors.
    /// </summary>
    public int GetSpaceOutside(FloorDraft draft, int floor)
    {
        if (floor <= LargestFloor || !GetGenerator(floor).SharesWalls)
        {
            return 0;
        }

        (Size upper, Size below) = (draft.GetNeededSize(), Drafts[GetNeighbor(floor)].GetNeededSize());
        return (upper.Width * upper.Height) - (Math.Min(upper.Width, below.Width) * Math.Min(upper.Height, below.Height));
    }

    public Size GetSmallestSize(FloorDraft draft, int floor, params SpaceNeed[] more) =>
        KeepProportions(floor, draft.GetNeededSize(more), StartSize);
}
