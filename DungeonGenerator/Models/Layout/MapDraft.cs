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
        Floors = rooms.All.Select(room => room.Floor).Distinct()
            .OrderBy(floor => Math.Abs(floor - LargestFloor)).ThenBy(floor => floor)
            .ToList();
        Floors.Skip(1).ToList().ForEach(RollLink);
    }

    public TypeRules Rules { get; }

    public MapRooms Rooms { get; }

    public int LargestFloor { get; }

    /// <summary>The shape of the largest floor. All others are rectangles.</summary>
    public FloorShape Shape { get; }

    /// <summary>The largest floor stops shrinking once its rooms cover this much of it, in percent. Null if it does not.</summary>
    public int? Coverage { get; }

    /// <summary>The number of every floor, hidden ones included. The largest one is first, then the ones closest to it.</summary>
    public List<int> Floors { get; }

    /// <summary>
    /// The stairs that get a space of their own, by the number of the lower floor. It lies or stands the same way on both.
    /// Any other pair of floors gets a ladder, or has corridors.
    /// </summary>
    public Dictionary<int, (FloorLinkEntry Kind, Size Space)> StairSpaces { get; } = [];

    /// <summary>The floors that are placed at their smallest, by floor number.</summary>
    public Dictionary<int, FloorDraft> Drafts { get; } = [];

    public FloorDraft Largest => Drafts[LargestFloor];

    /// <summary>The size the floors start with, before they shrink. <see cref="StartSizeChooser"/> sets it.</summary>
    public Size StartSize { get; set; }

    public FloorGeneratorService GetGenerator(int floor) => _generators.Get(floor);

    /// <summary>The floor next to it, on the side of the largest one.</summary>
    public int GetNeighbor(int floor) => floor + Math.Sign(LargestFloor - floor);

    public bool IsHidden(int floor) => MapRooms.IsHidden(Rooms.GetRooms(floor));

    /// <summary>The spaces for stairs that a floor needs. A floor with corridors has none.</summary>
    public List<StairsPiece> GetStairSpaces(int floor) => GetGenerator(floor).SharesWalls
        ? StairSpaces.Where(stairs => stairs.Key == floor || stairs.Key == floor - 1).OrderBy(stairs => stairs.Key)
            .Select(stairs => new StairsPiece(stairs.Key, stairs.Value.Space)).ToList()
        : [];

    /// <summary>
    /// The generator that links a floor to its neighbor. Null if both have corridors: <see cref="CorridorStacker"/> puts
    /// those over each other while the floor shrinks, and <see cref="ConnectionService"/> adds the stairs.
    /// </summary>
    public AdjacentGeneratorService? GetLinker(int floor) =>
        GetGenerator(floor) as AdjacentGeneratorService ?? GetGenerator(GetNeighbor(floor)) as AdjacentGeneratorService;

    /// <summary>
    /// Lays a floor out at a size. Null if a room cannot be reached, or there is no place for the way into the map.
    /// </summary>
    public FloorLayout? LayOut(FloorDraft draft, int floor, Size size)
    {
        // Always the same sub-seed, so a layout that was tried is the one that is used.
        SeededRandom random = SeededRandom.ForRoom(_seed, GenerationStage.Layout, floor);
        FloorLayout? layout = draft.LayOut(random, GetGenerator(floor).Splitter, size);
        return layout is not null && (floor != 0 || FloorChecks.HasPlaceForEntrance(layout, Rules)) ? layout : null;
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

    public Size GetSmallestSize(FloorDraft draft, int floor, params SpaceNeed[] more) =>
        KeepProportions(floor, draft.GetNeededSize(more), StartSize);

    /// <summary>Rolls whether stairs or a ladder link a floor to its neighbor. A hidden floor always has a ladder.</summary>
    private void RollLink(int floor)
    {
        int lower = Math.Min(floor, GetNeighbor(floor));
        List<FloorLinkEntry> kinds = Rules.GetFloorLinks(lower, LargestFloor);

        if (kinds.Count == 0 || GetLinker(floor) is null || IsHidden(floor) || IsHidden(GetNeighbor(floor)))
        {
            return;
        }

        SeededRandom random = SeededRandom.ForRoom(_seed, GenerationStage.FloorLinks, lower);
        FloorLinkEntry kind = random.PickWeighted(kinds, kind => kind.Weight);

        if (kind.Item == FloorLink.Stairs)
        {
            Size space = kind.GetSpace();
            StairSpaces[lower] = (kind, random.NextInt(0, 1) == 0 ? space : new Size(space.Height, space.Width));
        }
    }
}
