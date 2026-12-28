namespace DungeonGenerator.Tests;

/// <summary>Makes up types for the tests.</summary>
internal static class TestFloors
{
    public static TypeRules MadeUpRules() => new()
    {
        ConnectionTypes = [ConnectionType.Adjacent],
        Rooms =
        [
            MakeRoom("Chamber", passThrough: true, count: 6, floor: null),
            MakeRoom("Cell", passThrough: false, count: null, floor: null),
            MakeHall()
        ]
    };

    /// <summary>A hall that can be on any floor.</summary>
    public static RoomRules MakeHall()
    {
        RoomRules hall = MakeRoom("Lobby", passThrough: true, count: null, floor: null);
        hall.IsHall = true;
        hall.HasEntrance = false;
        return hall;
    }

    public static RoomRules MakeRoom(string purpose, bool passThrough, int? count, int? floor) => new()
    {
        Purpose = purpose,
        PassThrough = passThrough,
        HasEntrance = passThrough,
        Count = new IntRange { Min = count },
        OnFloors = new IntRange { Min = floor, Max = floor },
        Shapes = [RoomShape.Rectangle, RoomShape.LShape],
        ShortSide = new IntRange { Min = 4, Max = 7 },
        LongSide = new IntRange { Min = 5, Max = 9 }
    };
}
