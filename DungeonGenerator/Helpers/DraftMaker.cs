using System.Drawing;

namespace DungeonGenerator;

/// <summary>Finds ways to cut a floor into rooms at their smallest. Each one is tried with its own sub-seed.</summary>
internal sealed class DraftMaker(long seed, TypeRules rules, MapDraft map)
{
    // The spec does not set this number. The first try nearly always works.
    private const int CutTries = 40;

    // Rooms that share walls and are close to their limits can need many more.
    private const int LastCutTries = 1000;

    /// <summary>The seed for the proportions of the floor shape. Every try can have other ones.</summary>
    public long GetOutlineSeed(int index) =>
        (long)SeededRandom.ForRoom(seed, GenerationStage.FloorOutline, index).NextUInt64();

    /// <summary>Cuts a floor with one sub-seed.</summary>
    /// <returns>For each part of the floor shape, the ways to lay out its rooms. Null if a room could not be reached.</returns>
    /// <param name="withStairs">Whether the floor gets its stairs.</param>
    public List<List<FloorPiece>>? Split(
        int floor, List<PlannedRoom> rooms, int index, bool isLargest, bool withStairs = true)
    {
        FloorOutline outline = MakeOutline(index, floor == map.LargestFloor ? map.Shape : FloorShape.Rectangle);
        Rectangle space = outline.FloorSpaces[floor == map.LargestFloor ? GetSpaceIndex(index) : 0];
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.SmallestLayout, floor * CutTries + index);
        return map.GetGenerator(floor).Splitter.Split(
            random, rooms, outline, space, withStairs ? map.GetStairs(floor) : [], isLargest);
    }

    // Only the proportions of the parts matter here, so any large size works.
    private FloorOutline MakeOutline(int index, FloorShape shape) =>
        FloorOutline.Make(new SeededRandom(GetOutlineSeed(index)), shape, new Size(200, 200));

    /// <summary>The space of the largest floor that the others go in. It is the largest one until they are placed.</summary>
    private int GetSpaceIndex(int index)
    {
        FloorOutline outline = MakeOutline(index, map.Shape);
        return map.Drafts.GetValueOrDefault(map.LargestFloor)?.SpaceIndex
            ?? outline.FloorSpaces.IndexOf(outline.GetFloorSpacesBySize()[0]);
    }

    /// <summary>The ways to cut the largest floor that fit in the start size.</summary>
    /// <param name="isLastChance">Whether the map cannot be planned if this does not find a way either.</param>
    public IEnumerable<FloorDraft> CutLargest(List<PlannedRoom> rooms, bool isLastChance)
    {
        // The other floors keep their space if this one is placed again.
        FloorDraft? before = map.Drafts.GetValueOrDefault(map.LargestFloor);

        for (int index = 0; index < GetTries(isLastChance); index++)
        {
            long outlineSeed = GetOutlineSeed(index);
            int spaceIndex = GetSpaceIndex(index);

            if (Split(map.LargestFloor, rooms, index, false) is not { } parts)
            {
                continue;
            }

            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.SmallestLayout, -1 - index);
            List<FloorPiece> chosen = [];

            foreach (List<FloorPiece> options in parts)
            {
                List<FloorPiece> fitting = options.Where(option => MakeDraft([.. chosen, option]).FitsIn(map.StartSize)).ToList();

                if (fitting.Count == 0)
                {
                    break;
                }

                // The first part follows the proportions of the map. The others add as little as possible to it.
                chosen.Add(PickSmallest(random, fitting, option =>
                {
                    FloorDraft draft = MakeDraft([.. chosen, option]);
                    Size needed = draft.GetNeededSize();
                    return (map.GetExcess(draft, map.LargestFloor),
                        chosen.Count == 0 ? rules.GetLengthMiss(needed) : needed.Width * needed.Height);
                }));
            }

            if (chosen.Count == parts.Count)
            {
                FloorDraft made = MakeDraft(chosen);

                if (WorksAt(made, map.LargestFloor, map.StartSize))
                {
                    yield return made;
                }
            }

            // A floor shape can still miss its last parts here.
            FloorDraft MakeDraft(List<FloorPiece> pieces) => new(outlineSeed, map.Shape, rooms, pieces)
            {
                OtherFloors = before?.OtherFloors ?? [], SpaceIndex = spaceIndex
            };
        }
    }

    /// <summary>The ways to cut a floor that is not the largest one.</summary>
    /// <param name="space">The space it has to fit in.</param>
    /// <param name="spaceIndex">Which space inside the largest floor this is.</param>
    /// <param name="isLastChance">Whether the map cannot be planned if this does not find a way either.</param>
    public IEnumerable<FloorDraft> CutOther(
        int floor, List<PlannedRoom> rooms, Size space, int spaceIndex, bool isLastChance = false)
    {
        for (int index = 0; index < GetTries(isLastChance); index++)
        {
            List<FloorPiece> fitting = Split(floor, rooms, index, false)?[0]
                .Where(option => FloorDraft.Fits(option.Size, new Rectangle(Point.Empty, space)))
                .ToList() ?? [];

            if (fitting.Count == 0)
            {
                continue;
            }

            // The one that leaves the least space over and sticks out the least, and then the one that keeps the largest floor as small as possible.
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.SmallestLayout, floor * CutTries + index);
            FloorPiece chosen = PickSmallest(random, fitting, option =>
            {
                SpaceNeed need = SpaceNeed.ForFloor(spaceIndex, option.Size);
                Size needed = map.Largest.GetNeededSize(need);
                FloorDraft draft = MakeDraft(option);
                return (map.GetExcess(draft, floor) + map.GetSpaceOutside(draft, floor)
                    + map.GetExcess(map.Largest, map.LargestFloor, need), needed.Width * needed.Height);
            });
            FloorDraft made = MakeDraft(chosen);

            if (WorksAt(made, floor, space))
            {
                yield return made;
            }

            FloorDraft MakeDraft(FloorPiece piece) => new(GetOutlineSeed(index), FloorShape.Rectangle, rooms, [piece]);
        }
    }

    /// <summary>
    /// Whether a floor works before it shrinks. The rooms cannot reach all corners with stairs then, so with those only the
    /// smallest size counts, which <see cref="SmallestPlacer"/> checks.
    /// </summary>
    private bool WorksAt(FloorDraft draft, int floor, Size size) =>
        map.GetStairs(floor).Count > 0 || map.LayOut(draft, floor, size) is not null;

    private static int GetTries(bool isLastChance) => isLastChance ? LastCutTries : CutTries;

    /// <summary>One of the pieces with the lowest score.</summary>
    private static FloorPiece PickSmallest(SeededRandom random, List<FloorPiece> pieces, Func<FloorPiece, (int, int)> getScore)
    {
        List<(FloorPiece Piece, (int, int) Score)> scores = pieces.Select(piece => (piece, getScore(piece))).ToList();
        (int, int) lowest = scores.Min(pair => pair.Score);
        return random.Pick(scores.Where(pair => pair.Score == lowest).ToList()).Piece;
    }
}
