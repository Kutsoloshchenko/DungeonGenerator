using System.Drawing;

namespace DungeonGenerator;

/// <summary>Finds ways to cut a floor into rooms at their smallest. Each one is tried with its own sub-seed.</summary>
internal sealed class DraftMaker(long seed, TypeRules rules, MapDraft map)
{
    // The spec does not set this number. The first try nearly always works.
    private const int CutTries = 40;

    /// <summary>The seed for the proportions of the floor shape. Every try can have other ones.</summary>
    public long GetOutlineSeed(int index) =>
        (long)SeededRandom.ForRoom(seed, GenerationStage.FloorOutline, index).NextUInt64();

    /// <summary>Cuts a floor with one sub-seed.</summary>
    /// <returns>For each part of the floor shape, the ways to lay out its rooms. Null if a room could not be reached.</returns>
    public List<List<FloorPiece>>? Split(int floor, List<PlannedRoom> rooms, int index, bool isLargest)
    {
        // Only the proportions of the parts matter here, so any large size works.
        FloorOutline outline = FloorOutline.Make(
            new SeededRandom(GetOutlineSeed(index)), floor == map.LargestFloor ? map.Shape : FloorShape.Rectangle, new Size(200, 200));
        SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.SmallestLayout, floor * CutTries + index);
        return map.GetSplitter(floor).Split(random, rooms, outline, map.Stack.CountStairs(floor), isLargest);
    }

    /// <summary>The ways to cut the largest floor that fit in the start size.</summary>
    public IEnumerable<FloorDraft> CutLargest(List<PlannedRoom> rooms)
    {
        // The other floors keep their space if this one is placed again.
        FloorDraft? before = map.Drafts.GetValueOrDefault(map.LargestFloor);

        for (int index = 0; index < CutTries; index++)
        {
            long outlineSeed = GetOutlineSeed(index);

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
                StretchSecretRooms(made, map.LargestFloor, map.StartSize);
                yield return made;
            }

            // A floor shape can still miss its last parts here.
            FloorDraft MakeDraft(List<FloorPiece> pieces) => new(outlineSeed, map.Shape, rooms, pieces)
            {
                OtherFloors = before?.OtherFloors ?? [], SpaceIndex = before?.SpaceIndex ?? 0
            };
        }
    }

    /// <summary>The ways to cut a floor that is not the largest one.</summary>
    /// <param name="space">The space it has to fit in.</param>
    /// <param name="spaceIndex">Which space inside the largest floor this is.</param>
    public IEnumerable<FloorDraft> CutOther(int floor, List<PlannedRoom> rooms, Size space, int spaceIndex)
    {
        for (int index = 0; index < CutTries; index++)
        {
            List<FloorPiece> fitting = Split(floor, rooms, index, false)?[0]
                .Where(option => FloorDraft.Fits(option.Size, new Rectangle(Point.Empty, space)))
                .ToList() ?? [];

            if (fitting.Count == 0)
            {
                continue;
            }

            // The one that stretches the rooms least, and then the one that keeps the largest floor as small as possible.
            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.SmallestLayout, floor * CutTries + index);
            FloorPiece chosen = PickSmallest(random, fitting, option =>
            {
                SpaceNeed need = SpaceNeed.ForFloor(spaceIndex, option.Size);
                Size needed = map.Largest.GetNeededSize(need);
                return (map.GetExcess(MakeDraft(option), floor) + map.GetExcess(map.Largest, map.LargestFloor, need),
                    needed.Width * needed.Height);
            });
            FloorDraft draft = MakeDraft(chosen);
            StretchSecretRooms(draft, floor, space);

            if (map.LayOut(draft, floor, new Rectangle(Point.Empty, space)) is not null)
            {
                yield return draft;
            }

            FloorDraft MakeDraft(FloorPiece piece) => new(GetOutlineSeed(index), FloorShape.Rectangle, rooms, [piece]);
        }
    }

    /// <summary>
    /// Gives secret rooms and paddings more space if their neighbors make them too large, but not large enough to
    /// become two. <see cref="ExtraPaddings"/> divides them.
    /// </summary>
    public void StretchSecretRooms(FloorDraft draft, int floor, Size largest)
    {
        if (!map.GetSplitter(floor).SharesWalls)
        {
            return;
        }

        List<Size> before = draft.GetSizes();

        while (GetSecretRooms() is var secrets
            && secrets.Exists(place => !RoomPiece.CanDivide(rules.GetRoom(place.Piece.Room.Purpose), place.Size)))
        {
            foreach ((RoomPiece piece, Size size) in secrets)
            {
                piece.Restore(RoomPiece.GetNextToDivide(rules.GetRoom(piece.Room.Purpose), size));
            }

            if (!draft.FitsIn(largest))
            {
                draft.Restore(before);
                return;
            }
        }

        List<(RoomPiece Piece, Size Size)> GetSecretRooms() =>
            draft.PlaceRooms(map.GetSmallestSize(draft, floor)).Where(place => place.Piece.Room.IsSecret).ToList();
    }

    /// <summary>One of the pieces with the lowest score.</summary>
    private static FloorPiece PickSmallest(SeededRandom random, List<FloorPiece> pieces, Func<FloorPiece, (int, int)> getScore)
    {
        List<(FloorPiece Piece, (int, int) Score)> scores = pieces.Select(piece => (piece, getScore(piece))).ToList();
        (int, int) lowest = scores.Min(pair => pair.Score);
        return random.Pick(scores.Where(pair => pair.Score == lowest).ToList()).Piece;
    }
}
