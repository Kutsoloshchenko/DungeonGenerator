using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// Works out a size that every floor fits in with its rooms at their largest. The floors start with it and then shrink.
/// Planning step 9.
/// </summary>
internal sealed class StartSizeChooser(
    long seed, GenerationSettings settings, TypeRules rules, RoomChooser chooser, MapDraft map, DraftMaker maker)
{
    // The spec does not say how long a map can be without a Max in LengthToWidth.
    private const int LongestWithoutLimit = 3;

    /// <summary>The size is filled in on the settings where the caller did not set it.</summary>
    public void Choose()
    {
        if (settings is { MapHorizontalSize: not null, MapVerticalSize: not null })
        {
            return;
        }

        SeededRandom random = SeededRandom.ForStage(seed, GenerationStage.MapSize);
        int shortest = 100 * Math.Max(1, rules.LengthToWidth.Min ?? 1);
        int percent = random.NextInt(shortest, Math.Max(shortest, 100 * (rules.LengthToWidth.Max ?? LongestWithoutLimit)));
        bool isWide = random.NextInt(0, 1) == 0;

        // Longer than the rooms can need, so there always is a size that they fit in if the caller set none.
        int longest = chooser.Rooms.Sum(GetLongest);
        List<Size> sizes = Enumerable
            .Range(1, 2 * longest * (map.Coverage is null ? 1 : 100 / map.Coverage.Value + 1)).Select(GetSize).ToList();

        // If the caller set one side, the rooms may not fit in it at their largest. Their smallest size decides then.
        Size size = FindSize(sizes, isLargest: true) ?? FindSize(sizes, isLargest: false) ?? GetSize(longest);
        settings.MapHorizontalSize = size.Width;
        settings.MapVerticalSize = size.Height;

        // One side has this length, or the one that the caller did not set.
        Size GetSize(int side)
        {
            int longSide = side * percent / 100;
            return new Size(
                settings.MapHorizontalSize ?? (settings.MapVerticalSize is null && isWide ? longSide : side),
                settings.MapVerticalSize ?? (settings.MapHorizontalSize is null && !isWide ? longSide : side));
        }
    }

    /// <summary>
    /// The first size that all floors fit in and that has the right proportions. If the caller set one side, there may
    /// be none with those, and then the first one that all floors fit in.
    /// </summary>
    /// <param name="isLargest">Whether the rooms have their largest size, instead of their smallest.</param>
    private Size? FindSize(List<Size> sizes, bool isLargest)
    {
        // The same cuts as the first try of placing the floors, so that one fits. Floors that cannot be cut because a
        // room is not reachable are left out here.
        Dictionary<int, List<List<FloorPiece>>> pieces = map.Floors
            .Select(floor => (Floor: floor, Pieces: maker.Split(floor, map.GetRooms(floor), 0, isLargest)))
            .Where(pair => pair.Pieces is not null)
            .ToDictionary(pair => pair.Floor, pair => pair.Pieces!);
        List<FloorDraft> drafts = Combine(pieces.GetValueOrDefault(map.LargestFloor) ?? [])
            .Select(parts => new FloorDraft(maker.GetOutlineSeed(0), map.Shape, [], parts))
            .ToList();
        int roomArea = map.GetRooms(map.LargestFloor).Sum(room =>
        {
            Size largest = RoomPiece.GetLargest(rules.GetRoom(room.Purpose));
            return largest.Width * largest.Height;
        });

        IEnumerable<Size?> fitting = sizes.Where(FitsAll).Cast<Size?>();
        return fitting.FirstOrDefault(size => rules.GetLengthMiss(size!.Value) == 0) ?? fitting.FirstOrDefault();

        bool FitsAll(Size size) => !(roomArea * 100L > (long)size.Width * size.Height * map.Coverage)
            && drafts.Exists(draft => draft.FitsIn(size) && HasSpaceForOthers(draft.GetOutline(size).GetFloorSpacesBySize()[0]));

        bool HasSpaceForOthers(Rectangle space) => pieces.All(floor => floor.Key == map.LargestFloor
            || floor.Value[0].Exists(option => FloorDraft.Fits(option.Size, space)));
    }

    /// <summary>Every way to pick one layout for each part of the largest floor.</summary>
    private static IEnumerable<List<FloorPiece>> Combine(List<List<FloorPiece>> parts) => parts.Aggregate(
        new List<List<FloorPiece>> { new() },
        (chosen, options) => [.. from pieces in chosen from option in options select (List<FloorPiece>)[.. pieces, option]]);

    /// <summary>The most that a room can add to one side of a floor, with a passage next to it.</summary>
    private int GetLongest(PlannedRoom room) => RoomPiece.GetLargest(rules.GetRoom(room.Purpose)).Height
        + Math.Max(rules.HallwayWidth.Max ?? 1, rules.GetCorridorWidth(settings.MaxCorridorWidth).Max);
}
