using System.Drawing;

namespace DungeonGenerator.Tests;

/// <summary>Builds floors with their connections for the tests, and makes up types for them.</summary>
internal static class TestFloors
{
    public static List<PlannedRoom> PlanRooms(long seed, GenerationSettings settings, TypeRules rules)
    {
        FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
        List<PlannedRoom> rooms = RoomListPlanner.Plan(seed, settings, rules, workflows).Where(room => !room.IsSecret).ToList();
        new FloorPlanner(seed, settings, rules, workflows, rooms).Plan();
        return rooms;
    }

    /// <summary>Runs all planning steps up to the floors. False if one of them says it is not possible.</summary>
    public static bool TryBuild(long seed, GenerationSettings settings, TypeRules rules, out Built? built)
    {
        built = null;

        try
        {
            built = Build(seed, settings, rules, PlanRooms(seed, settings, rules));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Builds floors from rooms that already have one.</summary>
    public static Built Build(
        long seed, GenerationSettings settings, TypeRules rules, List<PlannedRoom> rooms, Size? start = null)
    {
        FloorWorkflows workflows = FloorWorkflows.Choose(seed, settings, rules);
        rooms.ForEach(room => workflows.PutOnFloor(room, room.Floor));
        SizePlanner.RollTargetSizes(seed, rules, rooms);
        workflows.ChooseFloorShape(rooms, settings);
        GrowingSize size = SizePlanner.ChooseMapSize(seed, settings, rules, workflows, rooms);
        size = start is null ? size : new GrowingSize(rules, start.Value, false, false, null);
        start = size.Size;
        List<string> warnings = [];
        MapPlan plan = new FloorBuilder(seed, settings, rules, workflows, size, warnings).Build(rooms);
        ConnectionPlanner connections = new(seed, settings, rules, workflows, plan);
        connections.AddStairs();
        connections.AddDoors();
        connections.ShortenCorridors();
        connections.FinishOutside();
        return new Built(settings, plan, warnings, start.Value);
    }

    /// <summary>Adjacent rooms in a rectangle, on floors from 0 up. Floor 1 is the largest if there is one.</summary>
    public static Built Build(TypeRules rules, long seed, params (string Purpose, int Floor)[] rooms)
    {
        int top = rooms.Max(room => room.Floor);
        GenerationSettings settings = new()
        {
            Type = "Test", NumberOfRooms = rooms.Length, BottomFloor = 0, TopFloor = top,
            LargestFloorLevel = Math.Min(1, top),
            ConnectionType = ConnectionType.Adjacent, FloorShape = FloorShape.Rectangle
        };
        return Build(seed, settings, rules, rooms
            .Select((room, index) => new PlannedRoom { Id = index + 1, Purpose = room.Purpose, Floor = room.Floor })
            .ToList());
    }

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

    /// <param name="Start">The map size before it grew.</param>
    internal sealed record Built(GenerationSettings Settings, MapPlan Plan, List<string> Warnings, Size Start);
}
