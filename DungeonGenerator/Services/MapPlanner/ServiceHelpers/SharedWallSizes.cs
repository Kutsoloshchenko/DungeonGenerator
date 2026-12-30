namespace DungeonGenerator;

/// <summary>
/// The sizes that the layout works with. Its rooms share their walls and lose 1 in each direction when
/// <see cref="WallSplitter"/> splits those, so everything has to be 1 larger until then.
/// </summary>
internal static class SharedWallSizes
{
    /// <returns>A copy. The settings of the caller are not changed.</returns>
    public static GenerationSettings Enlarge(GenerationSettings settings)
    {
        GenerationSettings larger = settings.Copy();
        larger.MapHorizontalSize++;
        larger.MapVerticalSize++;
        larger.MaxCorridorWidth++;
        return larger;
    }

    /// <returns>A copy. The rules of the type are not changed.</returns>
    public static TypeRules Enlarge(TypeRules rules)
    {
        TypeRules larger = rules.Copy();
        larger.CorridorWidth = Add(new IntRange { Min = rules.CorridorWidth.Min ?? 1, Max = rules.CorridorWidth.Max }, 1);

        // In the layout, walls take up squares, and these two only count the squares between them. A finished hallway of 3
        // is 4 squares across in the layout. Two of those are walls, so 2 are left, which is 1 smaller.
        larger.HallwayWidth = Add(rules.HallwayWidth, -1);
        larger.Rooms = rules.Rooms.Select(room =>
        {
            RoomRules copy = room.Copy();
            copy.ShortSide = Add(room.ShortSide, 1);
            copy.LongSide = Add(room.LongSide, 1);
            copy.MinArmWidth = Math.Max(1, room.MinArmWidth - 1);
            return copy;
        }).ToList();

        return larger;
    }

    // Nothing can be narrower than one square.
    private static IntRange Add(IntRange range, int more) => new()
    {
        Min = range.Min is { } min ? Math.Max(1, min + more) : null,
        Max = range.Max is { } max ? Math.Max(1, max + more) : null
    };
}
