using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>Clutter on the saved houses, and the single rules on made-up rooms.</summary>
public class ClutterPlacingServiceTests
{
    private const int Seeds = 4;

    private static readonly Dictionary<string, ObjectRules> Shipped = RuleLoader.LoadObjects(RulesFolder.Shipped);

    /// <summary>Every room and hallway of the houses with its clutter, for a few seeds.</summary>
    private static readonly Lazy<List<Place>> Places = new(() =>
        (from seed in Enumerable.Range(1, Seeds)
         from house in TestHouse.LoadAll()
         from place in PlaceClutter(house, seed)
         select place).ToList());

    /// <summary>A room or hallway of a house.</summary>
    /// <param name="Tables">The squares where table clutter can be.</param>
    /// <param name="Floor">The squares where floor clutter can be, apart from one kept open beside each staircase or ladder.</param>
    private sealed record Place(
        string Name, HashSet<Point> Tables, HashSet<Point> Floor, List<PlannedObject> Clutter, List<ObjectEntry> Entries, IntRange Fullness)
    {
        public List<Point> GetClutter(bool isOnTable) =>
            Clutter.Where(placed => Shipped[placed.Item].StandsOn.Count > 0 == isOnTable).SelectMany(placed => placed.Squares).ToList();
    }

    private static List<Place> PlaceClutter(TestHouse house, long seed)
    {
        (string name, TypeRules rules, MapPlan plan) = house;
        PlaceAll(seed, rules, Shipped, plan);

        return
        [
            .. from room in plan.Rooms
               let rule = rules.GetRoom(room.Purpose)
               select Make(room.Name, room.Floor, room.Squares, room.Connections, room.Objects, rule.Clutter, rule.ClutterFullness),
            .. from hallway in plan.Hallways
               select Make(hallway.Name, hallway.Floor, hallway.Squares, hallway.Connections, hallway.Objects,
                   rules.Hallway.Clutter, rules.Hallway.ClutterFullness)
        ];

        Place Make(string room, int floor, HashSet<Point> squares, List<PlannedConnection> doors,
            Dictionary<ObjectLayer, List<PlannedObject>> objects, List<ObjectEntry> entries, IntRange fullness)
        {
            List<PlannedObject> placed = [.. objects[ObjectLayer.Furniture], .. objects[ObjectLayer.Lighting]];
            HashSet<Point> tableLights = GetSquares(item => item == "surface_light");
            return new($"{name}, seed {seed}, {room}",
                [.. GetSquares(item => item is "standing_surface" or "dining_surface" or "bedside_surface").Except(tableLights)],
                [
                    .. squares.Except(GetSquares(item => item is not ("wall_light" or "ceiling_light")))
                        .Except(doors.Where(door => door.Door != "secret_door").SelectMany(door => door.Squares))
                        .Except(plan.GetStairs(floor).SelectMany(end => end.Squares.Concat(end.InFront)))
                ],
                objects[ObjectLayer.Clutter], entries, fullness);

            HashSet<Point> GetSquares(Func<string, bool> isWanted) =>
                [.. placed.Where(item => isWanted(item.Item)).SelectMany(item => item.Squares)];
        }
    }

    private static void PlaceAll(long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan)
    {
        List<FurnishedRoom> rooms = PlaceFurnitureAndLights(seed, rules, objects, plan);
        new ClutterPlacingService(seed, rules, objects, rooms).PlaceClutter();
    }

    private static List<FurnishedRoom> PlaceFurnitureAndLights(
        long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan)
    {
        FurniturePlacingService furniture = new(seed, rules, objects, plan);
        furniture.PlaceFurniture();
        new LightPlacingService(seed, rules, furniture.Rooms).PlaceLights();
        return furniture.Rooms;
    }

    /// <summary>So never on a table light, a door, stairs or the square in front of them, furniture or other clutter.</summary>
    [Fact]
    public void Table_clutter_is_only_on_free_tables_and_floor_clutter_only_on_free_floor()
    {
        Assert.All(Places.Value, place =>
        {
            Assert.All(place.Clutter, placed => Assert.Single(placed.Squares));
            Assert.Empty(place.GetClutter(isOnTable: true).Except(place.Tables));
            Assert.Empty(place.GetClutter(isOnTable: false).Except(place.Floor));
            Assert.Equal(place.Clutter.Count, place.Clutter.SelectMany(placed => placed.Squares).Distinct().Count());
            Assert.Empty(place.Clutter.Select(placed => placed.Item).Except(place.Entries.SelectMany(entry => TestRooms.GetItems(entry))));
        });

        // The houses show both.
        Assert.All([true, false], isOnTable => Assert.Contains(Places.Value, place => place.GetClutter(isOnTable).Count > 0));
    }

    [Fact]
    public void A_room_never_has_more_clutter_than_its_fullness() => Assert.All(Places.Value, place =>
    {
        Assert.InRange(place.GetClutter(isOnTable: true).Count, 0, GetPart(place.Tables));
        Assert.InRange(place.GetClutter(isOnTable: false).Count, 0, GetPart(place.Floor));

        int GetPart(HashSet<Point> squares) => (int)Math.Ceiling(squares.Count * place.Fullness.Max!.Value / 100.0);
    });

    /// <summary>The room has 30 squares. The table covers 4, and there is a light on one of them.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(34, 2, 9)] // 1.02 and 8.84, rounded up.
    [InlineData(100, 3, 26)]
    public void The_tables_and_the_floor_are_filled_separately_and_exactly(int fullness, int onTable, int onFloor)
    {
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), fullness, MakeEntry("cup"), MakeEntry("bone")), clutter =>
        {
            Assert.Equal(onTable, clutter.Count(placed => placed.Item == "cup"));
            Assert.Equal(onFloor, clutter.Count(placed => placed.Item == "bone"));
        });
    }

    [Fact]
    public void Nothing_is_placed_without_entries_or_without_a_square_for_them()
    {
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 10, 3));

        Assert.All(PlaceInRoom(room, 100), Assert.Empty);
        Assert.All(PlaceInRoom(room, 100, MakeEntry("shelf_cup")), Assert.Empty);
        Assert.All(PlaceInRoom(room, 100, new ObjectEntry { Item = "bone" }), Assert.Empty); // Its weight is 0.
    }

    /// <summary>There is no shelf, so only the other kind of the entry has a place.</summary>
    [Fact]
    public void An_entry_is_used_as_long_as_one_of_its_kinds_has_a_place() =>
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), 100, MakeEntry("shelf_cup", "cup")), clutter =>
            Assert.Equal(["cup", "cup", "cup"], clutter.Select(placed => placed.Item)));

    [Fact]
    public void The_kinds_of_an_entry_are_rolled_by_weight()
    {
        ObjectEntry entry = new() { AnyOf = [new() { Item = "bone", Weight = 9 }, new() { Item = "stone" }], Weight = 1 };

        // 26 squares in each of the 50 rooms.
        List<PlannedObject> clutter = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), 100, entry).SelectMany(placed => placed).ToList();
        Assert.InRange(clutter.Count(placed => placed.Item == "bone"), 1130, 1210);
    }

    [Fact]
    public void Entries_are_rolled_by_weight()
    {
        ObjectEntry often = MakeEntry("bone");
        often.Weight = 9;

        // 26 squares in each of the 50 rooms.
        List<PlannedObject> clutter = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), 100, often, MakeEntry("stone"))
            .SelectMany(placed => placed).ToList();
        Assert.InRange(clutter.Count(placed => placed.Item == "bone"), 1130, 1210);
    }

    /// <summary>10% to 50% of the 26 free squares on the floor.</summary>
    [Fact]
    public void The_fullness_is_rolled_for_each_room()
    {
        TypeRules rules = MakeRules(0, MakeEntry("bone"));
        rules.Rooms[0].ClutterFullness = new IntRange { Min = 10, Max = 50 };

        List<int> counts = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), rules).Select(clutter => clutter.Count).ToList();
        Assert.InRange(counts.Min(), 3, 5);
        Assert.InRange(counts.Max(), 11, 13);
    }

    /// <summary>The bone and the stone dislike any clutter on the floor. Two pieces are placed in a row of 5 squares.</summary>
    [Fact]
    public void Floor_clutter_can_stay_away_from_other_kinds_of_floor_clutter()
    {
        TypeRules rules = MakeRules(40, MakeEntry("bone", "stone"));
        rules.Rooms[0].Objects = [];

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 1)), rules), clutter =>
            Assert.InRange(SquareGeometry.GetDistance(clutter[0].Squares[0], clutter[1].Squares[0]), 2, 4));
    }

    [Fact]
    public void A_hallway_gets_clutter()
    {
        HashSet<Point> squares = SquareGeometry.GetSquares([new(1, 1, 10, 3)]);
        PlannedCorridor hallway = new() { Squares = squares, WallSquares = SquareGeometry.GetWallSquares(squares) };
        TypeRules rules = new() { Hallway = new() { Clutter = [MakeEntry("bone")], ClutterFullness = new IntRange { Min = 10 } } };

        PlaceAll(1, rules, Objects, new MapPlan { Hallways = [hallway] });

        Assert.Equal(3, hallway.Objects[ObjectLayer.Clutter].Count);
    }

    [Fact]
    public void The_same_seed_gives_the_same_clutter()
    {
        Assert.Equal(GetClutter(1), GetClutter(1));
        Assert.NotEqual(GetClutter(1), GetClutter(2));

        // The same furniture and lights, so that only the clutter can differ.
        static string GetClutter(long seed) => JsonConvert.SerializeObject(TestHouse.LoadAll().SelectMany(house =>
        {
            List<FurnishedRoom> rooms = PlaceFurnitureAndLights(1, house.Rules, Shipped, house.Plan);
            new ClutterPlacingService(seed, house.Rules, Shipped, rooms).PlaceClutter();
            return house.Plan.Rooms.Select(room => room.Objects[ObjectLayer.Clutter]);
        }));
    }

    [Fact]
    public void Nothing_else_in_the_plan_changes() => Assert.All(TestHouse.LoadAll(), house =>
    {
        List<FurnishedRoom> rooms = PlaceFurnitureAndLights(1, house.Rules, Shipped, house.Plan);
        string before = JsonConvert.SerializeObject(house.Plan);
        new ClutterPlacingService(1, house.Rules, Shipped, rooms).PlaceClutter();
        rooms.ForEach(room => room.Objects[ObjectLayer.Clutter].Clear());
        Assert.Equal(before, JsonConvert.SerializeObject(house.Plan));
    });

    /// <summary>For the made-up rooms.</summary>
    private static readonly Dictionary<string, ObjectRules> Objects = new()
    {
        ["table"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(2, 2), BlocksMovement = true },
        ["candle"] = new() { Layer = ObjectLayer.Lighting, FixedSize = new(1, 1), StandsOn = ["table"] },
        ["cup"] = new() { Layer = ObjectLayer.Clutter, FixedSize = new(1, 1), StandsOn = ["table"] },
        ["shelf_cup"] = new() { Layer = ObjectLayer.Clutter, FixedSize = new(1, 1), StandsOn = ["shelf"] },
        ["bone"] = new() { Layer = ObjectLayer.Clutter, FixedSize = new(1, 1), Likes = { ["clutter"] = -1 } },
        ["stone"] = new() { Layer = ObjectLayer.Clutter, FixedSize = new(1, 1), Likes = { ["clutter"] = -1 } }
    };

    private static ObjectEntry MakeEntry(params string[] anyOf) => new()
    {
        AnyOf = anyOf.Select(item => new ObjectChoice { Item = item }).ToList(), Weight = 1
    };

    /// <summary>The rules for a room with one table and a light on it.</summary>
    private static TypeRules MakeRules(int fullness, params ObjectEntry[] clutter) => new()
    {
        Rooms =
        [
            new RoomRules
            {
                Purpose = "Den",
                Objects = [new ObjectEntry { Item = "table", Count = new IntRange { Min = 1, Max = 1 } }],
                Lights = [MakeEntry("candle")],
                LightCoverage = new IntRange { Min = 1, Max = 1 },
                Clutter = [.. clutter],
                ClutterFullness = new IntRange { Min = fullness, Max = fullness }
            }
        ]
    };

    private static List<List<PlannedObject>> PlaceInRoom(PlannedRoom room, int fullness, params ObjectEntry[] clutter) =>
        PlaceInRoom(room, MakeRules(fullness, clutter));

    /// <summary>Fills a room with 50 seeds.</summary>
    /// <returns>Its clutter for each seed.</returns>
    private static List<List<PlannedObject>> PlaceInRoom(PlannedRoom room, TypeRules rules) => Enumerable.Range(1, 50).Select(seed =>
    {
        PlaceAll(seed, rules, Objects, new MapPlan { Rooms = [room] });
        return room.Objects[ObjectLayer.Clutter];
    }).ToList();
}
