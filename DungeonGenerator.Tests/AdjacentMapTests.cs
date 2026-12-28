using System.Drawing;
using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>
/// Whole maps where every floor is Adjacent, planned with <see cref="SmallestFirstPlanner"/>. The type and the
/// connection type are always set. Everything else can be rolled from the seed.
/// </summary>
public class AdjacentMapTests
{
    private const int Seeds = 1000;

    /// <summary>Maps with a size from the generator. They are planned once, and every test looks at all of them.</summary>
    private static readonly Lazy<List<Map>> Maps = new(() => PlanAll(Seeds, MakeVaried));

    /// <summary>A map, and what it was made from. The settings are the resolved ones.</summary>
    private sealed record Map(long Seed, GenerationSettings Settings, TypeRules Rules, MapPlan Plan, List<string> Warnings)
    {
        public IEnumerable<int> Floors => Enumerable.Range(Plan.BottomFloor, Plan.TopFloor - Plan.BottomFloor + 1);

        public List<PlannedRoom> GetRooms(int floor) => Plan.Rooms.Where(room => room.Floor == floor).ToList();

        public List<PlannedRoom> GetNormalRooms(int floor) => GetRooms(floor).Where(room => !room.IsSecret).ToList();

        public List<PlannedCorridor> GetHallways(int floor) => Plan.Hallways.Where(hallway => hallway.Floor == floor).ToList();

        public List<Point> GetStairs(int floor) =>
            Plan.Stairs.Where(stairs => stairs.Floor == floor).SelectMany(stairs => stairs.Squares).ToList();

        /// <summary>Whether a route can lead through a room. It can also begin in the only normal room of a floor.</summary>
        public bool IsOpen(PlannedRoom room) => !room.IsSecret
            && (Rules.GetRoom(room.Purpose).PassThrough || GetNormalRooms(room.Floor).Count == 1);

        /// <summary>The stairs and ladders in a room.</summary>
        public List<PlannedStairs> GetStairs(PlannedRoom room) => Plan.Stairs
            .Where(stairs => stairs.Floor == room.Floor && stairs.Squares.All(FloorLayout.GetFloor(room.Squares).Contains)).ToList();

        public override string ToString() => $"seed {Seed}, {Settings.Type}, {Settings.NumberOfRooms} rooms, {Settings.FloorShape}";
    }

    [Fact]
    public void Every_floor_is_adjacent() => CheckAll(map =>
    {
        FloorWorkflows workflows = FloorWorkflows.Choose(map.Seed, map.Settings, map.Rules);
        Assert.Equal(ConnectionType.Adjacent, map.Settings.ConnectionType);
        Assert.All(map.Floors, floor => Assert.IsType<AdjacentGeneratorService>(workflows.Get(floor)));
        Assert.Empty(map.Plan.Corridors);
    });

    [Fact]
    public void No_room_is_lost() => CheckAll(map =>
    {
        // Every floor is Adjacent, underground ones too.
        Assert.Empty(map.Plan.Corridors);

        Assert.Equal(map.Settings.NumberOfRooms, map.Plan.Rooms.Count(room => !room.IsSecret));
        Assert.Equal(map.Settings.NumberOfSecretRooms, map.Plan.Rooms.Count(room => room.IsSecret));

        // Rooms that are too large can add more paddings.
        Assert.True(map.Plan.Paddings.Count + map.Warnings.Count >= map.Settings.NumberOfSecretPaddings);
        Assert.Equal(map.Plan.Rooms.Count, map.Plan.Rooms.Select(room => room.Id).Distinct().Count());
        Assert.All(map.Floors, floor => Assert.NotEmpty(map.GetRooms(floor)));

        // Every room has its own space on the map, and is at least as large as its type says.
        Rectangle all = new(0, 0, map.Plan.Width, map.Plan.Height);
        Assert.All(map.Floors, floor =>
        {
            List<Point> used = GetAreas(map, floor).Concat(GetPaddings(map, floor).Select(padding =>
                FloorLayout.GetSquares([Rectangle.Inflate(padding, -1, -1)]))).SelectMany(area => area).ToList();
            Assert.Equal(used.Count, used.Distinct().Count());

            // Paddings are sealed.
            IEnumerable<Point> doors = map.GetRooms(floor).SelectMany(room => room.Connections).SelectMany(door => door.Squares);
            Assert.Empty(doors.Intersect(FloorLayout.GetSquares(GetPaddings(map, floor))));
        });
        Assert.All(map.Plan.Rooms, room =>
        {
            Assert.True(all.Contains(room.Bounds));
            RoomRules rule = map.Rules.GetRoom(room.Purpose);
            Assert.True(Math.Min(room.Bounds.Width, room.Bounds.Height) >= rule.ShortSide.Min);
            Assert.True(Math.Max(room.Bounds.Width, room.Bounds.Height) >= rule.LongSide.Min);
        });
    });

    [Fact]
    public void Every_room_can_be_reached_without_crossing_a_dead_end() => CheckAll(CheckRoutes);

    /// <remarks>
    /// On the floor with the UShape, only secret rooms and paddings are checked. On other floors, a room can only be too
    /// large if none of its sides has space for a padding.
    /// </remarks>
    [Fact]
    public void Rooms_stay_in_their_size_limits() => CheckAll(map =>
    {
        List<RoomRules> secrets = map.Rules.Rooms.Where(rule => rule.IsSecret).ToList();
        Assert.All(map.Plan.Paddings, padding => Assert.Contains(secrets, rule => IsInRange(rule, padding.Bounds.Size)));
        Assert.All(map.Plan.Rooms.Where(room => room.IsSecret), room => Assert.Equal(0, GetExcess(map, room, room.Bounds)));

        Assert.All(map.Plan.Rooms.Where(room => !room.IsSecret && !IsOnUShape(map, room.Floor) && GetExcess(map, room, room.Bounds) > 0),
            room => Assert.False(HasSpaceForPadding(map, room, secrets), $"{room.Purpose} on floor {room.Floor}, {room.Bounds}"));
    });

    [Fact]
    public void Rooms_that_are_too_large_add_paddings_even_if_there_should_be_none()
    {
        List<Map> maps = PlanAll(300, MakeWithoutPaddings);

        Assert.Contains(maps, map => map.Plan.Paddings.Count > 0);
        Assert.Contains(maps, map => map.Plan.Paddings.Count == 0);
        Check(maps, map =>
        {
            // They are not written into the settings, or a rerun would add them twice.
            Assert.Equal(0, map.Settings.NumberOfSecretPaddings);
            Assert.Equal(Describe(map.Plan), Describe(Rerun(map)));
        });

        static (GenerationSettings, TypeRules) MakeWithoutPaddings(long seed)
        {
            GenerationSettings settings = MakeVillage();
            settings.NumberOfSecretPaddings = 0;
            return (settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));
        }
    }

    [Theory]
    [InlineData(FloorShape.Rectangle)]
    [InlineData(FloorShape.LShape)]
    [InlineData(FloorShape.TShape)]
    [InlineData(FloorShape.UShape)]
    public void The_largest_floor_has_its_shape(FloorShape shape)
    {
        List<Map> maps = Maps.Value.Where(map => map.Settings.FloorShape == shape).ToList();

        Assert.Contains(maps, map => map.Settings.NumberOfRooms == FloorOutline.GetRoomsNeeded(shape) || shape != FloorShape.UShape);
        Assert.Contains(maps, map => map.Settings.NumberOfRooms > 6);
        Check(maps, map =>
        {
            int floor = map.Settings.LargestFloorLevel!.Value;
            Assert.True(map.GetNormalRooms(floor).Count >= FloorOutline.GetRoomsNeeded(shape));
            Assert.Equal(shape, ReadShape(map, floor));
        });
    }

    [Fact]
    public void Neighboring_floors_have_one_link_on_the_same_squares() => CheckAll(CheckLinks);

    [Fact]
    public void Stairs_stand_in_a_wide_hallway_a_landing_or_a_room_that_allows_them()
    {
        CheckAll(CheckStairs);
        Assert.Contains(Maps.Value, map => map.Plan.Rooms.Exists(room => map.GetStairs(room).Exists(stairs => stairs.Squares.Count == 2)));

        // One landing can have both the stairs up and the stairs down.
        Assert.Contains(Maps.Value, map => map.Plan.Hallways.Exists(hallway =>
            hallway.IsLanding && hallway.Squares.Intersect(map.GetStairs(hallway.Floor)).Count() == 4));

        // Types without hallways have landings too.
        Assert.Contains(Maps.Value, map => map.Rules.HallwayWidth.Max is null && map.Plan.Hallways.Count > 0);
    }

    [Fact]
    public void Ladders_are_only_in_a_dead_end_with_a_warning() => CheckAll(map => Assert.All(
        map.Plan.Stairs.Where(stairs => stairs.Squares.Count == 1), ladder =>
        {
            Point square = Assert.Single(ladder.Squares);
            PlannedRoom? room = map.GetRooms(ladder.Floor).SingleOrDefault(room => FloorLayout.GetFloor(room.Squares).Contains(square));
            bool isOnHiddenFloor = map.GetNormalRooms(ladder.Floor).Count == 0;
            string pair = $"floors {Math.Min(ladder.Floor, ladder.LeadsToFloor)} and {Math.Max(ladder.Floor, ladder.LeadsToFloor)} ";

            // The end of a secret ladder can be in any normal room.
            Assert.True(room is null
                ? map.GetHallways(ladder.Floor).Exists(hallway => hallway.Squares.Contains(square))
                : isOnHiddenFloor || map.IsOpen(room) || (!room.IsSecret && (ladder.Item.StartsWith("secret_ladder")
                    || map.Warnings.Exists(warning => warning.Contains(pair) && warning.Contains("dead end")))));
        }));

    [Fact]
    public void No_door_opens_onto_stairs_or_a_ladder() => CheckAll(CheckDoors);

    [Fact]
    public void Stairs_become_a_ladder_where_they_do_not_fit()
    {
        // Only stairs are rolled here, so a ladder means that they did not fit.
        List<Map> large = PlanAll(300, seed => MakeStairsOnly(seed, null));
        List<Map> small = PlanAll(300, seed => MakeStairsOnly(seed, new Size(12, 11)), canFail: true);

        Assert.Contains(small, HasStairs);
        Assert.Contains(small, map => !HasStairs(map) && map.Plan.Stairs.Exists(stairs => stairs.Item == "ladder_up"));
        Check([.. large, .. small], map =>
        {
            CheckRoutes(map);
            CheckLinks(map);
            CheckStairs(map);
            CheckDoors(map);
        });

        static bool HasStairs(Map map) => map.Plan.Stairs.Exists(stairs => stairs.Item == "stairs_up");
    }

    [Fact]
    public void Secret_rooms_and_hidden_floors_stay_secret()
    {
        CheckAll(map =>
        {
            foreach (PlannedRoom room in map.Plan.Rooms.Where(room => room.IsSecret))
            {
                bool isHidden = map.GetNormalRooms(room.Floor).Count == 0;
                Assert.Empty(room.OutsideWalls);

                if (!isHidden)
                {
                    Assert.Equal("secret_door", Assert.Single(room.Connections).Door);
                    continue;
                }

                // Nothing else is on a hidden floor, and only the end outside it is secret.
                bool isBelow = room.Floor == map.Plan.BottomFloor;
                Assert.Empty(room.Connections);
                Assert.Single(map.GetRooms(room.Floor));
                Assert.Empty(map.GetHallways(room.Floor));
                Assert.DoesNotContain(map.Plan.Paddings, padding => padding.Floor == room.Floor);
                Assert.Equal(isBelow ? "ladder_up" : "ladder_down",
                    Assert.Single(map.Plan.Stairs, stairs => stairs.Floor == room.Floor).Item);
                Assert.Equal(isBelow ? "secret_ladder_down" : "secret_ladder_up",
                    Assert.Single(map.Plan.Stairs, stairs => stairs.LeadsToFloor == room.Floor).Item);

                // The resolved settings list it apart from the other floors.
                Assert.Contains(room.Floor, map.Settings.HiddenFloors!);
                Assert.Equal(room.Floor, isBelow ? map.Settings.BottomFloor - 1 : map.Settings.TopFloor + 1);
            }
        });

        Assert.Contains(Maps.Value, map => map.GetNormalRooms(map.Plan.BottomFloor).Count == 0);
        Assert.Contains(Maps.Value, map => map.GetNormalRooms(map.Plan.TopFloor).Count == 0);
    }

    [Fact]
    public void The_same_seed_gives_the_same_map_also_from_the_resolved_settings() => Check(Maps.Value.Take(300).ToList(), map =>
    {
        (GenerationSettings settings, TypeRules rules) = MakeVaried(map.Seed);

        Assert.Equal(Describe(map.Plan), Describe(new SmallestFirstPlanner(map.Seed, settings, rules).Plan()));
        Assert.Equal(Describe(map.Plan), Describe(Rerun(map)));
    });

    [Theory]
    [InlineData("UShape needs 3 rooms", 2, FloorShape.UShape, null, null, null)]
    [InlineData("UShape and a floor more needs 4 rooms", 3, FloorShape.UShape, 1, null, null)]
    [InlineData("More floors than rooms", 3, FloorShape.None, 3, null, null)]
    [InlineData("Shorter than the living room", null, FloorShape.None, null, 5, 20)]
    [InlineData("Too small for 12 rooms", 12, FloorShape.None, null, 8, 8)]
    public void Settings_that_cannot_work_give_an_error(
        string reason, int? rooms, FloorShape shape, int? topFloor, int? width, int? height)
    {
        Assert.NotEmpty(reason);

        for (long seed = 1; seed <= 20; seed++)
        {
            GenerationSettings settings = MakeVillage();
            (settings.NumberOfRooms, settings.FloorShape, settings.TopFloor) = (rooms, shape, topFloor);
            (settings.MapHorizontalSize, settings.MapVerticalSize) = (width, height);
            Exception error = Assert.ThrowsAny<Exception>(() =>
                new SmallestFirstPlanner(seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped)).Plan());
            Assert.True(error is ArgumentException or MapPlanningException { InnerException: ArgumentException }, error.ToString());
        }
    }

    [Fact]
    public void A_floor_shape_without_an_open_room_gives_an_error()
    {
        (GenerationSettings settings, TypeRules rules) = MakeCrypt();
        rules.Rooms.ForEach(room => room.PassThrough = false);
        settings.FloorShape = FloorShape.LShape;

        Assert.Throws<ArgumentException>(new SmallestFirstPlanner(1, settings, rules).Plan);
    }

    private static GenerationSettings MakeVillage() => new() { Type = "Village", ConnectionType = ConnectionType.Adjacent };

    /// <summary>Villages and crypts with other room counts, floor shapes and secrets for each seed.</summary>
    private static (GenerationSettings, TypeRules) MakeVaried(long seed)
    {
        // One of 7 for the rooms and one of 5 for the shape, so every pair comes up.
        (GenerationSettings settings, TypeRules rules) = seed % 4 == 0 ? MakeCrypt() : MakeVillage(seed);
        settings.NumberOfRooms = new int?[] { null, 3, 4, 5, 6, 9, 12 }[seed % 7];
        settings.FloorShape = new[]
        {
            FloorShape.None, FloorShape.Rectangle, FloorShape.LShape, FloorShape.TShape, FloorShape.UShape
        }[seed % 5];
        settings.NumberOfSecretRooms = new int?[] { null, 1, 2 }[seed % 3];

        // A crypt always has a second floor, which needs a room too.
        if (settings is { Type: "Crypt", FloorShape: FloorShape.UShape, NumberOfRooms: 3 })
        {
            settings.NumberOfRooms = 4;
        }

        return (settings, rules);

        static (GenerationSettings, TypeRules) MakeVillage(long seed)
        {
            GenerationSettings settings = AdjacentMapTests.MakeVillage();
            return (settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));
        }
    }

    private static (GenerationSettings, TypeRules) MakeStairsOnly(long seed, Size? size)
    {
        GenerationSettings settings = MakeVillage();
        (settings.TopFloor, settings.MapHorizontalSize, settings.MapVerticalSize) = (1, size?.Width, size?.Height);
        TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);
        rules.FloorLinks = [FloorLink.Stairs];
        return (settings, rules);
    }

    /// <summary>
    /// A made-up type that differs from Village: the largest floor is underground and has a required room, there are no
    /// hallways, and halls are used instead.
    /// </summary>
    private static (GenerationSettings, TypeRules) MakeCrypt()
    {
        RoomRules tomb = TestFloors.MakeRoom("Tomb", passThrough: true, count: 1, floor: -1);
        tomb.HasEntrance = false;
        RoomRules secret = TestFloors.MakeRoom("Vault", passThrough: false, count: null, floor: null);
        (secret.IsSecret, secret.Doors) = (true, ["secret_door"]);

        TypeRules rules = new()
        {
            NumberOfRooms = [new RoomCountGroup { Min = 4, Max = 9 }],
            BottomFloor = new IntRange { Min = -2, Max = -1 },
            TopFloor = new IntRange { Min = 0, Max = 1 },
            LargestFloorLevel = -1,
            MinRoomsForHallway = 4,
            ConnectionTypes = [ConnectionType.Adjacent],
            UndergroundConnectionTypes = [ConnectionType.Adjacent],
            FloorLinks = [FloorLink.Stairs, FloorLink.Ladder],
            Doors = ["door", "double_door"],
            Rooms =
            [
                TestFloors.MakeRoom("Entry", passThrough: true, count: 1, floor: 0), tomb,
                TestFloors.MakeRoom("Chamber", passThrough: true, count: null, floor: null),
                TestFloors.MakeRoom("Cell", passThrough: false, count: null, floor: null),
                TestFloors.MakeHall(), secret
            ]
        };
        return (new GenerationSettings { Type = "Crypt", ConnectionType = ConnectionType.Adjacent }, rules);
    }

    /// <param name="canFail">Whether maps that say that their rooms do not fit are left out.</param>
    private static List<Map> PlanAll(int count, Func<long, (GenerationSettings, TypeRules)> make, bool canFail = false) =>
        Enumerable.Range(1, count).AsParallel().AsOrdered().Select(seed =>
        {
            (GenerationSettings settings, TypeRules rules) = make(seed);
            SmallestFirstPlanner planner = new(seed, settings, rules);

            try
            {
                return new Map(seed, settings, rules, planner.Plan(), planner.Warnings);
            }
            catch (MapPlanningException error) when (canFail && error.InnerException is ArgumentException)
            {
                return null;
            }
        }).OfType<Map>().ToList();

    private static void CheckAll(Action<Map> check) => Check(Maps.Value, check);

    /// <summary>Checks many maps at once. The error names the first map that is wrong, and how many are.</summary>
    private static void Check(List<Map> maps, Action<Map> check)
    {
        List<string> errors = maps.AsParallel().AsOrdered().Select(map =>
        {
            try
            {
                check(map);
                return null;
            }
            catch (Exception error)
            {
                return $"{map}: {error}";
            }
        }).OfType<string>().ToList();

        Assert.NotEmpty(maps);
        Assert.True(errors.Count == 0, $"{errors.Count} of {maps.Count} maps are wrong. {errors.FirstOrDefault()}");
    }

    /// <summary>Follows the doors and links from the way into the map.</summary>
    private static void CheckRoutes(Map map)
    {
        PlannedRoom start = Assert.Single(map.Plan.Rooms,
            room => room.Connections.Exists(door => door.LeadsTo == ConnectionTarget.Outside));
        Assert.Equal(0, start.Floor);
        Assert.True(map.Rules.GetRoom(start.Purpose).HasEntrance);

        // Rooms and hallways.
        HashSet<object> reached = [start];
        Queue<object> next = new(reached);

        while (next.TryDequeue(out object? current))
        {
            PlannedRoom? room = current as PlannedRoom;

            foreach (object other in GetNeighbors(current))
            {
                // Only a secret room or a hidden floor can be behind a dead end, unless it has a ladder.
                bool canPass = room is null || map.IsOpen(room)
                    || (!room.IsSecret && (other is PlannedRoom { IsSecret: true } || map.GetStairs(room).Count > 0));

                if (canPass && reached.Add(other))
                {
                    next.Enqueue(other);
                }
            }
        }

        Assert.Equal(map.Plan.Rooms.Count + map.Plan.Hallways.Count, reached.Count);

        // A dead end has one door, or none if it is alone. The way in and secret doors do not count.
        Assert.All(map.Plan.Rooms.Where(room => !room.IsSecret && !map.IsOpen(room)), room => Assert.Single(room.Connections,
            door => door.LeadsTo != ConnectionTarget.Outside && door.Door != "secret_door"));

        // Everything with the same door, and what is at the other end of the stairs.
        IEnumerable<object> GetNeighbors(object area)
        {
            (int floor, List<PlannedConnection> doors, HashSet<Point> squares) = area is PlannedRoom room
                ? (room.Floor, room.Connections, FloorLayout.GetFloor(room.Squares))
                : (((PlannedCorridor)area).Floor, ((PlannedCorridor)area).Connections, ((PlannedCorridor)area).Squares);
            IEnumerable<Point> doorSquares = doors.SelectMany(door => door.Squares);

            IEnumerable<object> behindDoors = map.GetRooms(floor)
                .Where(other => other.Connections.SelectMany(door => door.Squares).Intersect(doorSquares).Any()).Cast<object>()
                .Concat(map.GetHallways(floor)
                    .Where(other => other.Connections.SelectMany(door => door.Squares).Intersect(doorSquares).Any()));
            IEnumerable<object> behindStairs = map.Plan.Stairs
                .Where(stairs => stairs.Floor == floor && stairs.Squares.All(squares.Contains))
                .Select(stairs => (object?)map.GetRooms(stairs.LeadsToFloor)
                    .SingleOrDefault(other => stairs.Squares.All(FloorLayout.GetFloor(other.Squares).Contains))
                    ?? map.GetHallways(stairs.LeadsToFloor).Single(other => stairs.Squares.All(other.Squares.Contains)));
            return behindDoors.Concat(behindStairs);
        }
    }

    private static void CheckLinks(Map map)
    {
        Assert.Equal(2 * (map.Floors.Count() - 1), map.Plan.Stairs.Count);

        foreach (int floor in map.Floors.Where(floor => floor < map.Plan.TopFloor))
        {
            PlannedStairs up = Assert.Single(map.Plan.Stairs, stairs => stairs.Floor == floor && stairs.LeadsToFloor == floor + 1);
            PlannedStairs down = Assert.Single(map.Plan.Stairs, stairs => stairs.Floor == floor + 1 && stairs.LeadsToFloor == floor);
            Assert.Equal(up.Squares, down.Squares);
            Assert.EndsWith("_up", up.Item);
            Assert.EndsWith("_down", down.Item);
        }

        // Two links on one floor are at different places, and nobody has to cross one to get past it.
        Assert.All(map.Floors, floor =>
        {
            List<Point> taken = map.GetStairs(floor);
            Assert.Equal(taken.Count, taken.Distinct().Count());
            Assert.All(GetAreas(map, floor).Where(area => area.Overlaps(taken)), area => Assert.True(IsInOnePiece([.. area.Except(taken)])));
        });
    }

    private static void CheckStairs(Map map) => Assert.All(
        map.Plan.Stairs.Where(stairs => stairs.Item.StartsWith("stairs")), stairs =>
        {
            Assert.Equal(2, stairs.Squares.Count);
            PlannedRoom? room = map.GetRooms(stairs.Floor).SingleOrDefault(room => map.GetStairs(room).Contains(stairs));

            if (room is not null)
            {
                Assert.True(map.Rules.GetRoom(room.Purpose) is { PassThrough: true, AllowStairs: true });
                return;
            }

            // At least as many free squares to stand on as the stairs take, and never narrower than 2.
            PlannedCorridor hallway = Assert.Single(map.GetHallways(stairs.Floor), hallway => stairs.Squares.All(hallway.Squares.Contains));
            Rectangle bounds = FloorLayout.GetBounds(hallway.Squares);
            Assert.True(Math.Min(bounds.Width, bounds.Height) >= 2);
            int taken = map.Plan.Stairs.Where(other => other.Floor == stairs.Floor && other.Squares.Count == 2)
                .SelectMany(other => other.Squares).Count(hallway.Squares.Contains);
            Assert.True(hallway.Squares.Except(map.GetStairs(stairs.Floor)).Count() >= taken);
        });

    private static void CheckDoors(Map map) => Assert.All(map.Plan.Rooms, room =>
    {
        IEnumerable<Point> besideDoors = room.Connections.SelectMany(door => door.Squares)
            .SelectMany(square => FloorLayout.Directions.Select(step => square + step));
        Assert.Empty(besideDoors.Intersect(map.GetStairs(room.Floor)));
    });

    /// <summary>The squares inside the walls of every room and hallway on a floor.</summary>
    private static List<HashSet<Point>> GetAreas(Map map, int floor) =>
    [
        .. map.GetRooms(floor).Select(room => FloorLayout.GetFloor(room.Squares)),
        .. map.Plan.Hallways.Where(hallway => hallway.Floor == floor).Select(hallway => hallway.Squares)
    ];

    private static MapPlan Rerun(Map map)
    {
        GenerationSettings resolved = JsonConvert.DeserializeObject<GenerationSettings>(JsonConvert.SerializeObject(map.Settings))!;
        return new SmallestFirstPlanner(map.Seed, resolved, map.Rules).Plan();
    }

    private static List<Rectangle> GetPaddings(Map map, int floor) =>
        map.Plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList();

    private static bool IsOnUShape(Map map, int floor) =>
        map.Settings.FloorShape == FloorShape.UShape && floor == map.Settings.LargestFloorLevel;

    /// <summary>How many squares the sides of a room would be longer than its type allows.</summary>
    private static int GetExcess(Map map, PlannedRoom room, Rectangle bounds)
    {
        RoomRules rule = map.Rules.GetRoom(room.Purpose);
        return Math.Max(0, Math.Min(bounds.Width, bounds.Height) - rule.ShortSide.Max!.Value)
            + Math.Max(0, Math.Max(bounds.Width, bounds.Height) - rule.LongSide.Max!.Value);
    }

    private static bool IsInRange(RoomRules rule, Size size) =>
        IsAtLeast(rule, size)
        && Math.Min(size.Width, size.Height) <= rule.ShortSide.Max && Math.Max(size.Width, size.Height) <= rule.LongSide.Max;

    private static bool IsAtLeast(RoomRules rule, Size size) =>
        Math.Min(size.Width, size.Height) >= rule.ShortSide.Min && Math.Max(size.Width, size.Height) >= rule.LongSide.Min;

    /// <summary>
    /// Tries every wall that could split a room into a smaller room and a padding, on the finished map. The padding must
    /// not cover a door, stairs or a ladder.
    /// </summary>
    private static bool HasSpaceForPadding(Map map, PlannedRoom room, List<RoomRules> secrets)
    {
        Rectangle all = room.Bounds;
        HashSet<Point> taken = [.. room.Connections.SelectMany(door => door.Squares), .. map.GetStairs(room.Floor)];

        // Both sides of each possible wall, with the wall in both of them.
        IEnumerable<(Rectangle, Rectangle)> splits =
        [
            .. from x in Enumerable.Range(all.Left + 2, Math.Max(0, all.Width - 4))
               select (Rectangle.FromLTRB(all.Left, all.Top, x + 1, all.Bottom), Rectangle.FromLTRB(x, all.Top, all.Right, all.Bottom)),
            .. from y in Enumerable.Range(all.Top + 2, Math.Max(0, all.Height - 4))
               select (Rectangle.FromLTRB(all.Left, all.Top, all.Right, y + 1), Rectangle.FromLTRB(all.Left, y, all.Right, all.Bottom))
        ];
        return splits.Any(split => Works(split.Item1, split.Item2) || Works(split.Item2, split.Item1));

        bool Works(Rectangle rest, Rectangle other)
        {
            // Beside the missing corner of an L-shape, only the arm is part of the room.
            HashSet<Point> strip = [.. room.Squares.Where(square => other.Contains(square))];
            HashSet<Point> left = [.. room.Squares.Where(square => rest.Contains(square))];
            Rectangle padding = FloorLayout.GetBounds(strip);

            return padding.Width * padding.Height == strip.Count
                && !strip.Overlaps(taken)
                && secrets.Exists(rule => IsInRange(rule, padding.Size))
                && IsAtLeast(map.Rules.GetRoom(room.Purpose), rest.Size)
                && GetExcess(map, room, rest) < GetExcess(map, room, all)
                && KeepsShape(rest, left)
                && IsInOnePiece([.. FloorLayout.GetFloor(left).Except(taken)]);
        }

        bool KeepsShape(Rectangle rest, HashSet<Point> squares)
        {
            if (room.Shape == RoomShape.Rectangle)
            {
                return true;
            }

            // The corner has to be missing still, and the floor of both arms wide enough.
            HashSet<Point> corner = [.. FloorLayout.GetSquares([rest]).Except(squares)];
            int arm = map.Rules.GetRoom(room.Purpose).MinArmWidth;
            return corner.Count > 0
                && rest.Width - 2 - FloorLayout.GetBounds(corner).Width >= arm
                && rest.Height - 2 - FloorLayout.GetBounds(corner).Height >= arm;
        }
    }

    /// <summary>Recognizes the shape of a floor by which squares it leaves empty. A landing stands outside the shape.</summary>
    private static FloorShape ReadShape(Map map, int floor)
    {
        HashSet<Point> used =
        [
            .. map.GetRooms(floor).SelectMany(room => room.Squares),
            .. FloorLayout.GetSquares(map.Plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList()),
            .. map.GetHallways(floor).Where(hallway => !hallway.IsLanding).SelectMany(hallway => hallway.Squares)
                .SelectMany(FloorLayout.GetSquaresAround)
        ];

        // A landing outside the shape makes the map larger than the shape.
        Rectangle area = FloorLayout.GetBounds(used);

        // Each row and column in short, such as "#.#" for one that has a gap between two filled parts.
        List<string> lines =
        [
            .. Enumerable.Range(area.Y, area.Height).Select(y => Shorten(Enumerable.Range(area.X, area.Width).Select(x => new Point(x, y)))),
            .. Enumerable.Range(area.X, area.Width).Select(x => Shorten(Enumerable.Range(area.Y, area.Height).Select(y => new Point(x, y))))
        ];
        return lines.Contains("#.#") ? FloorShape.UShape
            : lines.Contains(".#.") ? FloorShape.TShape
            : lines.Exists(line => line.Contains('.')) ? FloorShape.LShape
            : FloorShape.Rectangle;

        string Shorten(IEnumerable<Point> line)
        {
            StringBuilder text = new();

            foreach (char symbol in line.Select(square => used.Contains(square) ? '#' : '.'))
            {
                if (text.Length == 0 || text[^1] != symbol)
                {
                    text.Append(symbol);
                }
            }

            return text.ToString();
        }
    }

    private static bool IsInOnePiece(HashSet<Point> squares)
    {
        HashSet<Point> left = [.. squares];
        Queue<Point> next = new(left.Take(1));
        left.ExceptWith(next);

        while (next.TryDequeue(out Point square))
        {
            foreach (Point other in FloorLayout.Directions.Select(step => square + step).Where(left.Remove))
            {
                next.Enqueue(other);
            }
        }

        return left.Count == 0;
    }

    /// <summary>Everything in a plan as text, with squares in a fixed order.</summary>
    private static string Describe(MapPlan plan)
    {
        plan.Rooms.ForEach(room => room.Squares = Sort(room.Squares));
        plan.Hallways.ForEach(hallway => hallway.Squares = Sort(hallway.Squares));
        return JsonConvert.SerializeObject(plan);

        static HashSet<Point> Sort(HashSet<Point> squares) => [.. squares.OrderBy(square => square.Y).ThenBy(square => square.X)];
    }
}
