namespace DungeonGenerator;

/// <summary>What to generate. None means Room if a room purpose is set, otherwise Map.</summary>
public enum GenerationScope
{
    None,
    Map,
    Room
}

public enum RoomShape
{
    None,
    Rectangle,
    LShape,
    Round,
    Cave
}

public enum ConnectionType
{
    None,
    Corridor,
    Adjacent
}

public enum FloorShape
{
    None,
    Rectangle,
    LShape,
    TShape,
    UShape
}

public enum GeneratorKind
{
    None,
    Rooms
}

/// <summary>The layers of an image, from the bottom to the top.</summary>
public enum ObjectLayer
{
    None,
    Architecture,
    Stairs,
    Secrets,
    Rugs,
    WallItems,
    Furniture,
    Clutter,
    Lighting
}

/// <summary>Where a rug is.</summary>
public enum RugSpot
{
    None,
    Under,
    InFrontOf,
    Middle,
    Entrance
}

public enum FloorLink
{
    None,
    Stairs,
    Ladder
}

/// <summary>
/// The planning stages that make random choices. Each gets its own sub-seed.
/// The numbers are part of the seed, so changing one changes every map. New stages take a new number.
/// </summary>
// The spec does not name the stages. These follow the planning steps in section 10, plus the type pick.
internal enum GenerationStage
{
    None = 0,
    TypePick = 1,
    RoomCount = 2,
    SecretCounts = 3,
    Purposes = 4,
    Floors = 5,
    Hallways = 6,
    MapSize = 7,
    RoomSizes = 8,
    Layout = 9,
    Connections = 10,
    Secrets = 11,
    ConnectionType = 12,
    UndergroundConnectionType = 13,
    FloorShape = 14,
    MovedRooms = 15,
    RoomFloors = 16,
    RoomShapes = 17,
    FloorOutline = 18,
    SmallestLayout = 19,
    Growth = 20,
    Coverage = 21,
    FloorLinks = 22,
    LinkPlaces = 23,
    PaddingPurposes = 24,
    HiddenFloors = 25,
    VirtualRooms = 26,
    Windows = 27,
    Furniture = 28,
    Lights = 29,
    Clutter = 30,
    RoomSecretCounts = 31,
    RoomSecrets = 32,
    Rugs = 33,
    UpperFloorSizes = 34
}

/// <summary>What is on the other side of a door.</summary>
internal enum ConnectionTarget
{
    None,
    Room,
    Corridor,
    Hallway,
    Outside
}

/// <summary>How good a place for a door is. The best ones come first.</summary>
internal enum DoorSpotQuality
{
    Good,

    /// <summary>Directly next to stairs or a ladder, which take space that the door could use.</summary>
    BesideStairs,

    InCorner,

    /// <summary>Directly next to another door.</summary>
    BesideDoor,

    /// <summary>On a square that another door already uses, on another side of it.</summary>
    OnDoor
}
