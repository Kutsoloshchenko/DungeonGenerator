namespace DungeonGenerator;

/// <summary>The rules for one room purpose, such as a bedroom, or for the hallways.</summary>
public sealed class RoomRules
{
    /// <summary>The name used by <see cref="GenerationSettings.RoomPurpose"/>.</summary>
    public string Purpose { get; set; } = "";

    /// <summary>How many a full map has.</summary>
    public IntRange Count { get; set; } = new();

    /// <summary>
    /// Makes this a scaling room: one for every this many rooms on the map, rounded, within <see cref="Count"/>.
    /// Null means the number does not scale.
    /// </summary>
    public int? ScalesEvery { get; set; }

    /// <summary>Limit per floor. Null means no limit.</summary>
    public int? MaxPerFloor { get; set; }

    /// <summary>Floor numbers this room can be on.</summary>
    public IntRange OnFloors { get; set; } = new();

    /// <summary>
    /// Whether this room is always at the very top. All such rooms share one extra floor, right above <see cref="TypeRules.TopFloor"/>.
    /// Not used by secret rooms.
    /// </summary>
    public bool TopFloorOnly { get; set; }

    /// <summary>The same for the very bottom, right below <see cref="TypeRules.BottomFloor"/>.</summary>
    public bool BottomFloorOnly { get; set; }

    /// <summary>How often this purpose is picked once every minimum count is met. Not used by scaling rooms.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>
    /// Whether this is a hall: a large room with no special use. It counts as a room and is picked like any other,
    /// and an optional room can be turned into one when a floor needs a way through.
    /// </summary>
    public bool IsHall { get; set; }

    /// <summary>
    /// Whether this is a secret room. It is only picked for <see cref="TypeRules.NumberOfSecretRooms"/>,
    /// never as a normal room. Its size range is also used for padding.
    /// </summary>
    public bool IsSecret { get; set; }

    /// <summary>Whether a route to another room can lead through this one. False makes it a dead end.</summary>
    public bool PassThrough { get; set; }

    /// <summary>Whether the way into the map is placed in this room.</summary>
    public bool HasEntrance { get; set; }

    /// <summary>Whether one of the ExtraEntrances of the type can be here, such as a back door.</summary>
    public bool CanHaveExtraEntrance { get; set; }

    /// <summary>
    /// Whether stairs can stand in this room on an adjacent floor. It only counts together with <see cref="PassThrough"/>,
    /// so a dead end never has stairs. Ladders do not need it.
    /// </summary>
    public bool AllowStairs { get; set; }

    /// <summary>
    /// Whether a ladder suits this room better than stairs. A floor with only such rooms gets a ladder to the floor next to it, on
    /// the side of the largest one.
    /// </summary>
    public bool PrefersLadder { get; set; }

    /// <summary>Whether this room is on an extra floor, and never on one of the normal floors.</summary>
    internal bool IsOnExtraFloor => !IsSecret && (TopFloorOnly || BottomFloorOnly);

    /// <summary>Whether stairs can be in it, and not just a ladder.</summary>
    internal bool CanHoldStairs => PassThrough && AllowStairs;

    /// <summary>Length of the shorter side, without walls.</summary>
    public IntRange ShortSide { get; set; } = new();

    /// <summary>Length of the longer side, without walls.</summary>
    public IntRange LongSide { get; set; } = new();

    /// <summary>Allowed shapes. Round and Cave are not used on adjacent floors. Empty means a rectangle.</summary>
    public List<RoomShape> Shapes { get; set; } = [];

    /// <summary>How wide each arm is at least if this room is an LShape, without walls.</summary>
    public int MinArmWidth { get; set; } = 2;

    /// <summary>
    /// Door IDs this room allows. Empty means the same as <see cref="TypeRules.Doors"/>. The door of a dead end is
    /// always from its own list. Between two open rooms, it is from what both lists have in common.
    /// </summary>
    public List<string> Doors { get; set; } = [];

    /// <summary>How many wall squares can be windows, all together. 0 means none, and null means no limit.</summary>
    public int? MaxWindows { get; set; }

    /// <summary>How often each window size is rolled. Empty means that 1 to 4 are equally likely.</summary>
    public List<WindowSize> WindowSizes { get; set; } = [];

    /// <summary>The furniture of the room. What is required is placed in this order.</summary>
    public List<ObjectEntry> Objects { get; set; } = [];

    /// <summary>How much of the room is covered by objects, in percent of all its squares.</summary>
    public IntRange Fullness { get; set; } = new();

    /// <summary>Groups of rug counts. Empty means none.</summary>
    public List<RoomCountGroup> NumberOfRugs { get; set; } = [];

    /// <summary>The kinds of rugs. Empty means none.</summary>
    public List<RugEntry> Rugs { get; set; } = [];

    /// <summary>The kinds of lights. Children and Size are not used, and only the Max of Count.</summary>
    public List<ObjectEntry> Lights { get; set; } = [];

    /// <summary>How many lights the room has, in percent of all its squares. Empty means none.</summary>
    public IntRange LightCoverage { get; set; } = new();

    /// <summary>The kinds of clutter, on tables and on the floor. Children, Count and Size are not used.</summary>
    public List<ObjectEntry> Clutter { get; set; } = [];

    /// <summary>
    /// How much clutter the room has, in percent of the table squares and of the floor squares that it can use. Empty means none.
    /// </summary>
    public IntRange ClutterFullness { get; set; } = new();

    /// <summary>The number of rooms on the map divided by ScalesEvery, with halves rounded up, within Count.</summary>
    internal int GetScaledCount(int numberOfRooms)
    {
        int every = ScalesEvery!.Value;
        int rounded = (2 * numberOfRooms + every) / (2 * every);
        return Math.Clamp(rounded, Count.Min ?? 0, Count.Max ?? int.MaxValue);
    }

    internal RoomRules Copy() => (RoomRules)MemberwiseClone();

    /// <summary>The extra floor of this room, if the map has these normal floors.</summary>
    internal int GetExtraFloor(FloorRange range) => TopFloorOnly ? range.Top + 1 : range.Bottom - 1;

    /// <summary>The floor closest to 0 that this room can be on.</summary>
    internal int GetClosestFloor() => Math.Clamp(0, OnFloors.Min ?? int.MinValue, OnFloors.Max ?? int.MaxValue);
}
