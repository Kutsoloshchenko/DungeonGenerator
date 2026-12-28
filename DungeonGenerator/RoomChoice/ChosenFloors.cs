namespace DungeonGenerator;

/// <summary>The floors of a map, and how many rooms go on them. <see cref="FloorChooser"/> makes it.</summary>
internal sealed record ChosenFloors
{
    /// <summary>The floors that are not hidden.</summary>
    public required FloorRange Range { get; init; }

    /// <summary>Floors with nothing but a secret room, just below or above the others. The lowest is first.</summary>
    public required List<int> Hidden { get; init; }

    /// <summary>The number of the largest floor.</summary>
    public required int Largest { get; init; }

    /// <summary>The shape of the largest floor. It is not used if that floor has corridors, and can be None then.</summary>
    public required FloorShape Shape { get; init; }

    /// <summary>Secret rooms and paddings do not count.</summary>
    public required int NumberOfRooms { get; init; }

    /// <summary>One for each secret room, without paddings.</summary>
    public required List<RoomRules> SecretRooms { get; init; }

    public required int NumberOfPaddings { get; init; }
}
