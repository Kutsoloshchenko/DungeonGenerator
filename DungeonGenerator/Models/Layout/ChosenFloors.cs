namespace DungeonGenerator;

/// <summary>The floors of a map, and how many rooms go on them. <see cref="FloorChooser"/> makes it.</summary>
internal sealed record ChosenFloors
{
    /// <summary>
    /// The normal floors. There can be one extra floor right above and one right below them, for rooms that are always at the
    /// very top or bottom, and for secret rooms.
    /// </summary>
    public required FloorRange Range { get; init; }

    /// <summary>The extra floors that get a secret room. The lowest is first.</summary>
    public required List<int> WithSecret { get; init; }

    /// <summary>The extra floors with nothing but a secret room.</summary>
    public List<int> Hidden => WithSecret.Where(floor => !HasRooms(floor, Range, NormalRooms)).ToList();

    /// <summary>The number of the largest floor.</summary>
    public required int Largest { get; init; }

    /// <summary>The shape of the largest floor. It is not used if that floor has corridors, and can be None then.</summary>
    public required FloorShape Shape { get; init; }

    /// <summary>One for each room, without secret rooms and paddings.</summary>
    public required List<RoomRules> NormalRooms { get; init; }

    /// <summary>One for each secret room, without paddings.</summary>
    public required List<RoomRules> SecretRooms { get; init; }

    public required int NumberOfPaddings { get; init; }

    /// <summary>Whether an extra floor has normal rooms.</summary>
    public static bool HasRooms(int floor, FloorRange range, List<RoomRules> normal) =>
        normal.Exists(rule => rule.IsOnExtraFloor && rule.GetExtraFloor(range) == floor);
}
