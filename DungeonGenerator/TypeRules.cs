using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// The rules for one type of place, loaded from a file such as Rules/Types/Village.json.
/// Item names are IDs from Objects.json.
/// </summary>
public sealed class TypeRules
{
    /// <summary>The algorithm that builds this type.</summary>
    public GeneratorKind Generator { get; set; } = GeneratorKind.None;

    /// <summary>What this type can be used to generate.</summary>
    public List<GenerationScope> Scopes { get; set; } = [];

    /// <summary>Groups of room counts for a full map. A group is picked by weight, then a count inside it.</summary>
    public List<RoomCountGroup> NumberOfRooms { get; set; } = [];

    /// <summary>Groups of secret room counts, on top of the normal rooms. Empty means none.</summary>
    public List<RoomCountGroup> NumberOfSecretRooms { get; set; } = [];

    /// <summary>
    /// Groups of padding counts. Padding is a sealed decoy space the size of a secret room.
    /// Not used on corridor floors. Empty means none.
    /// </summary>
    public List<RoomCountGroup> NumberOfSecretPaddings { get; set; } = [];

    /// <summary>
    /// How wide corridors are, walls not included. A missing Min means 1, and a missing Max means the same as Min.
    /// </summary>
    public IntRange CorridorWidth { get; set; } = new();

    /// <summary>How wide hallways are, walls not included. Empty means no hallways.</summary>
    public IntRange HallwayWidth { get; set; } = new();

    /// <summary>
    /// How a floor that needs a way through gets one. True adds a hallway, which is not a room.
    /// False turns an optional room into a hall.
    /// </summary>
    public bool PreferHallways { get; set; }

    /// <summary>
    /// An adjacent floor with at least this many rooms gets a hallway or hall. Null means room count alone never adds one.
    /// A floor that dead ends would block gets one either way.
    /// </summary>
    public int? MinRoomsForHallway { get; set; }

    public IntRange BottomFloor { get; set; } = new();

    public IntRange TopFloor { get; set; } = new();

    /// <summary>
    /// The number of the largest floor. It sets the size of the map, and the other floors stay inside it.
    /// If the map does not have this floor, the closest one is used.
    /// </summary>
    public int LargestFloorLevel { get; set; }

    /// <summary>
    /// How many times longer than wide a rolled map is, whichever side is longer. A missing end means no limit.
    /// Sizes from the settings are not limited by this.
    /// </summary>
    public IntRange LengthToWidth { get; set; } = new();

    /// <summary>
    /// How much of a rolled map its rooms cover, in percent, if the largest floor uses corridors. Low means far apart.
    /// Empty means as close together as the rooms and corridors allow.
    /// </summary>
    public IntRange RoomCoverage { get; set; } = new();

    /// <summary>Floor shapes that can be rolled for adjacent rooms. Empty means any.</summary>
    public List<FloorShape> FloorShapes { get; set; } = [];

    /// <summary>Connection types that can be rolled. Empty means any. The settings can ask for one not listed.</summary>
    public List<ConnectionType> ConnectionTypes { get; set; } = [];

    /// <summary>Connection types for underground floors. Empty means the same as the other floors.</summary>
    public List<ConnectionType> UndergroundConnectionTypes { get; set; } = [];

    /// <summary>What can link two floors.</summary>
    public List<FloorLink> FloorLinks { get; set; } = [];

    /// <summary>
    /// Door IDs that can be used, such as "door" or "gate". For rooms without their own list, and the way into the map.
    /// </summary>
    public List<string> Doors { get; set; } = [];

    /// <summary>Door IDs that hallways allow. Empty means the same as <see cref="Doors"/>.</summary>
    public List<string> HallwayDoors { get; set; } = [];

    /// <summary>Window IDs that can be used in outside walls. Empty means no windows.</summary>
    public List<string> Windows { get; set; } = [];

    public List<RoomRules> Rooms { get; set; } = [];

    /// <summary>How many normal rooms every map of this type has.</summary>
    internal int GetRequiredRooms() =>
        Rooms.Where(room => !room.IsSecret).Sum(room => room.Count.Min ?? 0);

    /// <summary>The range for corridors, with the maximum from the settings if there is one.</summary>
    internal (int Min, int Max) GetCorridorWidth(int? maxFromSettings)
    {
        int min = CorridorWidth.Min ?? 1;
        int max = maxFromSettings ?? CorridorWidth.Max ?? min;
        return (Math.Min(min, max), max);
    }

    /// <summary>How many squares a map is too long or too short for LengthToWidth. 0 means it fits.</summary>
    // The spec only keeps the proportions where possible. If the rooms do not allow them, the closest ones are used.
    internal int GetLengthMiss(Size size)
    {
        int shortSide = Math.Min(size.Width, size.Height);
        int longSide = Math.Max(size.Width, size.Height);
        int tooShort = (LengthToWidth.Min * shortSide - longSide) ?? 0;
        int tooLong = (longSide - LengthToWidth.Max * shortSide) ?? 0;
        return Math.Max(0, Math.Max(tooShort, tooLong));
    }

    /// <summary>
    /// Whether a route can lead through a room. The only normal room on a floor is open too, because the secret ones
    /// are reached from it. If there is a hallway or landing, they are reached from there.
    /// </summary>
    /// <param name="onFloor">All rooms on its floor.</param>
    /// <param name="hasHallway">Whether the floor has a hallway or landing.</param>
    internal bool IsOpen(PlannedRoom room, IEnumerable<PlannedRoom> onFloor, bool hasHallway) => !room.IsSecret
        && (GetRoom(room.Purpose).PassThrough || (!hasHallway && onFloor.All(other => other == room || other.IsSecret)));

    internal RoomRules GetRoom(string purpose) => Rooms.First(room => room.Purpose == purpose);

    /// <summary>
    /// Makes sure that every room has at least 4 free squares inside its walls. A smaller range is a mistake in the type
    /// file, so it is raised to 3x6 if it allows that, and to 4x4 if not.
    /// </summary>
    /// <returns>A warning for each room that was raised.</returns>
    internal List<string> EnlargeSmallRooms()
    {
        List<string> warnings = [];

        foreach (RoomRules rule in Rooms)
        {
            Size smallest = RoomPiece.GetSmallest(rule);
            Size largest = RoomPiece.GetLargest(rule);

            if (smallest.Width > 2 && (smallest.Width - 2) * (smallest.Height - 2) >= 4)
            {
                continue;
            }

            Size needed = largest is { Width: >= 3, Height: >= 6 } ? new Size(3, 6) : new Size(4, 4);
            smallest = new Size(Math.Max(smallest.Width, needed.Width), Math.Max(smallest.Height, needed.Height));
            rule.ShortSide = new IntRange { Min = smallest.Width, Max = Math.Max(largest.Width, smallest.Width) };
            rule.LongSide = new IntRange { Min = smallest.Height, Max = Math.Max(largest.Height, smallest.Height) };
            warnings.Add($"{rule.Purpose} can be too small in the type file. It is at least {smallest.Width} x {smallest.Height} instead.");
        }

        return warnings;
    }
}

/// <summary>A range of room counts and how often it is picked.</summary>
public sealed class RoomCountGroup
{
    /// <summary>How often this group is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    public int Min { get; set; }

    public int Max { get; set; }
}

/// <summary>The rules for one room purpose, such as a bedroom.</summary>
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

    /// <summary>Whether this room can only be on the top floor of the map.</summary>
    public bool TopFloorOnly { get; set; }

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

    /// <summary>
    /// Whether stairs can stand in this room on an adjacent floor. It only counts together with <see cref="PassThrough"/>,
    /// so a dead end never has stairs. Ladders do not need it.
    /// </summary>
    public bool AllowStairs { get; set; }

    /// <summary>Length of the shorter side, walls included.</summary>
    public IntRange ShortSide { get; set; } = new();

    /// <summary>Length of the longer side, walls included.</summary>
    public IntRange LongSide { get; set; } = new();

    /// <summary>Allowed shapes. Round and Cave are not used on adjacent floors. Empty means a rectangle.</summary>
    public List<RoomShape> Shapes { get; set; } = [];

    /// <summary>How wide each arm is at least if this room is an LShape, walls not included.</summary>
    public int MinArmWidth { get; set; } = 1;

    /// <summary>
    /// Door IDs this room allows. Empty means the same as <see cref="TypeRules.Doors"/>. The door of a dead end is
    /// always from its own list. Between two open rooms, it is from what both lists have in common.
    /// </summary>
    public List<string> Doors { get; set; } = [];

    public List<RequiredObject> Required { get; set; } = [];

    public List<OptionalObject> Optional { get; set; } = [];

    /// <summary>How many optional objects to try to place. Sets how full the room is.</summary>
    public IntRange OptionalCount { get; set; } = new();

    public LightRules Lights { get; set; } = new();

    /// <summary>The number of rooms on the map divided by ScalesEvery, with halves rounded up, within Count.</summary>
    internal int GetScaledCount(int numberOfRooms)
    {
        int every = ScalesEvery!.Value;
        int rounded = (2 * numberOfRooms + every) / (2 * every);
        return Math.Clamp(rounded, Count.Min ?? 0, Count.Max ?? int.MaxValue);
    }

    /// <summary>The floor closest to 0 that this room can be on.</summary>
    internal int GetClosestFloor() => Math.Clamp(0, OnFloors.Min ?? int.MinValue, OnFloors.Max ?? int.MaxValue);
}

/// <summary>An object the room must have.</summary>
public sealed class RequiredObject
{
    /// <summary>Object IDs to choose from.</summary>
    public List<string> AnyOf { get; set; } = [];

    public IntRange Count { get; set; } = new() { Min = 1, Max = 1 };

    /// <summary>Pixels in one object. Only used by continuous items.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };
}

/// <summary>An object the room may have.</summary>
public sealed class OptionalObject
{
    public string Id { get; set; } = "";

    /// <summary>How often this object is picked compared to the others.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>Pixels in one object. Only used by continuous items.</summary>
    public IntRange Size { get; set; } = new() { Min = 1, Max = 1 };
}

/// <summary>The lights in a room. A hearth counts as one.</summary>
public sealed class LightRules
{
    /// <summary>Light IDs to choose from.</summary>
    public List<string> AnyOf { get; set; } = [];

    public int Min { get; set; }

    public int Max { get; set; }
}

/// <summary>An inclusive range. A missing end has no limit.</summary>
public sealed class IntRange
{
    public int? Min { get; set; }

    public int? Max { get; set; }
}
