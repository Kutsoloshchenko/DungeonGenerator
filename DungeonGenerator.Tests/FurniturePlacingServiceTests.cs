using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>Furniture on the saved houses, and the single rules on made-up rooms.</summary>
public class FurniturePlacingServiceTests
{
    private const int Seeds = 4;

    private static readonly Dictionary<string, ObjectRules> Shipped = RuleLoader.LoadObjects(RulesFolder.Shipped);

    /// <summary>Every room and hallway of the houses with its furniture, for a few seeds.</summary>
    private static readonly Lazy<List<Place>> Places = new(() =>
        (from seed in Enumerable.Range(1, Seeds)
         from house in TestHouse.LoadAll()
         from place in PlaceFurniture(house, seed)
         select place).ToList());

    /// <summary>A room or hallway of a house.</summary>
    /// <param name="Squares">Every square of it.</param>
    /// <param name="Warnings">The ones about this room.</param>
    private sealed record Place(
        string Name, HashSet<Point> Squares, List<PlannedStairs> Stairs, List<PlannedConnection> Doors, List<PlannedObject> Windows,
        List<PlannedObject> Objects, List<ObjectEntry> Entries, IntRange Fullness, List<string> Warnings)
    {
        public HashSet<Point> StairSquares => [.. Stairs.SelectMany(end => end.Squares)];

        public HashSet<Point> Blocked =>
            [.. Objects.Where(placed => Shipped[placed.Item].BlocksMovement).SelectMany(placed => placed.Squares)];

        /// <summary>What stands on the floor.</summary>
        public HashSet<Point> Covered => GetSquares(hangsOnWall: false).ToHashSet();

        /// <summary>Where people can walk without crossing stairs.</summary>
        public HashSet<Point> Open => [.. Squares.Except(Blocked).Except(StairSquares)];

        public List<Point> GetSquares(bool hangsOnWall) =>
            Objects.Where(placed => Shipped[placed.Item].HangsOnWall == hangsOnWall).SelectMany(placed => placed.Squares).ToList();

        public HashSet<Point> GetDoors(bool isSecret) =>
            [.. Doors.Where(door => door.Door == "secret_door" == isSecret).SelectMany(door => door.Squares)];

        /// <summary>The wall is where the room ends.</summary>
        public bool IsWall(Point square) => !Squares.Contains(square);
    }

    private static List<Place> PlaceFurniture(TestHouse house, long seed)
    {
        (string name, TypeRules rules, MapPlan plan) = house;

        // Without this, a room that is skipped would keep what is saved in the house.
        ClearFurniture(plan);
        FurniturePlacingService service = new(seed, rules, Shipped, plan);
        service.PlaceFurniture();

        return
        [
            .. from room in plan.Rooms
               let rule = rules.GetRoom(room.Purpose)
               select new Place($"{name}, seed {seed}, {room.Name}", room.Squares, GetStairs(room.Floor, room.Squares),
                   room.Connections, room.Windows, TestRooms.GetFurniture(room.Objects), GetFurniture(rule.Objects), rule.Fullness,
                   service.Warnings.Where(warning => warning.StartsWith($"{room.Name} on floor {room.Floor} ")).ToList()),
            .. from hallway in plan.Hallways
               select new Place($"{name}, seed {seed}, {hallway.Name}", hallway.Squares,
                   GetStairs(hallway.Floor, hallway.Squares), hallway.Connections, hallway.Windows, TestRooms.GetFurniture(hallway.Objects),
                   GetFurniture(rules.Hallway.Objects), rules.Hallway.Fullness, [])
        ];

        List<PlannedStairs> GetStairs(int floor, HashSet<Point> squares) =>
            plan.Stairs.Where(end => end.Floor == floor && squares.Overlaps(end.Squares)).ToList();

        static List<ObjectEntry> GetFurniture(List<ObjectEntry> entries) =>
            entries.Where(entry => Shipped[entry.Choices[0].Item].Layer is ObjectLayer.Furniture or ObjectLayer.WallItems).ToList();
    }

    private static void ClearFurniture(MapPlan plan)
    {
        plan.Rooms.ForEach(room => room.Objects = []);
        plan.Hallways.ForEach(hallway => hallway.Objects = []);
    }

    [Fact]
    public void Objects_are_in_the_room_and_never_on_top_of_each_other() => Assert.All(Places.Value, place =>
        Assert.All([true, false], hangsOnWall =>
        {
            List<Point> squares = place.GetSquares(hangsOnWall);
            Assert.Empty(squares.Except(place.Squares));
            Assert.Equal(squares.Count, squares.Distinct().Count());
        }));

    [Fact]
    public void Furniture_stands_at_walls_also_below_windows_and_things_that_hang_there()
    {
        Assert.Contains(Places.Value, place => place.Covered.Any(square => GetBeside(square).Any(place.IsWall)));
        Assert.Contains(Places.Value, place => place.Covered.Overlaps(place.GetSquares(hangsOnWall: true)));
        Assert.Contains(Places.Value, place => place.Covered.Overlaps(place.Windows.SelectMany(window => window.Squares)));
    }

    [Fact]
    public void Objects_have_the_right_size_and_shape() => Assert.All(Places.Value, place =>
        Assert.All(place.Objects, placed =>
        {
            Size size = SquareGeometry.GetBounds([.. placed.Squares]).Size;
            Assert.Equal(placed.Squares.Count, size.Width * size.Height);

            if (Shipped[placed.Item].FixedSize is { } known)
            {
                Assert.True(size == known || size == new Size(known.Height, known.Width), $"{place.Name}, {placed.Item}");
            }
            else
            {
                Assert.Contains(place.Entries, entry => TestRooms.GetItems(entry).Contains(placed.Item)
                    && placed.Squares.Count >= entry.Size.Min && placed.Squares.Count <= entry.Size.Max);
            }
        }));

    [Fact]
    public void The_way_to_doors_and_stairs_stays_free() => Assert.All(Places.Value, place =>
    {
        HashSet<Point> all = [.. place.Objects.SelectMany(placed => placed.Squares)];

        Assert.False(all.Overlaps(place.GetDoors(isSecret: false)), place.Name);
        Assert.False(all.Overlaps(place.StairSquares), place.Name);
        Assert.False(place.Covered.Overlaps(place.Stairs.SelectMany(end => end.InFront)), place.Name);
        Assert.False(place.Blocked.Overlaps(place.GetDoors(isSecret: true)), place.Name);
        Assert.All(place.Stairs, end => Assert.Contains(
            end.Squares.SelectMany(GetBeside), square => place.Open.Contains(square) && !place.Covered.Contains(square)));
    });

    [Fact]
    public void All_open_squares_are_connected_and_every_object_has_one_beside_it() => Assert.All(Places.Value, place =>
    {
        Assert.True(SquareGeometry.GetPieces(place.Open).Count == 1, place.Name);
        Assert.All(place.Objects.Where(placed => !Shipped[placed.Item].HangsOnWall), placed =>
            Assert.Contains(placed.Squares.SelectMany(GetBeside).Except(placed.Squares), place.Open.Contains));
    });

    [Fact]
    public void An_open_front_stays_open_and_is_away_from_a_wall() => Assert.All(Places.Value, place =>
        Assert.All(place.Objects.Where(placed => Shipped[placed.Item].HasOpenFront), placed =>
        {
            List<Size> backs = SquareGeometry.Directions.Where(step => GetSide(step).TrueForAll(place.IsWall)).ToList();
            int longest = backs.Select(step => GetSide(step).Count).DefaultIfEmpty().Max();
            bool isAtWall = placed.Squares.SelectMany(GetBeside).Any(place.IsWall);

            Assert.Contains(SquareGeometry.Directions, back =>
                GetSide(Size.Empty - back).TrueForAll(place.Open.Contains)
                && (backs.Count > 0
                    ? backs.Contains(back) && GetSide(back).Count == longest
                    : !isAtWall || GetSide(back).Exists(place.IsWall)));

            List<Point> GetSide(Size step) => placed.Squares.Select(square => square + step).Except(placed.Squares).ToList();
        }));

    [Fact]
    public void Nothing_blocks_the_wall_squares_beside_a_door() => Assert.All(Places.Value, place =>
    {
        IEnumerable<Point> beside = place.Doors.Where(door => Shipped[door.Door].KeepsSidesOpen)
            .SelectMany(door => door.Squares).SelectMany(GetBeside).Where(square => GetBeside(square).Any(place.IsWall));
        Assert.Empty(place.Blocked.Intersect(beside));
    });

    /// <summary>The short end of a long object in a corner is at a wall too, but its front is still along its long side.</summary>
    [Fact]
    public void A_long_object_in_a_corner_has_its_long_side_as_its_front()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["shelf"] = new()
            {
                Layer = ObjectLayer.Furniture, FixedSize = new(1, 3), BlocksMovement = true, HasOpenFront = true,
                Likes = { ["wall"] = 100, ["corner"] = 1 }
            },
            ["box"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), BlocksMovement = true, Likes = { ["shelf"] = 1 } }
        };

        // The box can only be right beside the shelf at its other end.
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, MakeEntry(["shelf"]), MakeEntry(["box"])), result =>
        {
            List<Point> both = result.Objects.SelectMany(placed => placed.Squares).ToList();
            Assert.Contains(result.Objects[0].Squares, square => square.X is 0 or 4 && square.Y is 0 or 4);
            Assert.Contains(result.Objects[0].Squares, GetBeside(result.Objects[1].Squares[0]).Contains);
            Assert.True(both.TrueForAll(square => square.X == both[0].X) || both.TrueForAll(square => square.Y == both[0].Y));
        });
    }

    [Fact]
    public void Two_objects_of_the_same_kind_never_touch_unless_they_are_always_1x1() => Assert.All(Places.Value, place =>
        Assert.All(place.Objects.Where(placed => Shipped[placed.Item].FixedSize != new Size(1, 1)), placed =>
            Assert.DoesNotContain(place.Objects.Where(other => other != placed && other.Item == placed.Item),
                other => other.Squares.SelectMany(GetBeside).Intersect(placed.Squares).Any())));

    [Fact]
    public void Things_on_a_wall_are_never_in_a_corner_or_at_a_window() => Assert.All(Places.Value, place =>
    {
        List<Point> windows = place.Windows.SelectMany(window => window.Squares).ToList();

        Assert.All(place.Objects.Where(placed => Shipped[placed.Item].HangsOnWall), placed =>
        {
            Assert.Contains(SquareGeometry.Directions, step => placed.Squares.TrueForAll(square => place.IsWall(square + step)));
            Assert.Empty(placed.Squares.Intersect(windows));
            Assert.All(placed.Squares, square =>
            {
                List<Point> walls = GetBeside(square).Where(place.IsWall).ToList();
                Assert.True(walls.TrueForAll(wall => wall.X == square.X) || walls.TrueForAll(wall => wall.Y == square.Y), place.Name);
            });
        });
    });

    [Fact]
    public void Counts_stay_in_their_range_or_give_a_warning() => Assert.All(Places.Value, place =>
    {
        int missing = 0;

        // A room can have two entries for the same objects, such as a large and a small table.
        foreach (var entries in place.Entries.GroupBy(entry => string.Join(" or ", TestRooms.GetItems(entry))))
        {
            int count = place.Objects.Count(placed => TestRooms.GetItems(entries.First()).Contains(placed.Item));
            Assert.True(count <= entries.Sum(entry => (long)(entry.Count.Max ?? int.MaxValue)), $"{place.Name}, {entries.Key}");

            if (count < entries.Sum(entry => entry.Count.Min ?? 0))
            {
                missing++;
                Assert.Contains(place.Warnings, warning => warning.Contains($" {entries.Key},"));
            }
        }

        Assert.Equal(missing, place.Warnings.Count);
    });

    /// <summary>Hallways have no required objects, so they never pass it.</summary>
    [Fact]
    public void Only_required_objects_can_pass_the_fullness() => Assert.All(Places.Value, place =>
    {
        // The children of required objects count as required.
        int required = place.Entries.Sum(entry =>
            (entry.Count.Min ?? 0) * (1 + entry.Choices.Max(choice => choice.Children.Sum(child => child.Count.Max ?? child.Count.Min ?? 0))));
        int covered = place.Objects.Sum(placed => placed.Squares.Count);

        Assert.True(place.Objects.Count <= required || covered * 100 <= place.Fullness.Max * place.Squares.Count, place.Name);
    });

    [Fact]
    public void A_bedside_table_touches_a_bed()
    {
        Assert.Contains(Places.Value, place => place.Objects.Exists(placed => placed.Item == "bedside_surface"));
        Assert.All(Places.Value, place => Assert.All(place.Objects.Where(placed => placed.Item == "bedside_surface"), table =>
            Assert.Contains(place.Objects, placed => placed.Item is "single_sleeping_spot" or "double_sleeping_spot"
                && placed.Squares.Intersect(GetBeside(table.Squares[0])).Any())));
    }

    [Fact]
    public void The_same_seed_gives_the_same_furniture()
    {
        Assert.Equal(GetObjects(1), GetObjects(1));
        Assert.NotEqual(GetObjects(1), GetObjects(2));

        static string GetObjects(long seed) => JsonConvert.SerializeObject(TestHouse.LoadAll()
            .SelectMany(house => PlaceFurniture(house, seed)).Select(place => place.Objects));
    }

    [Fact]
    public void Nothing_else_in_the_plan_changes() => Assert.All(TestHouse.LoadAll(), house =>
    {
        string before = GetPlanWithoutFurniture();
        PlaceFurniture(house, 1);
        Assert.Equal(before, GetPlanWithoutFurniture());

        string GetPlanWithoutFurniture()
        {
            ClearFurniture(house.Plan);
            return JsonConvert.SerializeObject(house.Plan);
        }
    });

    [Fact]
    public void Wall_counts_for_each_square() => Assert.All(PlaceOne(new() { FixedSize = new(1, 2), Likes = { ["wall"] = 1 } }),
        squares => Assert.Equal(2, squares.Count(IsAtWall)));

    [Fact]
    public void Touches_wall_counts_once()
    {
        List<int> counts = PlaceOne(new() { FixedSize = new(1, 2), Likes = { ["touches_wall"] = 1 } })
            .Select(squares => squares.Count(IsAtWall)).ToList();

        // Some stand along the wall, and some with only one end at it.
        Assert.Equal([1, 2], counts.Distinct().Order());
    }

    [Fact]
    public void Back_to_wall_needs_a_longest_side_at_a_wall() => Assert.All(
        PlaceOne(new() { FixedSize = new(1, 3), Likes = { ["back_to_wall"] = 1 } }),
        squares => Assert.Contains(SquareGeometry.Directions, step => squares.TrueForAll(square => IsOutside(square + step))));

    [Theory]
    [InlineData("work_spot", 4, 2, 2)]
    [InlineData("hearth", 3, 1, 3)]
    public void A_large_work_spot_or_hearth_has_its_back_at_a_wall(string item, int size, int shortSide, int longSide)
    {
        ObjectEntry entry = new() { Item = item, Count = new() { Min = 1, Max = 1 }, Size = new() { Min = size, Max = size } };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 6, 6)), Shipped, entry), result =>
        {
            List<Point> squares = Assert.Single(result.Objects).Squares;
            Rectangle bounds = SquareGeometry.GetBounds([.. squares]);
            Assert.Equal((shortSide, longSide), (Math.Min(bounds.Width, bounds.Height), Math.Max(bounds.Width, bounds.Height)));
            Assert.Equal(longSide, squares.Count(square => square.X is 0 or 5 || square.Y is 0 or 5));
        });
    }

    [Fact]
    public void Corner_counts_where_two_walls_meet() => Assert.All(PlaceOne(new() { FixedSize = new(1, 1), Likes = { ["corner"] = 1 } }),
        squares => Assert.True(squares[0].X is 0 or 4 && squares[0].Y is 0 or 4));

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public void Window_counts_below_it(int points, bool isAtWindow) => Assert.All(
        PlaceOne(new() { FixedSize = new(1, 1), Likes = { ["window"] = points } }, new PlannedObject { Squares = [new(2, 0)] }),
        squares => Assert.Equal(isAtWindow, squares[0] == new Point(2, 0)));

    /// <summary>
    /// The first object is always at the left end of a room that is one square wide. The second one likes it with 4 points,
    /// so it stands right beside it, unless it gets more points at the window.
    /// </summary>
    [Theory]
    [InlineData(2, 3, 2)] // 3 for the window and half of 4 is more than 4.
    [InlineData(2, 1, 1)] // 1 for the window and half of 4 is less than 4.
    [InlineData(3, 3, 1)] // Too far away for any points, so the window is not enough.
    public void An_object_counts_half_with_one_square_in_between(int windowDistance, int windowPoints, int expectedDistance)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["first"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["corner"] = 1 } },
            ["second"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["first"] = 4, ["window"] = windowPoints } }
        };

        // The door keeps the other end empty.
        objects["door"] = new();
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 7, 1));
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(6, 0)] });
        room.Windows.Add(new PlannedObject { Squares = [new(windowDistance, 0)] });

        Assert.All(PlaceInRoom(room, objects, MakeEntry(["first"]), MakeEntry(["second"])), result =>
            Assert.Equal([new(0, 0), new(expectedDistance, 0)], result.Objects.Select(placed => placed.Squares[0])));
    }

    /// <summary>The middle of an L-shape is the one of its largest rectangle, here the left part.</summary>
    [Theory]
    [InlineData(1, 7, 7, false, new[] { 3 }, new[] { 3 })]
    [InlineData(1, 6, 7, false, new[] { 2, 3 }, new[] { 3 })] // Two columns are as close.
    [InlineData(2, 6, 7, false, new[] { 2 }, new[] { 2, 3 })]
    [InlineData(1, 5, 9, true, new[] { 2 }, new[] { 4 })]
    public void Furniture_that_likes_the_middle_stands_in_the_middle(
        int size, int width, int height, bool isLShape, int[] x, int[] y)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["statue"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(size, size), Likes = { ["middle"] = 1 } }
        };
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, width, height));

        if (isLShape)
        {
            room.Squares = SquareGeometry.GetSquares([new(0, 0, width, height), new(width, 0, 4, 3)]);
            room.WallSquares = SquareGeometry.GetWallSquares(room.Squares);
        }

        List<Point> places = PlaceInRoom(room, objects, MakeEntry(["statue"]))
            .Select(result => Assert.Single(result.Objects).Squares[0]).ToList();

        Assert.Equal(x, places.Select(square => square.X).Distinct().Order());
        Assert.Equal(y, places.Select(square => square.Y).Distinct().Order());
    }

    [Fact]
    public void A_dislike_for_the_middle_is_ignored()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["statue"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["middle"] = -5 } }
        };

        Assert.Contains(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 3)), objects, MakeEntry(["statue"])),
            result => result.Objects[0].Squares[0] == new Point(1, 1));
    }

    [Fact]
    public void A_second_chair_is_not_right_beside_the_first()
    {
        ObjectEntry table = MakeEntry(["standing_surface"]);
        table.Size = new IntRange { Min = 2, Max = 2 };
        ObjectEntry chairs = MakeEntry(["single_sitting_spot"]);
        chairs.Count = new IntRange { Min = 2, Max = 2 };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), Shipped, table, chairs), result =>
        {
            List<Point> spots = result.Objects.Skip(1).Select(placed => placed.Squares[0]).ToList();
            Assert.All(spots, spot => Assert.True(GetBeside(spot).Intersect(result.Objects[0].Squares).Any()));
            Assert.DoesNotContain(spots[0], GetBeside(spots[1]));
        });
    }

    /// <summary>The table has 4 squares, and the benches can only stand along it.</summary>
    [Theory]
    [InlineData(1, 3, new[] { 1, 2, 3 })]
    [InlineData(2, null, new[] { 2 })] // No Max is the same as the Min.
    public void Children_stand_fully_beside_their_parent_and_within_their_count(int min, int? max, int[] expected)
    {
        ObjectEntry table = new()
        {
            Item = "standing_surface", Count = new IntRange { Min = 1, Max = 1 }, Size = new IntRange { Min = 4, Max = 4 },
            Children = [new() { Item = "double_sitting_spot", Count = new IntRange { Min = min, Max = max } }]
        };

        List<List<PlannedObject>> rooms = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 10, 10)), Shipped, table)
            .Select(result => result.Objects).ToList();

        Assert.All(rooms, placed => Assert.All(placed.Skip(1).SelectMany(bench => bench.Squares), square =>
            Assert.Contains(square, placed[0].Squares.SelectMany(GetBeside))));
        Assert.Equal(expected, rooms.Select(placed => placed.Count - 1).Distinct().Order());
    }

    /// <summary>The optional table takes 2 squares, and has one required chair and up to 3 more.</summary>
    [Theory]
    [InlineData(8, 0)] // 2 of the 25 squares are not enough for the table and its chair.
    [InlineData(12, 2)]
    [InlineData(16, 3)]
    public void Children_of_optional_objects_stay_within_the_fullness(int fullness, int mostObjects)
    {
        ObjectEntry table = new()
        {
            Item = "standing_surface", Count = new IntRange { Max = 1 }, Weight = 1, Size = new IntRange { Min = 2, Max = 2 },
            Children = [new() { Item = "single_sitting_spot", Count = new IntRange { Min = 1, Max = 4 } }]
        };

        List<int> counts = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), Shipped, new IntRange { Min = fullness, Max = fullness }, table)
            .Select(result => result.Objects.Count).ToList();

        Assert.Equal((Math.Min(mostObjects, 2), mostObjects), (counts.Min(), counts.Max()));
    }

    [Fact]
    public void Each_kind_of_an_entry_has_its_own_weight_and_children()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["bed"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(2, 2) },
            ["mat"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 2) },
            ["box"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) },
            ["lamp"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };
        ObjectEntry entry = MakeEntry([]);
        entry.AnyOf =
        [
            new() { Item = "bed", Weight = 4, Children = [new() { Item = "box", Count = new IntRange { Min = 2 } }] },
            new() { Item = "mat", Children = [new() { Item = "lamp", Count = new IntRange { Min = 1 } }] }
        ];

        List<string> rooms = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 6, 6)), objects, entry)
            .Select(result => string.Join(" ", result.Objects.Select(placed => placed.Item))).ToList();

        Assert.Equal(["bed box box", "mat lamp"], rooms.Distinct().Order());
        Assert.InRange(rooms.Count(room => room == "bed box box"), 32, 48);
    }

    /// <summary>
    /// 6 of the 25 squares can be covered. The pole would take all of them, but is too long for the room. So the box is
    /// always used, and has to leave 3 squares for its stools, also if the pole was rolled first.
    /// </summary>
    [Fact]
    public void Squares_are_kept_for_the_children_of_the_kind_that_is_placed()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["pole"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 6) },
            ["box"] = new() { Layer = ObjectLayer.Furniture, Likes = { ["wall"] = -1 } },
            ["stool"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };
        ObjectEntry entry = new()
        {
            AnyOf = [new() { Item = "pole" }, new() { Item = "box", Children = [new() { Item = "stool", Count = new IntRange { Min = 3 } }] }],
            Count = new IntRange { Max = 1 }, Weight = 1, Size = new IntRange { Min = 1, Max = 6 }
        };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 24, Max = 24 }, entry), result =>
        {
            Assert.Equal(["box", "stool", "stool", "stool"], result.Objects.Select(placed => placed.Item));
            Assert.InRange(result.Objects[0].Squares.Count, 1, 3);
        });
    }

    /// <summary>8 of the 25 squares can be covered. The table takes 4, and its 2 stools come last.</summary>
    [Fact]
    public void Squares_are_kept_for_required_children_that_come_later()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["table"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(2, 2) },
            ["crate"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) },
            ["stool"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };
        ObjectEntry table = new()
        {
            Item = "table", Count = new IntRange { Max = 1 }, Weight = 1,
            Children =
            [
                new() { Item = "crate", Count = new IntRange { Max = 4 } },
                new() { Item = "stool", Count = new IntRange { Min = 2 } }
            ]
        };

        List<List<PlannedObject>> rooms = PlaceInRoom(
                TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 32, Max = 32 }, table)
            .Select(result => result.Objects).ToList();

        Assert.All(rooms, placed => Assert.Equal(2, placed.Count(item => item.Item == "stool")));
        Assert.Equal(2, rooms.Max(placed => placed.Count(item => item.Item == "crate")));
    }

    /// <summary>Two squares, and one of them has to stay open.</summary>
    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public void Only_required_children_without_a_place_give_a_warning(int min, bool hasWarning)
    {
        ObjectEntry table = new()
        {
            Item = "standing_surface", Count = new IntRange { Min = 1, Max = 1 },
            Children = [new() { Item = "single_sitting_spot", Count = new IntRange { Min = min, Max = 2 } }]
        };

        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 2, 1)), Shipped, table), result => Assert.Equal(
            hasWarning
                ? ["Den1 on floor 0 has a standing_surface with 0 instead of 2 single_sitting_spot, because there is no place for more."]
                : [],
            result.Warnings));
    }

    [Fact]
    public void A_required_object_gets_smaller_before_another_one_is_used()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["bed"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(3, 3), BlocksMovement = true },
            ["box"] = new() { Layer = ObjectLayer.Furniture, BlocksMovement = true }
        };
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 2, 2));

        // Only 1 and 2 squares fit without closing the room, and the bed never does.
        ObjectEntry entry = MakeEntry(["bed", "box"]);
        entry.Size = new IntRange { Min = 1, Max = 4 };
        List<(List<PlannedObject> Objects, List<string> Warnings)> results = PlaceInRoom(room, objects, entry);
        Assert.All(results, result => Assert.Equal(("box", 0), (Assert.Single(result.Objects).Item, result.Warnings.Count)));
        Assert.Equal([1, 2], results.Select(result => result.Objects[0].Squares.Count).Distinct().Order());

        Assert.All(PlaceInRoom(room, objects, MakeEntry(["bed"])), result =>
        {
            Assert.Empty(result.Objects);
            Assert.Contains("bed", Assert.Single(result.Warnings));
        });
    }

    [Fact]
    public void A_room_is_filled_by_weight_until_it_is_full_enough()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["often"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) },
            ["rare"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) },
            ["never"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) },
            ["clutter"] = new() { Layer = ObjectLayer.Clutter }
        };
        ObjectEntry[] entries =
        [
            new() { Item = "often", Weight = 9 }, new() { Item = "rare", Weight = 1 },
            new() { Item = "never" }, new() { Item = "clutter", Weight = 100 }
        ];

        // 40% of the 25 squares.
        List<List<PlannedObject>> rooms = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 40, Max = 40 }, entries)
            .Select(result => result.Objects).ToList();

        Assert.All(rooms, placed => Assert.Equal(10, placed.Count));
        List<string> items = rooms.SelectMany(placed => placed).Select(placed => placed.Item).ToList();
        Assert.Equal(["often", "rare"], items.Distinct().Order());
        Assert.InRange(items.Count(item => item == "often"), 420, 480);
    }

    [Fact]
    public void The_fullness_is_rolled_from_what_the_required_objects_cover()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["large"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(3, 3) },
            ["small"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };

        // The large one covers 36% of the 25 squares, so the fullness is from 36% to 60%.
        List<int> covered = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 0, Max = 60 },
                MakeEntry(["large"]), new ObjectEntry { Item = "small", Weight = 1 })
            .Select(result => result.Objects.Sum(placed => placed.Squares.Count)).ToList();

        Assert.Equal((9, 15), (covered.Min(), covered.Max()));

        // About 8 of the 50. If it was rolled from 0%, it would be about 33.
        Assert.InRange(covered.Count(squares => squares == 9), 1, 18);
    }

    [Fact]
    public void The_last_square_is_filled_with_something_small_enough()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["bed"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(2, 2) },
            ["bench"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 2) },
            ["table"] = new() { Layer = ObjectLayer.Furniture },
            ["chair"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };
        IntRange size = new() { Min = 2, Max = 4 };

        // 20% of the 25 squares is 5, and the bed takes 4 of them.
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 20, Max = 20 },
                MakeEntry(["bed"]), new ObjectEntry { AnyOf = [new() { Item = "bench" }, new() { Item = "table" }], Size = size, Weight = 100 },
                new ObjectEntry { AnyOf = [new() { Item = "bench" }, new() { Item = "table" }, new() { Item = "chair" }], Size = size, Weight = 1 }),
            result => Assert.Equal(["bed", "chair"], result.Objects.Select(placed => placed.Item)));
    }

    [Fact]
    public void A_size_is_rolled_from_what_fits_the_squares_that_are_left()
    {
        Dictionary<string, ObjectRules> objects = new() { ["box"] = new() { Layer = ObjectLayer.Furniture } };

        // 12% of the 25 squares is 3.
        List<List<int>> rooms = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 12, Max = 12 },
                new ObjectEntry { Item = "box", Size = new IntRange { Min = 1, Max = 9 }, Weight = 1 })
            .Select(result => result.Objects.Select(placed => placed.Squares.Count).ToList()).ToList();

        Assert.All(rooms, sizes => Assert.Equal(3, sizes.Sum()));
        Assert.Equal([1, 2, 3], rooms.Select(sizes => sizes[0]).Distinct().Order());
    }

    [Fact]
    public void Fixed_sizes_are_turned_if_needed()
    {
        ObjectRules bench = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 2) };

        // One room is one square high, the other one is one square wide.
        Assert.All([new Rectangle(0, 0, 5, 1), new Rectangle(0, 0, 1, 5)], bounds =>
            Assert.All(PlaceInRoom(TestRooms.MakeRoom(bounds), new() { ["bench"] = bench }, MakeEntry(["bench"])),
                result => Assert.Equal(2, Assert.Single(result.Objects).Squares.Count)));
    }

    /// <summary>The first object is in a corner. The second one dislikes it with 4 points, and the walls as well.</summary>
    [Theory]
    [InlineData(-3, true)] // Half of 4 is less than 3, so it is in the middle.
    [InlineData(-1, false)] // Half of 4 is more than 1, so it is at a wall further away.
    public void A_diagonal_square_counts_half(int wallPoints, bool isDiagonal)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["first"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["corner"] = 1 } },
            ["second"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), Likes = { ["first"] = -4, ["wall"] = wallPoints } }
        };

        // The middle of this room is diagonal to every corner.
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 3)), objects, MakeEntry(["first"]), MakeEntry(["second"])), result =>
            Assert.Equal(isDiagonal, result.Objects[1].Squares[0] == new Point(1, 1)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_door_that_looks_like_a_wall_counts_as_one(bool looksLikeWall)
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["door"] = new() { LooksLikeWall = looksLikeWall },
            ["banner"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), HangsOnWall = true }
        };

        // The left and right squares are corners, and the one in the middle has a door.
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 3, 1));
        room.Connections.Add(new PlannedConnection { Door = "door", Squares = [new(1, 0)] });

        Assert.All(PlaceInRoom(room, objects, MakeEntry(["banner"])), result =>
            Assert.Equal(looksLikeWall ? [new(1, 0)] : [], result.Objects.SelectMany(placed => placed.Squares)));
    }

    [Fact]
    public void One_square_beside_a_ladder_stays_empty_in_a_full_room()
    {
        Dictionary<string, ObjectRules> objects = new() { ["mat"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) } };
        PlannedStairs ladder = new() { Item = "ladder_up", Squares = [new(0, 0)] };
        MapPlan plan = new() { Rooms = [TestRooms.MakeRoom(new(0, 0, 3, 3))], Stairs = [ladder] };

        Assert.All(PlaceInPlan(plan, objects, new IntRange { Min = 100, Max = 100 }, new ObjectEntry { Item = "mat", Weight = 1 }), result =>
        {
            // Everything else is covered, apart from the ladder itself.
            List<Point> covered = result.Objects[0].SelectMany(placed => placed.Squares).ToList();
            Assert.Equal(7, covered.Count);
            Assert.DoesNotContain(new Point(0, 0), covered);
            Assert.Single(GetBeside(new(0, 0)).Where(square => square.X >= 0 && square.Y >= 0).Except(covered));
        });
    }

    [Fact]
    public void An_object_needs_an_open_square_beside_it()
    {
        Dictionary<string, ObjectRules> objects = new() { ["rug"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(2, 2) } };

        // It would cover the whole floor of the smaller room.
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 2, 2)), objects, MakeEntry(["rug"])), result => Assert.Empty(result.Objects));
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 3, 2)), objects, MakeEntry(["rug"])), result => Assert.Single(result.Objects));
    }

    [Fact]
    public void Each_hallway_gets_furniture_with_its_own_random_numbers()
    {
        Dictionary<string, ObjectRules> objects = new() { ["thing"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) } };
        HashSet<Point> squares = SquareGeometry.GetSquares([new(1, 1, 5, 5)]);
        HashSet<Point> walls = SquareGeometry.GetWallSquares(squares);
        MapPlan plan = new()
        {
            Hallways =
            [
                new PlannedCorridor { Squares = squares, WallSquares = walls },
                new PlannedCorridor { Squares = squares, WallSquares = walls }
            ]
        };

        // With the same numbers, the thing would always be in the same place in both.
        int same = PlaceInPlan(plan, objects, new IntRange(), MakeEntry(["thing"])).Count(result =>
            Assert.Single(result.Objects[0]).Squares[0] == Assert.Single(result.Objects[1]).Squares[0]);
        Assert.InRange(same, 0, 10);
    }

    [Fact]
    public void A_warning_names_the_room_and_what_is_missing()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["box"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), BlocksMovement = true },
            ["barrel"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1), BlocksMovement = true }
        };
        ObjectEntry entry = MakeEntry(["box", "barrel"]);
        entry.Count = new IntRange { Min = 3, Max = 3 };

        // Two squares, and one of them has to stay open.
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 2, 1));
        room.Floor = 2;

        Assert.All(PlaceInRoom(room, objects, entry), result => Assert.Equal(
            ["Den1 on floor 2 has 1 instead of 3 box or barrel, because there is no place for more."], result.Warnings));
    }

    [Fact]
    public void An_entry_without_a_place_does_not_end_the_room()
    {
        Dictionary<string, ObjectRules> objects = new()
        {
            ["pole"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 6) },
            ["stool"] = new() { Layer = ObjectLayer.Furniture, FixedSize = new(1, 1) }
        };

        // 40% of the 25 squares is 10. The pole is too long for the room.
        Assert.All(PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 5, 5)), objects, new IntRange { Min = 40, Max = 40 },
                new ObjectEntry { Item = "pole", Weight = 100 }, new ObjectEntry { Item = "stool", Weight = 1 }),
            result => Assert.Equal(10, result.Objects.Count(placed => placed.Item == "stool")));
    }

    [Fact]
    public void An_optional_object_gets_smaller_if_it_does_not_fit()
    {
        Dictionary<string, ObjectRules> objects = new() { ["box"] = new() { Layer = ObjectLayer.Furniture, BlocksMovement = true } };

        // A box of 3 or 4 squares would close this room.
        List<int> sizes = PlaceInRoom(TestRooms.MakeRoom(new(0, 0, 2, 2)), objects, new IntRange { Min = 100, Max = 100 },
                new ObjectEntry { Item = "box", Size = new IntRange { Min = 1, Max = 4 }, Weight = 1 })
            .Select(result => result.Objects.FirstOrDefault()?.Squares.Count ?? 0).ToList();

        Assert.Equal([1, 2], sizes.Distinct().Order());
    }

    /// <summary>Places one object in a room with 5x5 squares, with 50 seeds.</summary>
    /// <returns>Its squares for each seed.</returns>
    private static List<List<Point>> PlaceOne(ObjectRules rule, params PlannedObject[] windows)
    {
        rule.Layer = ObjectLayer.Furniture;
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 5, 5));
        room.Windows.AddRange(windows);

        return PlaceInRoom(room, new() { ["thing"] = rule }, MakeEntry(["thing"]))
            .Select(result => Assert.Single(result.Objects).Squares).ToList();
    }

    /// <summary>For the rooms of <see cref="PlaceOne"/>.</summary>
    private static bool IsAtWall(Point square) => square.X is 0 or 4 || square.Y is 0 or 4;

    private static bool IsOutside(Point square) => square.X is < 0 or > 4 || square.Y is < 0 or > 4;

    private static ObjectEntry MakeEntry(List<string> anyOf) => new()
    {
        AnyOf = anyOf.Select(item => new ObjectChoice { Item = item }).ToList(), Count = new IntRange { Min = 1, Max = 1 }
    };


    private static List<(List<PlannedObject> Objects, List<string> Warnings)> PlaceInRoom(
        PlannedRoom room, Dictionary<string, ObjectRules> objects, params ObjectEntry[] entries) =>
        PlaceInRoom(room, objects, new IntRange(), entries);

    /// <summary>Fills a room with 50 seeds.</summary>
    private static List<(List<PlannedObject> Objects, List<string> Warnings)> PlaceInRoom(
        PlannedRoom room, Dictionary<string, ObjectRules> objects, IntRange fullness, params ObjectEntry[] entries) =>
        PlaceInPlan(new MapPlan { Rooms = [room] }, objects, fullness, entries)
            .Select(result => (result.Objects[0], result.Warnings)).ToList();

    /// <summary>Fills every room and hallway in the same way, with 50 seeds.</summary>
    /// <returns>The furniture of each room, and then of each hallway.</returns>
    private static List<(List<List<PlannedObject>> Objects, List<string> Warnings)> PlaceInPlan(
        MapPlan plan, Dictionary<string, ObjectRules> objects, IntRange fullness, params ObjectEntry[] entries)
    {
        TypeRules rules = new()
        {
            Rooms = [new RoomRules { Purpose = "Den", Objects = [.. entries], Fullness = fullness }],
            Hallway = new() { Objects = [.. entries], Fullness = fullness }
        };

        return Enumerable.Range(1, 50).Select(seed =>
        {
            FurniturePlacingService service = new(seed, rules, objects, plan);
            service.PlaceFurniture();
            List<List<PlannedObject>> placed =
                [.. plan.Rooms.Select(room => TestRooms.GetFurniture(room.Objects)), .. plan.Hallways.Select(hallway => TestRooms.GetFurniture(hallway.Objects))];
            return (placed, service.Warnings);
        }).ToList();
    }

    private static IEnumerable<Point> GetBeside(Point square) => SquareGeometry.Directions.Select(step => square + step);
}
