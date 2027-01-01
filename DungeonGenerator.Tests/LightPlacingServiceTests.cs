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
    /// <param name="Squares">Every square of it.</param>
    /// <param name="Walls">The ones at its walls, without doors. A secret door looks like a wall.</param>
    private sealed record Place(
        string Name, HashSet<Point> Squares, HashSet<Point> Walls, HashSet<Point> Stairs, List<PlannedConnection> Doors,
        List<PlannedObject> Windows, List<PlannedObject> Objects, List<PlannedObject> Lights, List<ObjectEntry> Entries, IntRange Coverage)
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
               select Make(room.Name, room.Floor, room.Squares, room.WallSquares, room.Connections, room.Windows,
                   TestRooms.GetFurniture(room.Objects), room.Objects[ObjectLayer.Lighting], rule.Lights, rule.LightCoverage),
            .. from hallway in plan.Hallways
               select Make(hallway.Name, hallway.Floor, hallway.Squares, hallway.WallSquares, hallway.Connections, hallway.Windows,
                   TestRooms.GetFurniture(hallway.Objects), hallway.Objects[ObjectLayer.Lighting], rules.Hallway.Lights, rules.Hallway.LightCoverage)
        ];

        Place Make(string room, int floor, HashSet<Point> squares, HashSet<Point> walls, List<PlannedConnection> doors,
            List<PlannedObject> windows, List<PlannedObject> objects, List<PlannedObject> lights, List<ObjectEntry> entries, IntRange coverage) =>
            new($"{name}, seed {seed}, {room}", squares,
                [.. walls.Except(doors.Where(door => door.Door != "secret_door").SelectMany(door => door.Squares))],
                [.. plan.GetStairsSquares(floor)], doors, windows, objects, lights, entries, coverage);
    }

    /// <returns>The warnings about lights.</returns>
    private static List<string> PlaceAll(long seed, TypeRules rules, Dictionary<string, ObjectRules> objects, MapPlan plan)
    {
        FurniturePlacingService furniture = new(seed, rules, objects, plan);
        furniture.PlaceFurniture();
        LightPlacingService lights = new(seed, rules, furniture.Rooms);
        lights.PlaceLights();
        return lights.Warnings;
    }

    [Fact]
    public void Each_kind_is_only_where_it_may_be()
    {
        Assert.All(Places.Value, place => Assert.All(place.Lights, light =>
        {
            Point square = Assert.Single(light.Squares);
            bool isOnTable = place.Objects.Exists(placed =>
                placed.Item is "standing_surface" or "dining_surface" or "bedside_surface" && placed.Squares.Contains(square));
            bool isOnEmptyFloor = !place.GetSquares(rule => rule.Layer == ObjectLayer.Furniture)
                    .Contains(square)
                && !place.Doors.Where(door => door.Door != "secret_door").SelectMany(door => door.Squares).Contains(square);
            List<Point> outside = GetBeside(square).Except(place.Squares).ToList();

            Assert.Contains(square, place.Squares.Except(place.Stairs));
            Assert.Contains(place.Entries, entry => TestRooms.GetItems(entry).Contains(light.Item));
            Assert.True(light.Item switch
            {
                "surface_light" => isOnTable,
                "standing_light" => isOnEmptyFloor,
                "wall_light" => place.Walls.Contains(square)
                    && (outside.TrueForAll(wall => wall.X == square.X) || outside.TrueForAll(wall => wall.Y == square.Y)),
                _ => true
            }, $"{place.Name}, {light.Item}");
        }));

        // The houses show every kind.
        Assert.Equal(["ceiling_light", "standing_light", "surface_light", "wall_light"],
            Places.Value.SelectMany(place => place.Lights).Select(light => light.Item).Distinct().Order());
    }

    [Fact]
    public void A_wall_square_holds_one_thing_that_hangs_there() => Assert.All(Places.Value, place =>
    {
        List<Point> hanging = place.Objects.Concat(place.Lights).Where(placed => Shipped[placed.Item].HangsOnWall)
            .SelectMany(placed => placed.Squares).Concat(place.Windows.SelectMany(window => window.Squares)).ToList();

        Assert.Equal(hanging.Count, hanging.Distinct().Count());
        Assert.Subset(place.Walls, hanging.ToHashSet());
    });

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
        Assert.InRange(place.Lights.Count, 0, (int)Math.Ceiling(place.Squares.Count * (place.Coverage.Max ?? 0) / 100.0));
        Assert.All(place.Entries, entry =>
            Assert.False(place.Lights.Count(light => TestRooms.GetItems(entry).Contains(light.Item)) > entry.Count.Max, place.Name));
    });

    [Fact]
    public void Standing_lights_block_nothing() => Assert.All(Places.Value, place =>
    {
        HashSet<Point> open = [.. place.Squares.Except(place.Stairs).Except(place.GetSquares(rule => rule.BlocksMovement))];
        HashSet<Point> doors = [.. place.Doors.SelectMany(door => door.Squares)];

        Assert.True(SquareGeometry.GetPieces(open).Count == 1, place.Name);
        Assert.All(place.Lights.Where(light => light.Item == "standing_light"), light => Assert.DoesNotContain(light.Squares[0], doors));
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
            new LightPlacingService(seed, house.Rules, furniture.Rooms).PlaceLights();
            return house.Plan.Rooms.Select(room => room.Objects[ObjectLayer.Lighting]);
        }));
    }

    [Fact]
    public void Nothing_else_in_the_plan_changes() => Assert.All(TestHouse.LoadAll(), house =>
    {
        FurniturePlacingService furniture = new(1, house.Rules, Shipped, house.Plan);
        furniture.PlaceFurniture();
        string before = GetPlanWithoutLights();
        new LightPlacingService(1, house.Rules, furniture.Rooms).PlaceLights();
        Assert.Equal(before, GetPlanWithoutLights());

        string GetPlanWithoutLights()
        {
            house.Plan.Rooms.ForEach(room => room.Objects[ObjectLayer.Lighting].Clear());
            house.Plan.Hallways.ForEach(hallway => hallway.Objects[ObjectLayer.Lighting].Clear());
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

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), objects, coverage, []), result =>
        {
            Assert.Equal(expected, result.Lights.Count);

            if (expected > 0)
            {
                Assert.All(ZoneSplitter.Split(SquareGeometry.GetSquares([new(0, 0, 10, 3)]), expected),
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

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), objects, coverage, ["fire"]), result =>
        {
            Assert.Equal(expected, result.Lights.Count);
            Assert.Empty(result.Warnings);
        });
    }

    /// <summary>The room is one square wide, and its ends are corners. So a light can be at 1 to 7.</summary>
    [Theory]
    [InlineData(null, new[] { 4 })]
    [InlineData(5, new[] { 2, 3 })] // The window leaves 1 to 4 and 6 to 7, and both middle squares of each are equal.
    public void A_wall_light_is_in_the_middle_of_a_free_stretch(int? window, int[] expected)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["torch"] = MakeLight(new() { HangsOnWall = true, Likes = { ["wall_middle"] = 2 } })
        };
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 9, 1));

        if (window is { } x)
        {
            room.Windows.Add(new PlannedObject { Squares = [new(x, 0)] });
            expected = [.. expected, 6, 7];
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

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, 1, ["table"]), result =>
            Assert.Equal(Assert.Single(result.Objects).Squares, Assert.Single(result.Lights).Squares));
    }

    /// <summary>The coverage gives the room 4 zones, and only one of them has the middle.</summary>
    [Fact]
    public void A_ceiling_light_that_likes_the_middle_is_there_and_the_number_of_lights_stays_the_same()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["chandelier"] = MakeLight(new() { HangsFromCeiling = true, Likes = { ["middle"] = 1 } }),
            ["lamp"] = MakeLight(new() { BlocksMovement = true, Likes = { ["corner"] = 1 } })
        };
        TypeRules rules = MakeRules(objects, new IntRange { Min = 4, Max = 4 }, []);

        List<List<PlannedObject>> rooms = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 11, 9)), objects, rules)
            .Select(result => result.Lights).ToList();

        Assert.All(rooms, lights => Assert.Equal(4, lights.Count));
        Assert.All(rooms.SelectMany(lights => lights).Where(light => light.Item == "chandelier"), light =>
            Assert.Equal([new Point(5, 4)], light.Squares));
        Assert.Contains(rooms, lights => lights.Exists(light => light.Item == "chandelier"));
    }

    /// <summary>The hearth lights one of the 3 zones, so the chandelier counts as one of the other two lights, wherever it hangs.</summary>
    [Fact]
    public void A_ceiling_light_in_the_middle_does_not_give_a_room_with_a_hearth_more_lights()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["fire"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), GivesLight = true, Likes = { ["corner"] = 1 } },
            ["chandelier"] = MakeLight(new() { HangsFromCeiling = true, Likes = { ["middle"] = 1 } }),
            ["lamp"] = MakeLight(new() { BlocksMovement = true })
        };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), objects, 7, ["fire"]), result =>
            Assert.InRange(result.Lights.Count, 1, 2));
    }

    [Fact]
    public void A_warning_names_a_room_without_any_light()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["door"] = new(),
            ["lamp"] = MakeLight(new() { BlocksMovement = true })
        };

        // Both squares are a door.
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 2, 1));
        room.Floor = 2;
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(0, 0)] });
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(1, 0)] });

        Assert.All(PlaceInRoom(room, objects, 5, []), result => Assert.Equal(
            ["Den1 on floor 2 has no light, because there is no place for one."], result.Warnings));
        Assert.All(PlaceInRoom(room, objects, 0, []), result => Assert.Empty(result.Warnings));
    }

    [Fact]
    public void A_room_without_a_place_gives_no_warning_if_it_can_have_no_light()
    {
        // There is no table to stand on.
        Dictionary<string, ObjectRules> objects = new() { ["candle"] = MakeLight(new() { StandsOn = ["table"] }) };
        TypeRules rules = MakeRules(objects, new IntRange { Min = 0, Max = 100 }, []);

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 3)), objects, rules), result =>
        {
            Assert.Empty(result.Lights);
            Assert.Empty(result.Warnings);
        });
    }

    [Fact]
    public void A_surface_light_can_stand_on_a_bedside_table()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["bedside_surface"] = Shipped["bedside_surface"], ["surface_light"] = Shipped["surface_light"]
        };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 3)), objects, 5, ["bedside_surface"]), result =>
            Assert.Equal(Assert.Single(result.Objects).Squares, Assert.Single(result.Lights).Squares));
    }

    /// <summary>The hallway has 30 squares.</summary>
    [Fact]
    public void A_hallway_gets_lights()
    {
        HashSet<Point> squares = SquareGeometry.GetSquares([new(1, 1, 10, 3)]);
        PlannedCorridor hallway = new() { Squares = squares, WallSquares = SquareGeometry.GetWallSquares(squares) };
        TypeRules rules = new()
        {
            Hallway = new()
            {
                Lights = [new ObjectEntry { Item = "lamp", Weight = 1 }],
                LightCoverage = new IntRange { Min = 7, Max = 7 }
            }
        };

        PlaceAll(1, rules, new() { ["lamp"] = MakeLight(new() { HangsFromCeiling = true }) }, new MapPlan { Hallways = [hallway] });

        Assert.Equal(3, hallway.Objects[ObjectLayer.Lighting].Count);
    }

    /// <summary>The room has two squares. The light likes the one of the secret door best.</summary>
    [Fact]
    public void A_standing_light_is_never_on_a_secret_door()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["secret_door"] = new() { LooksLikeWall = true },
            ["lamp"] = MakeLight(new() { BlocksMovement = true, Likes = { ["window"] = 1 } })
        };
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 2, 1));
        room.Connections.Add(new PlannedConnection { Door = "secret_door", Squares = [new(0, 0)] });
        room.Windows.Add(new PlannedObject { Squares = [new(0, 0)] });

        Assert.All(PlaceInRoom(room, objects, 1, []), result =>
            Assert.Equal([new Point(1, 0)], Assert.Single(result.Lights).Squares));
    }

    /// <summary>The closet is below the window, so its front is the middle of the room. The light likes that square best.</summary>
    [Fact]
    public void A_standing_light_is_never_on_the_open_front_of_furniture()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["closet"] = new()
            {
                Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), BlocksMovement = true, HasOpenFront = true,
                Likes = { ["window"] = 1 }
            },
            ["lamp"] = MakeLight(new() { BlocksMovement = true, Likes = { ["closet"] = 1, ["wall"] = -1 } })
        };
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 3, 3));
        room.Windows.Add(new PlannedObject { Squares = [new(1, 0)] });

        Assert.All(PlaceInRoom(room, objects, 1, ["closet"]), result =>
        {
            Assert.Equal([new Point(1, 0)], Assert.Single(result.Objects).Squares);
            Assert.NotEqual([new Point(1, 1)], Assert.Single(result.Lights).Squares);
        });
    }

    /// <summary>The stairs or the ladder take every square that is not at a wall, and the light likes those best.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_ceiling_light_is_never_above_stairs_or_a_ladder(int length)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["lamp"] = MakeLight(new() { HangsFromCeiling = true, Likes = { ["wall"] = -1 } })
        };
        PlannedStairs stairs = new() { Squares = [.. SquareGeometry.GetSquares([new(1, 1, length, 1)])] };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 2 + length, 3)), objects, 1, [], stairs), result =>
            Assert.DoesNotContain(Assert.Single(result.Lights).Squares[0], stairs.Squares));
    }

    [Fact]
    public void The_weights_decide_the_kind_of_light()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["often"] = MakeLight(new() { HangsFromCeiling = true }),
            ["rarely"] = MakeLight(new() { HangsFromCeiling = true })
        };
        TypeRules rules = MakeRules(objects, new IntRange { Min = 1, Max = 1 }, []);
        rules.Rooms[0].Lights[0].Weight = 9;

        // About 45 of the 50 rooms.
        Assert.InRange(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 3)), objects, rules)
            .Count(result => Assert.Single(result.Lights).Item == "often"), 40, 49);
    }

    [Fact]
    public void A_light_with_weight_0_is_never_placed()
    {
        Dictionary<string, ObjectRules> objects = new() { ["lamp"] = MakeLight(new() { HangsFromCeiling = true }) };
        TypeRules rules = MakeRules(objects, new IntRange { Min = 10, Max = 10 }, []);
        rules.Rooms[0].Lights[0].Weight = 0;

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, rules), result => Assert.Empty(result.Lights));
    }

    /// <summary>The room has 30 squares, so 1 to 10 percent are 1 to 3 lights.</summary>
    [Fact]
    public void The_coverage_is_rolled_between_its_minimum_and_maximum()
    {
        Dictionary<string, ObjectRules> objects = new() { ["lamp"] = MakeLight(new() { HangsFromCeiling = true }) };
        TypeRules rules = MakeRules(objects, new IntRange { Min = 1, Max = 10 }, []);

        Assert.Equal([1, 2, 3], PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 3)), objects, rules)
            .Select(result => result.Lights.Count).Distinct().Order());
    }

    private static ObjectRules MakeLight(ObjectRules rule)
    {
        rule.Layer = ObjectLayer.Lighting;
        rule.FixedSize = new(1, 1);
        return rule;
    }


    /// <summary>Fills a room with 50 seeds.</summary>
    /// <param name="objects">Everything in the lighting layer can be used as a light.</param>
    /// <param name="coverage">Always this many percent.</param>
    /// <param name="furniture">One of each is required.</param>
    private static List<(List<PlannedObject> Objects, List<PlannedObject> Lights, List<string> Warnings)> PlaceInRoom(
        PlannedRoom room, Dictionary<string, ObjectRules> objects, int coverage, List<string> furniture, params PlannedStairs[] stairs) =>
        PlaceInRoom(room, objects, MakeRules(objects, new IntRange { Min = coverage, Max = coverage }, furniture), stairs);

    private static List<(List<PlannedObject> Objects, List<PlannedObject> Lights, List<string> Warnings)> PlaceInRoom(
        PlannedRoom room, Dictionary<string, ObjectRules> objects, TypeRules rules, params PlannedStairs[] stairs) =>
        Enumerable.Range(1, 50).Select(seed =>
        {
            List<string> warnings = PlaceAll(seed, rules, objects, new MapPlan { Rooms = [room], Stairs = [.. stairs] });
            return (TestRooms.GetFurniture(room.Objects), room.Objects[ObjectLayer.Lighting], warnings);
        }).ToList();

    /// <summary>The rules for a room with these objects. Every kind of light has the same weight.</summary>
    private static TypeRules MakeRules(Dictionary<string, ObjectRules> objects, IntRange coverage, List<string> furniture) => new()
    {
        Rooms =
        [
            new RoomRules
            {
                Purpose = "Den",
                Objects = furniture.Select(item => new ObjectEntry { Item = item, Count = new IntRange { Min = 1, Max = 1 } }).ToList(),
                Lights = objects.Where(item => item.Value.Layer == ObjectLayer.Lighting)
                    .Select(item => new ObjectEntry { Item = item.Key, Weight = 1 }).ToList(),
                LightCoverage = coverage
            }
        ]
    };

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);
}
