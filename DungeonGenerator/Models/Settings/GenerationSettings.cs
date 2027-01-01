namespace DungeonGenerator;

/// <summary>
/// Says what to generate. Values that are not set are rolled from the seed or take a fixed default.
/// All sizes are in grid squares (1 pixel = 5x5 ft), without walls: a wall is a line with no width of its own.
/// </summary>
public sealed class GenerationSettings
{
    internal const int DefaultPixelSize = 70;

    public GenerationScope Scope { get; set; } = GenerationScope.None;

    /// <summary>Name of a type file without its extension, such as "Village".</summary>
    public string? Type { get; set; }

    /// <summary>A room purpose defined in the type file. Room scope only.</summary>
    public string? RoomPurpose { get; set; }

    /// <summary>Room scope only.</summary>
    public RoomShape Shape { get; set; } = RoomShape.None;

    /// <summary>Room width, without walls. Room scope only.</summary>
    public int? HorizontalSize { get; set; }

    /// <summary>Room height, without walls. Room scope only.</summary>
    public int? VerticalSize { get; set; }

    /// <summary>Total rooms on all floors. Halls count, hallways do not. Map scope only.</summary>
    public int? NumberOfRooms { get; set; }

    /// <summary>Secret rooms, on top of <see cref="NumberOfRooms"/>. Null means roll, 0 means none. Map scope only.</summary>
    public int? NumberOfSecretRooms { get; set; }

    /// <summary>Sealed decoy spaces that look like secret rooms. Null means roll, 0 means none. Map scope only.</summary>
    public int? NumberOfSecretPaddings { get; set; }

    /// <summary>Secret niches under the floor of rooms and hallways. Null means roll, 0 means none. Map scope only.</summary>
    public int? NumberOfFloorSecrets { get; set; }

    /// <summary>Secret niches in the walls of rooms and hallways. Null means roll, 0 means none. Map scope only.</summary>
    public int? NumberOfWallSecrets { get; set; }

    /// <summary>The largest width of the map, without walls. It can come out smaller. Null means the rooms decide. Map scope only.</summary>
    public int? MapHorizontalSize { get; set; }

    /// <summary>The largest height of the map, without walls. It can come out smaller. Null means the rooms decide. Map scope only.</summary>
    public int? MapVerticalSize { get; set; }

    /// <summary>How rooms are connected on floor 0 and up. Map scope only.</summary>
    public ConnectionType ConnectionType { get; set; } = ConnectionType.None;

    /// <summary>The widest a corridor can be, without walls. Null means the type file decides. Map scope only.</summary>
    public int? MaxCorridorWidth { get; set; }

    /// <summary>Outline of the largest floor. Map scope with adjacent rooms only.</summary>
    public FloorShape FloorShape { get; set; } = FloorShape.None;

    /// <summary>Lowest normal floor: 0, or negative for underground floors. The map can have one extra floor below it.</summary>
    public int? BottomFloor { get; set; }

    /// <summary>Highest normal floor: 0 or positive. The map can have one extra floor above it, such as an attic.</summary>
    public int? TopFloor { get; set; }

    /// <summary>
    /// Floors with nothing but a secret room: the one just below <see cref="BottomFloor"/>, the one just above
    /// <see cref="TopFloor"/>, or both. Null means roll, an empty list means none. Map scope only.
    /// </summary>
    public List<int>? HiddenFloors { get; set; }

    /// <summary>
    /// Whether the map has a hidden floor below the others, with a secret exit in its secret room. The exit marks where
    /// the next location starts. Map scope only.
    /// </summary>
    public bool SecretExit { get; set; }

    /// <summary>The number of the largest floor. Null means the type file decides. Map scope only.</summary>
    public int? LargestFloorLevel { get; set; }

    /// <summary>Display size of one grid square. Passed on to the consumer; does not affect the image.</summary>
    public int PixelSize { get; set; } = DefaultPixelSize;

    /// <summary>Every hidden floor has a secret room, and so does a secret exit.</summary>
    internal int FewestSecretRooms => Math.Max(HiddenFloors?.Count ?? 0, SecretExit ? 1 : 0);

    /// <summary>Whether the floor above the normal ones has to be hidden.</summary>
    internal bool HidesAbove => HiddenFloors?.Exists(floor => floor > 0) ?? false;

    /// <summary>The same for the floor below them.</summary>
    internal bool HidesBelow => SecretExit || (HiddenFloors?.Exists(floor => floor < 0) ?? false);

    /// <summary>Whether a room cannot be on the map, because its extra floor has to be hidden.</summary>
    internal bool LeavesOut(RoomRules room) => room.IsOnExtraFloor && (room.TopFloorOnly ? HidesAbove : HidesBelow);

    internal GenerationSettings Copy() => (GenerationSettings)MemberwiseClone();
}
