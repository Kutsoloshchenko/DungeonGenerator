using System.Drawing;

namespace DungeonGenerator;

/// <summary>
/// The rules for one type of place, loaded from a file such as Rules/Types/Village.json.
/// Item names are IDs from Objects.json.
/// </summary>
public sealed class TypeRules
{
    /// <summary>The shortest side that a room can have.</summary>
    private const int SmallestSide = 3;

    /// <summary>The algorithm that builds this type.</summary>
    public GeneratorKind Generator { get; set; } = GeneratorKind.None;

    /// <summary>What this type can be used to generate.</summary>
    public List<GenerationScope> Scopes { get; set; } = [];

    /// <summary>Groups of room counts for a full map. A group is picked by weight, then a count inside it.</summary>
    public List<RoomCountGroup> NumberOfRooms { get; set; } = [];

    /// <summary>Groups of secret room counts, on top of the normal rooms. Empty means those of <see cref="StandardObjects"/>.</summary>
    public List<RoomCountGroup> NumberOfSecretRooms { get; set; } = [];

    /// <summary>
    /// Groups of padding counts. Padding is a sealed decoy space the size of a secret room.
    /// Not used on corridor floors. Empty means those of <see cref="StandardObjects"/>.
    /// </summary>
    public List<RoomCountGroup> NumberOfSecretPaddings { get; set; } = [];

    /// <summary>Groups of counts for secret niches under the floor, for the whole map. Empty means none.</summary>
    public List<RoomCountGroup> NumberOfFloorSecrets { get; set; } = [];

    /// <summary>Groups of counts for secret niches in the walls, for the whole map. Empty means none.</summary>
    public List<RoomCountGroup> NumberOfWallSecrets { get; set; } = [];

    /// <summary>
    /// How wide corridors are, without walls. A missing Min means 1, and a missing Max means the same as Min.
    /// </summary>
    public IntRange CorridorWidth { get; set; } = new();

    /// <summary>How wide hallways are, without walls. At least 2. Empty means no hallways.</summary>
    public IntRange HallwayWidth { get; set; } = new();

    /// <summary>
    /// How a floor that needs a way through gets one. True adds a hallway, which is not a room.
    /// False turns an optional room into a hall.
    /// </summary>
    public bool PreferHallways { get; set; }

    /// <summary>
    /// An adjacent floor with at least this many rooms gets a hallway or hall. Null means room count alone never adds one.
    /// A floor that dead ends would block gets one either way. With PreferHallways, it is a hallway even if there is a hall.
    /// </summary>
    public int? MinRoomsForHallway { get; set; }

    /// <summary>The lowest normal floor. Rooms with BottomFloorOnly and hidden floors are below it.</summary>
    public IntRange BottomFloor { get; set; } = new();

    /// <summary>The highest normal floor. Rooms with TopFloorOnly and hidden floors are above it.</summary>
    public IntRange TopFloor { get; set; } = new();

    /// <summary>
    /// How much space the rooms of an upper floor should need, in percent of those on the floor below it. It is rolled for each
    /// one. Upper floors are above ground and above the largest floor. A missing end is the same as the other one.
    /// Empty means 60 to 90.
    /// </summary>
    public IntRange UpperFloorSize { get; set; } = new();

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

    /// <summary>The kinds of stairs and ladders between two floors. A ladder is also used where stairs do not fit.</summary>
    public List<FloorLinkEntry> FloorLinks { get; set; } = [];

    /// <summary>The same for the way up from the largest floor. Empty means those of <see cref="FloorLinks"/>.</summary>
    public List<FloorLinkEntry> LargestFloorLinks { get; set; } = [];

    /// <summary>
    /// Whether stairs on adjacent floors stand in a small closed room of their own, in a corner of the house. Without it, they
    /// stand in an open room or a hallway.
    /// </summary>
    public bool StairRooms { get; set; }

    /// <summary>
    /// Door IDs that can be used, such as "door" or "gate". For rooms without their own list, and the way into the map.
    /// </summary>
    public List<string> Doors { get; set; } = [];

    /// <summary>
    /// How many more ways into the map there are, such as a back door, on top of the one that every map has. A missing Min
    /// means 0, and a missing Max means the same as Min. Empty means none. They are only in rooms with CanHaveExtraEntrance.
    /// </summary>
    public IntRange ExtraEntrances { get; set; } = new();

    /// <summary>Window IDs that can be used in outside walls. Empty means no windows.</summary>
    public List<string> Windows { get; set; } = [];

    /// <summary>
    /// The rules for every hallway. Only Doors, CanHaveExtraEntrance, MaxWindows, WindowSizes, Objects, Fullness, NumberOfRugs,
    /// Rugs, Lights, LightCoverage, Clutter and ClutterFullness are used. The other fields are ignored.
    /// </summary>
    public RoomRules Hallway { get; set; } = new();

    public List<RoomRules> Rooms { get; set; } = [];

    /// <summary>How many normal rooms every map of this type has.</summary>
    internal int GetRequiredRooms() =>
        Rooms.Where(room => !room.IsSecret).Sum(room => room.Count.Min ?? 0);

    /// <summary>The kinds of stairs and ladders that can link a floor to the one above it.</summary>
    internal List<FloorLinkEntry> GetFloorLinks(int lower, int largestFloor) =>
        lower == largestFloor && LargestFloorLinks.Count > 0 ? LargestFloorLinks : FloorLinks;

    /// <summary>The range for corridors, with the maximum from the settings if there is one.</summary>
    internal (int Min, int Max) GetCorridorWidth(int? maxFromSettings)
    {
        int min = CorridorWidth.Min ?? 1;
        int max = maxFromSettings ?? CorridorWidth.Max ?? min;
        return (Math.Min(min, max), max);
    }

    /// <summary>How many squares a map is too long or too short for LengthToWidth. 0 means it fits.</summary>
    /// <param name="size">With shared walls.</param>
    // The spec only keeps the proportions where possible. If the rooms do not allow them, the closest ones are used.
    internal int GetLengthMiss(Size size)
    {
        // The finished map is 1 smaller in each direction, because the walls are split after the layout.
        int shortSide = Math.Min(size.Width, size.Height) - 1;
        int longSide = Math.Max(size.Width, size.Height) - 1;
        int tooShort = (LengthToWidth.Min * shortSide - longSide) ?? 0;
        int tooLong = (longSide - LengthToWidth.Max * shortSide) ?? 0;
        return Math.Max(0, Math.Max(tooShort, tooLong));
    }

    /// <summary>
    /// Whether a route can lead through a room. The only normal room on a floor without a hallway is open too, because
    /// everything else there is reached from it.
    /// </summary>
    /// <param name="onFloor">All rooms on its floor.</param>
    /// <param name="hasHallway">Whether its floor has a hallway. Stairwells, stair rooms and landings do not count.</param>
    internal bool IsOpen(PlannedRoom room, IEnumerable<PlannedRoom> onFloor, bool hasHallway) => !room.IsSecret
        && (GetRoom(room.Purpose).PassThrough || (!hasHallway && onFloor.All(other => other == room || other.IsSecret)));

    internal TypeRules Copy() => (TypeRules)MemberwiseClone();

    internal RoomRules GetRoom(string purpose) => Rooms.First(room => room.Purpose == purpose);

    /// <summary>The rules for a room or hallway.</summary>
    internal RoomRules GetRules(PlannedSpace space) => space is PlannedRoom room ? GetRoom(room.Purpose) : Hallway;

    /// <summary>
    /// Makes sure that every room is at least 3x3. A range that allows less is a mistake in the type file, so it is raised.
    /// </summary>
    /// <returns>A warning for each room that was raised.</returns>
    internal List<string> EnlargeSmallRooms()
    {
        List<string> warnings = [];

        foreach (RoomRules rule in Rooms)
        {
            Size smallest = RoomPiece.GetSmallest(rule);
            Size largest = RoomPiece.GetLargest(rule);

            if (smallest.Width >= SmallestSide)
            {
                continue;
            }

            smallest = new Size(SmallestSide, Math.Max(smallest.Height, SmallestSide));
            rule.ShortSide = new IntRange { Min = smallest.Width, Max = Math.Max(largest.Width, smallest.Width) };
            rule.LongSide = new IntRange { Min = smallest.Height, Max = Math.Max(largest.Height, smallest.Height) };
            warnings.Add($"{rule.Purpose} can be too small in the type file. It is at least {smallest.Width} x {smallest.Height} instead.");
        }

        return warnings;
    }
}
