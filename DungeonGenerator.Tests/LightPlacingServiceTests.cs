using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>Lights on the saved houses, and the single rules on made-up rooms.</summary>
public class LightPlacingServiceTests
{
    private const int Seeds = 4;

    private static readonly Dictionary<string, ObjectRules> Shipped = RuleLoader.LoadObjects(RulesFolder.Shipped);

    /// <summary>Every room and hallway of the houses with its lights, for a few seeds.</summary>
    private static readonly Lazy<List<Place>> Places = new(() =>
        (from seed in Enumerable.Range(1, Seeds)
         from house in TestHouse.LoadAll()
         from place in PlaceLights(house, seed)
         select place).ToList());

    /// <summary>A room or hallway of a house.</summary>
    /// <param name="Inside">The squares inside its walls.</param>
    /// <param name="Walls">The squares of its walls, without doors. A secret door looks like a wall.</param>
    private sealed record Place(
        string Name, HashSet<Point> Inside, HashSet<Point> Walls, HashSet<Point> Stairs, List<PlannedConnection> Doors,
        List<PlannedWindow> Windows, List<PlannedObject> Objects, List<PlannedObject> Lights, List<ObjectEntry> Entries, IntRange Coverage)
    {
        public HashSet<Point> GetSquares(Func<ObjectRules, bool> isWanted) =>
            [.. Objects.Concat(Lights).Where(placed => isWanted(Shipped[placed.Item])).SelectMany(placed => placed.Squares)];
    }

    private static List<Place> PlaceLights(TestHouse house, long seed)
    {
        (string name, TypeRules rules, MapPlan plan) = house;
        PlaceAll(seed, rules, Shipped, plan);

        return
        [
            .. from room in plan.Rooms
               let rule = rules.GetRoom(room.Purpose)
               select Make(room.Name, room.Floor, room.FloorSquares, room.WallSquares, room.Connections, room.Windows,
                   room.Objects, room.Lights, rule.Lights, rule.LightCoverage),
            .. from hallway in plan.Hallways
               select Make(hallway.Name, hallway.Floor, hallway.Squares, hallway.WallSquares, hallway.Connections, hallway.Windows,
                   hallway.Objects, hallway.Lights, rules.HallwayLights, rules.HallwayLightCoverage)
        ];

        Place Make(string room, int floor, HashSet<Point> inside, HashSet<Point> walls, List<PlannedConnection> doors,
            List<PlannedWindow> windows, List<PlannedObject> objects, List<PlannedObject> lights, List<ObjectEntry> entries, IntRange coverage) =>
            new($"{name}, seed {seed}, {room}", inside,
                [.. walls.Except(doors.Where(door => door.Door != "secret_door").SelectMany(door => door.Squares))],
                [.. plan.GetStairsSquares(floor)], doors, windows, objects, lights, entries, coverage);
    }

    /// <returns>The warnings about lights.</returns>
    private static List<string> PlaceAll(long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan)
    {
        FurniturePlacingService furniture = new(seed, rules, objects, plan);
        furniture.PlaceFurniture();
        LightPlacingService lights = new(seed, rules, plan, furniture.Rooms);
        lights.PlaceLights();
        return lights.Warnings;
    }

    [Fact]
    public void Each_kind_is_only_where_it_may_be()
    {
        Assert.All(Places.Value, place => Assert.All(place.Lights, light =>
        {
            Point square = Assert.Single(light.Squares);
            bool isOnTable = place.Objects.Exists(placed => placed.Item == "standing_surface" && placed.Squares.Contains(square));
            bool isOnEmptyFloor = !place.Objects.Exists(placed => placed.Squares.Contains(square))
                && !place.Doors.Where(door => door.Door != "secret_door").SelectMany(door => door.Squares).Any(GetBeside(square).Contains);
            List<Point> walls = GetBeside(square).Where(place.Walls.Contains).ToList();

            Assert.Contains(square, place.Inside.Except(place.Stairs));
            Assert.Contains(place.Entries, entry => entry.AnyOf.Contains(light.Item));
            Assert.True(light.Item switch
            {
                "surface_light" => isOnTable,
                "standing_light" => isOnEmptyFloor,
                "wall_light" => isOnEmptyFloor && walls.Count > 0
                    && (walls.TrueForAll(wall => wall.X == square.X) || walls.TrueForAll(wall => wall.Y == square.Y))
                    && !place.Windows.SelectMany(window => window.Squares).Any(walls.Contains),
                _ => true
            }, $"{place.Name}, {light.Item}");
        }));

        // The houses show every kind.
        Assert.Equal(["ceiling_light", "standing_light", "surface_light", "wall_light"],
            Places.Value.SelectMany(place => place.Lights).Select(light => light.Item).Distinct().Order());
    }

    [Fact]
    public void Two_lights_are_at_least_3_steps_apart() => Assert.All(Places.Value, place =>
    {
        List<Point> hearths = place.GetSquares(rule => rule.GivesLight).ToList();
        List<Point> lights = place.Lights.SelectMany(light => light.Squares).ToList();

        Assert.All(lights, light => Assert.DoesNotContain(lights.Except([light]).Concat(hearths),
            other => SquareGeometry.GetDistance(light, other) < 3));
    });

    [Fact]
    public void A_room_never_has_more_lights_than_its_coverage_or_more_of_a_kind_than_its_maximum() => Assert.All(Places.Value, place =>
    {
        Assert.InRange(place.Lights.Count, 0, (int)Math.Ceiling(place.Inside.Count * (place.Coverage.Max ?? 0) / 100.0));
        Assert.All(place.Entries, entry =>
            Assert.False(place.Lights.Count(light => entry.AnyOf.Contains(light.Item)) > entry.Count.Max, place.Name));
    });

    [Fact]
    public void Standing_lights_block_nothing() => Assert.All(Places.Value, place =>
    {
        HashSet<Point> open = [.. place.Inside.Except(place.Stairs).Except(place.GetSquares(rule => rule.BlocksMovement))];
        HashSet<Point> fronts = [.. place.Doors.SelectMany(door => door.Squares).SelectMany(GetBeside)];

        Assert.True(SquareGeometry.GetPieces(open).Count == 1, place.Name);
        Assert.All(place.Lights.Where(light => light.Item == "standing_light"), light => Assert.DoesNotContain(light.Squares[0], fronts));
        Assert.All(place.Objects.Concat(place.Lights).Where(placed => Shipped[placed.Item].BlocksMovement), placed =>
            Assert.Contains(placed.Squares.SelectMany(GetBeside), open.Contains));
    });

    [Fact]
    public void The_same_seed_gives_the_same_lights()
    {
        Assert.Equal(GetLights(1), GetLights(1));
        Assert.NotEqual(GetLights(1), GetLights(2));

        // The same furniture, so that only the lights can differ.
        static string GetLights(long seed) => JsonConvert.SerializeObject(TestHouse.LoadAll().SelectMany(house =>
        {
            FurniturePlacingService furniture = new(1, house.Rules, Shipped, house.Plan);
            furniture.PlaceFurniture();
            new LightPlacingService(seed, house.Rules, house.Plan, furniture.Rooms).PlaceLights();
            return house.Plan.Rooms.Select(room => room.Lights);
        }));
    }

    [Fact]
    public void Nothing_else_in_the_plan_changes() => Assert.All(TestHouse.LoadAll(), house =>
    {
        FurniturePlacingService furniture = new(1, house.Rules, Shipped, house.Plan);
        furniture.PlaceFurniture();
        string before = GetPlanWithoutLights();
        new LightPlacingService(1, house.Rules, house.Plan, furniture.Rooms).PlaceLights();
        Assert.Equal(before, GetPlanWithoutLights());

        string GetPlanWithoutLights()
        {
            house.Plan.Rooms.ForEach(room => room.Lights = []);
            house.Plan.Hallways.ForEach(hallway => hallway.Lights = []);
            return JsonConvert.SerializeObject(house.Plan);
        }
    });

    [Fact]
    public void Zones_have_the_same_size_in_every_shape()
    {
        HashSet<Point> rectangle = SquareGeometry.GetSquares([new(1, 1, 6, 4)]);
        HashSet<Point> lShape = SquareGeometry.GetSquares([new(1, 1, 2, 8), new(3, 7, 4, 2)]);

        Assert.All([rectangle, lShape], floor => Assert.All([1, 2, 3, 4], zones =>
        {
            List<HashSet<Point>> split = ZoneSplitter.Split(floor, zones);
            Assert.All(split, zone => Assert.Equal(floor.Count / zones, zone.Count));
            Assert.Equal(floor, split.SelectMany(zone => zone).ToHashSet());
        }));
    }

    [Fact]
    public void A_zone_for_nearly_every_square_is_possible() => Assert.All(Enumerable.Range(1, 9), zones =>
        Assert.InRange(ZoneSplitter.Split(SquareGeometry.GetSquares([new(0, 0, 3, 3)]), zones).Count, 1, zones));

    /// <summary>The room has 30 squares.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(7, 3)] // 2.1, rounded up.
    public void Each_zone_gets_one_light_and_the_coverage_is_rounded_up(int coverage, int expected)
    {
        Dictionary<string, ObjectRules> objects = new() { ["lamp"] = MakeLight(new() { HangsFromCeiling = true }) };

        Assert.All(PlaceInRoom(MakeRoom(new(0, 0, 12, 5)), objects, coverage, []), result =>
        {
            Assert.Equal(expected, result.Lights.Count);

            if (expected > 0)
            {
                Assert.All(ZoneSplitter.Split(SquareGeometry.GetSquares([new(1, 1, 10, 3)]), expected),
                    zone => Assert.Single(result.Lights, light => zone.Contains(light.Squares[0])));
            }
        });
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(7, 2)]
    public void Furniture_that_gives_light_counts_as_the_light_of_its_zone(int coverage, int expected)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["fire"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), GivesLight = true, Likes = { ["corner"] = 1 } },
            ["lamp"] = MakeLight(new() { HangsFromCeiling = true })
        };

        Assert.All(PlaceInRoom(MakeRoom(new(0, 0, 12, 5)), objects, coverage, ["fire"]), result =>
        {
            Assert.Equal(expected, result.Lights.Count);
            Assert.Empty(result.Warnings);
        });
    }

    /// <summary>The room is one square wide, and its ends are corners. So a light can be at 2 to 8.</summary>
    [Theory]
    [InlineData(null, new[] { 5 })]
    [InlineData(6, new[] { 3, 4 })] // The window leaves 2 to 5 and 7 to 8, and both middle squares of each are equal.
    public void A_wall_light_is_in_the_middle_of_a_free_stretch(int? window, int[] expected)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["torch"] = MakeLight(new() { HangsOnWall = true, Likes = { ["wall_middle"] = 2 } })
        };
        PlannedRoom room = MakeRoom(new(0, 0, 11, 3));

        if (window is { } x)
        {
            room.Windows.Add(new PlannedWindow { Squares = [new(x, 0)] });
            expected = [.. expected, 7, 8];
        }

        Assert.Equal(expected, PlaceInRoom(room, objects, 1, [])
            .Select(result => Assert.Single(result.Lights).Squares[0].X).Distinct().Order());
    }

    [Fact]
    public void A_ceiling_light_is_directly_above_what_it_likes()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["table"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["wall"] = -1 } },
            ["lamp"] = MakeLight(new() { HangsFromCeiling = true, Likes = { ["table"] = 2 } })
        };

        Assert.All(PlaceInRoom(MakeRoom(new(0, 0, 7, 7)), objects, 1, ["table"]), result =>
            Assert.Equal(Assert.Single(result.Objects).Squares, Assert.Single(result.Lights).Squares));
    }

    [Fact]
    public void A_warning_names_a_room_without_any_light()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["door"] = new(),
            ["lamp"] = MakeLight(new() { BlocksMovement = true })
        };

        // Both squares are in front of a door.
        PlannedRoom room = MakeRoom(new(0, 0, 4, 3));
        room.Floor = 2;
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(0, 1)] });
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(3, 1)] });

        Assert.All(PlaceInRoom(room, objects, 5, []), result => Assert.Equal(
            ["Den1 on floor 2 has no light, because there is no place for one."], result.Warnings));
        Assert.All(PlaceInRoom(room, objects, 0, []), result => Assert.Empty(result.Warnings));
    }

    private static ObjectRules MakeLight(ObjectRules rule)
    {
        rule.Layer = ObjectLayer.Lighting;
        rule.FixedSize = new(1, 1);
        return rule;
    }

    private static PlannedRoom MakeRoom(Rectangle bounds)
    {
        PlannedRoom room = new() { Id = 1, Name = "Den1", Purpose = "Den" };
        RoomPlace.FromPieces([bounds]).Fill(room);
        return room;
    }

    /// <summary>Fills a room with 50 seeds.</summary>
    /// <param name="objects">Everything in the lighting layer can be used as a light.</param>
    /// <param name="coverage">Always this many percent.</param>
    /// <param name="furniture">One of each is required.</param>
    private static List<(List<PlannedObject> Objects, List<PlannedObject> Lights, List<string> Warnings)> PlaceInRoom(
        PlannedRoom room, Dictionary<string, ObjectRules> objects, int coverage, List<string> furniture)
    {
        TypeRules rules = new()
        {
            Rooms =
            [
                new RoomRules
                {
                    Purpose = "Den",
                    Objects = furniture.Select(item => new ObjectEntry { AnyOf = [item], Count = new IntRange { Min = 1, Max = 1 } }).ToList(),
                    Lights = objects.Where(item => item.Value.Layer == ObjectLayer.Lighting)
                        .Select(item => new ObjectEntry { AnyOf = [item.Key], Weight = 1 }).ToList(),
                    LightCoverage = new IntRange { Min = coverage, Max = coverage }
                }
            ]
        };

        return Enumerable.Range(1, 50).Select(seed =>
        {
            List<string> warnings = PlaceAll(seed, rules, objects, new MapPlan { Rooms = [room] });
            return (room.Objects, room.Lights, warnings);
        }).ToList();
    }

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);
}
