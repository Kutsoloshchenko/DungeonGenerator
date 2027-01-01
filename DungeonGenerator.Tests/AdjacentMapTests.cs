using System.Drawing;
using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>
/// Whole maps where every floor is Adjacent, planned with <see cref="MapPlannerService"/>. The type and the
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
            .Where(stairs => stairs.Floor == room.Floor && stairs.Squares.All(room.Squares.Contains)).ToList();

        /// <summary>Whether this was added for a ladder. A stairwell is a part of the floor from the start.</summary>
        public bool IsLadderLanding(PlannedCorridor hallway) => hallway.IsLanding && !Plan.Stairs.Exists(stairs =>
            stairs.Floor == hallway.Floor && stairs.Item.StartsWith("stairs") && stairs.Squares.All(hallway.Squares.Contains));

        /// <summary>Whether a warning says that the ladder between these two floors is in a dead end.</summary>
        public bool HasDeadEndWarning(PlannedStairs ladder) => Warnings.Contains(
            $"The ladder between floors {Math.Min(ladder.Floor, ladder.LeadsToFloor)} and "
            + $"{Math.Max(ladder.Floor, ladder.LeadsToFloor)} is in a dead end, because it fits nowhere else.");

        public override string ToString() => $"seed {Seed}, {Settings.Type}, {Settings.NumberOfRooms} rooms, {Settings.FloorShape}";
    }

    [Fact]
    public void Every_floor_is_adjacent() => CheckAll(map =>
    {
        FloorGenerators generators = FloorGenerators.Choose(map.Seed, map.Settings, map.Rules);
        Assert.Equal(ConnectionType.Adjacent, map.Settings.ConnectionType);
        Assert.All(map.Floors, floor => Assert.IsType<AdjacentGeneratorService>(generators.Get(floor)));
        Assert.Empty(map.Plan.Corridors);
    });

    [Fact]
    public void No_room_is_lost() => CheckAll(map =>
    {
        // Every floor is Adjacent, underground ones too.
        Assert.Empty(map.Plan.Corridors);

        Assert.Equal(map.Settings.NumberOfRooms, map.Plan.Rooms.Count(room => !room.IsSecret));
        Assert.Equal(map.Settings.NumberOfSecretRooms, map.Plan.Rooms.Count(room => room.IsSecret));

        // Every padding that is left out has its own warning. Virtual rooms can add up to 2 more on each floor.
        int leftOut = map.Warnings.Count(warning => warning.StartsWith("A secret padding"));
        int extra = map.Plan.Paddings.Count + leftOut - map.Settings.NumberOfSecretPaddings!.Value;
        Assert.InRange(extra, 0, 2 * map.Floors.Count());
        Assert.Equal(map.Plan.Rooms.Count, map.Plan.Rooms.Select(room => room.Id).Distinct().Count());
        Assert.All(map.Floors, floor => Assert.NotEmpty(map.GetRooms(floor)));

        // Every room has its own space on the map, and is at least as large as its type says.
        Rectangle all = new(0, 0, map.Plan.Width, map.Plan.Height);
        Assert.All(map.Floors, floor =>
        {
            List<Point> used = GetAreas(map, floor)
                .Concat(GetPaddings(map, floor).Select(padding => SquareGeometry.GetSquares([padding])))
                .Concat(map.Plan.SolidWalls.Where(wall => wall.Floor == floor).Select(wall => wall.Squares.ToHashSet()))
                .SelectMany(area => area).ToList();
            Assert.Equal(used.Count, used.Distinct().Count());

            // Paddings are sealed.
            IEnumerable<Point> doors = map.GetRooms(floor).SelectMany(room => room.Connections).SelectMany(door => door.Squares);
            Assert.Empty(doors.Intersect(SquareGeometry.GetSquares(GetPaddings(map, floor))));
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
    public void Every_door_between_two_rooms_has_a_square_in_both_side_by_side() => CheckAll(map => Assert.All(map.Floors, floor =>
    {
        List<(int? Id, HashSet<Point> Squares, List<PlannedConnection> Doors)> areas =
        [
            .. map.GetRooms(floor).Select(room => ((int?)room.Id, room.Squares, room.Connections)),
            .. map.GetHallways(floor).Select(hallway => ((int?)null, hallway.Squares, hallway.Connections))
        ];

        Assert.All(areas, area => Assert.All(area.Doors, door =>
        {
            Assert.Subset(area.Squares, door.Squares.ToHashSet());

            if (door.LeadsTo != ConnectionTarget.Outside)
            {
                Assert.Single(areas.Where(other => other != area && other.Id == door.RoomId).SelectMany(other => other.Doors),
                    other => other.RoomId == area.Id && AreSideBySide(door, other));
            }
        }));
    }));

    [Fact]
    public void Some_houses_have_a_back_door_but_only_where_the_type_allows_it()
    {
        List<int> counts = Maps.Value.Where(map => map.Settings.Type == "Village").Select(CountDoorsOutside).ToList();
        Assert.Equal([1, 2], counts.Distinct().Order());
        CheckAll(map => Assert.DoesNotContain(map.Plan.Hallways.Where(hallway => hallway.IsLanding).SelectMany(hallway => hallway.Connections),
            door => door.LeadsTo == ConnectionTarget.Outside));

        CheckAll(map => Assert.All(map.Plan.Rooms.Where(room => room.Connections.Exists(door => door.LeadsTo == ConnectionTarget.Outside)), room =>
        {
            RoomRules rule = map.Rules.GetRoom(room.Purpose);
            Assert.True(rule.HasEntrance || rule.CanHaveExtraEntrance);
            Assert.False(room.IsSecret);
            Assert.Equal(0, room.Floor);
        }));

        static int CountDoorsOutside(Map map) => map.Plan.Rooms.SelectMany(room => room.Connections)
            .Concat(map.Plan.Hallways.SelectMany(hallway => hallway.Connections))
            .Count(door => door.LeadsTo == ConnectionTarget.Outside);
    }

    /// <remarks>The made-up type is left out. Its rooms are small, and a few have no other place.</remarks>
    [Fact]
    public void Doors_are_not_next_to_each_other() => Check(Maps.Value.Where(map => map.Settings.Type != "Crypt").ToList(), map =>
        Assert.All(map.Floors, floor =>
        {
            List<PlannedConnection> doors = map.GetRooms(floor).SelectMany(room => room.Connections)
                .Concat(map.GetHallways(floor).SelectMany(hallway => hallway.Connections)).ToList();
            HashSet<Point> squares = [.. doors.SelectMany(door => door.Squares)];

            // The two sides of one door are the only ones that touch. A stairwell can be too small for another place.
            HashSet<Point> stairwells =
                [.. map.GetHallways(floor).Where(hallway => hallway.IsLanding).SelectMany(hallway => hallway.Squares)];
            Assert.All(SquareGeometry.GetPieces(squares).Where(piece => !piece.Overlaps(stairwells)), piece =>
                Assert.InRange(doors.Count(door => piece.Overlaps(door.Squares)), 1, 2));
        }));

    [Fact]
    public void Every_room_can_be_reached_without_crossing_a_dead_end() => CheckAll(CheckRoutes);

    /// <remarks>Each side can be 2 squares over the range, on every floor shape. Not for secret rooms and paddings.</remarks>
    [Fact]
    public void Rooms_stay_in_their_size_limits()
    {
        CheckAll(map =>
        {
            List<RoomRules> secrets = map.Rules.Rooms.Where(rule => rule.IsSecret).ToList();
            Assert.All(map.Plan.Paddings, padding => Assert.Contains(secrets, rule => IsInRange(rule, padding.Bounds.Size)));
            Assert.All(map.Plan.Rooms, room => Assert.True(
                IsInRange(map.Rules.GetRoom(room.Purpose), room.Bounds.Size, room.IsSecret ? 0 : 2),
                $"{room.Purpose} on floor {room.Floor}, {room.Bounds}"));
        });

        Assert.All(new[] { FloorShape.Rectangle, FloorShape.LShape, FloorShape.TShape, FloorShape.UShape },
            shape => Assert.Contains(Maps.Value, map => map.Settings.FloorShape == shape));
    }

    [Fact]
    public void Rooms_are_only_on_floors_that_allow_them()
    {
        CheckAll(map => Assert.All(map.Plan.Rooms, room =>
        {
            RoomRules rule = map.Rules.GetRoom(room.Purpose);
            Assert.False(room.Floor < rule.OnFloors.Min || room.Floor > rule.OnFloors.Max);

            Assert.Equal(rule.TopFloorOnly, !room.IsSecret && room.Floor == map.Settings.TopFloor + 1);
            Assert.False(CountOnFloor(map, room) > rule.MaxPerFloor);
        }));

        Assert.Contains(Maps.Value, map => map.Plan.Rooms.Exists(room => map.Rules.GetRoom(room.Purpose).TopFloorOnly));
        Assert.Contains(Maps.Value, map => map.Plan.Rooms.Exists(
            room => CountOnFloor(map, room) == map.Rules.GetRoom(room.Purpose).MaxPerFloor));

        static int CountOnFloor(Map map, PlannedRoom room) =>
            map.GetRooms(room.Floor).Count(other => other.Purpose == room.Purpose);
    }

    [Fact]
    public void Solid_wall_is_only_where_it_cannot_be_cut_off()
    {
        CheckAll(map => Assert.All(map.Plan.SolidWalls, wall =>
        {
            // Everything that another floor covers, closed gaps between its rooms included. When the walls were still shared,
            // that was one square more.
            HashSet<Point> covered = [.. map.Floors.Where(floor => floor != wall.Floor).Select(floor => GetBuilt(map, floor))
                .SelectMany(built => SquareGeometry.GetSquares([SquareGeometry.GetBounds(built)])
                    .Except(SquareGeometry.GetOutside(built)))];
            HashSet<Point> rooms = GetBuilt(map, wall.Floor);
            HashSet<Point> outside = SquareGeometry.GetOutside(
                [.. rooms, .. wall.Squares.Where(square => SquareGeometry.GetSquaresAround(square).Any(covered.Contains))], new Rectangle(0, 0, map.Plan.Width, map.Plan.Height));

            Assert.NotEmpty(wall.Squares);
            Assert.Empty(wall.Squares.Intersect(rooms));

            // Two walls of the layout can be side by side instead of shared. The gap between them is filled, also at the edge.
            Assert.DoesNotContain(wall.Squares.Intersect(outside),
                square => !IsBetween(square, new Size(1, 0)) && !IsBetween(square, new Size(0, 1)));

            bool IsBetween(Point square, Size step) => rooms.Contains(square - step) && rooms.Contains(square + step);
        }));
        Assert.Contains(Maps.Value, map => map.Plan.SolidWalls.Count > 0);
    }

    /// <remarks>
    /// A landing at the edge of another floor has to be over the largest one too, which can have its own landing there.
    /// </remarks>
    [Fact]
    public void No_floor_hangs_over_the_edge_of_the_largest_one() => CheckAll(map =>
    {
        HashSet<Point> largest = GetBuiltAndSolid(map, map.Settings.LargestFloorLevel!.Value);
        Assert.All(map.Floors, floor => Assert.Subset(largest, GetBuiltAndSolid(map, floor)));
    });

    /// <remarks>Those of a secret room are checked in <see cref="Secret_rooms_and_hidden_floors_stay_secret"/>.</remarks>
    [Fact]
    public void Outside_walls_have_the_room_on_one_side_and_nothing_on_the_other() => CheckAll(map => Assert.All(map.Floors, floor =>
    {
        HashSet<Point> outside = SquareGeometry.GetOutside(GetBuiltAndSolid(map, floor));

        Assert.All(map.GetNormalRooms(floor), room => Check(room.Squares, room.Connections, room.OutsideWalls));
        Assert.All(map.GetHallways(floor), hallway => Check(hallway.Squares, hallway.Connections, hallway.OutsideWalls));

        void Check(HashSet<Point> squares, List<PlannedConnection> doors, List<Point> outsideWalls)
        {
            IEnumerable<Point> expected = squares.Where(square =>
                SquareGeometry.Directions.Any(step => outside.Contains(square + step)));
            Assert.Equal(expected.Except(doors.SelectMany(door => door.Squares)).ToHashSet(), outsideWalls.ToHashSet());
        }
    }));

    [Fact]
    public void Dead_ends_take_their_door_from_their_own_list() => CheckAll(map => Assert.All(
        map.Plan.Rooms.Where(room => !room.IsSecret && !map.IsOpen(room)), room =>
        {
            RoomRules rule = map.Rules.GetRoom(room.Purpose);
            Assert.All(room.Connections.Where(door => door.LeadsTo != ConnectionTarget.Outside && door.Door != "secret_door"),
                door => Assert.Contains(door.Door, rule.Doors.Count > 0 ? rule.Doors : map.Rules.Doors));
        }));

    [Fact]
    public void Arms_of_an_L_shaped_room_have_their_smallest_width()
    {
        CheckAll(map => Assert.All(map.Plan.Rooms.Where(room => room.Shape == RoomShape.LShape), room =>
        {
            Rectangle all = SquareGeometry.GetBounds(room.Squares);
            Rectangle missing = SquareGeometry.GetBounds([.. SquareGeometry.GetSquares([all]).Except(room.Squares)]);
            Assert.True(Math.Min(all.Width - missing.Width, all.Height - missing.Height) >= map.Rules.GetRoom(room.Purpose).MinArmWidth);
        }));
        Assert.Contains(Maps.Value, map => map.Plan.Rooms.Exists(
            room => room.Shape == RoomShape.LShape && map.Rules.GetRoom(room.Purpose).MinArmWidth > 2));
    }

    [Fact]
    public void Hallways_stay_in_their_width()
    {
        List<Map> maps = PlanAll(100, MakeNarrowHallways);
        List<PlannedCorridor> hallways = maps.SelectMany(map => map.Plan.Hallways).Where(hallway => !hallway.IsLanding).ToList();

        Assert.Contains(hallways, hallway => hallway.Width == 2);
        Assert.Contains(hallways, hallway => hallway.Width == 3);
        Check([.. Maps.Value, .. maps], map =>
        {
            CheckStairs(map);
            Assert.All(map.Plan.Hallways.Where(hallway => !hallway.IsLanding), hallway =>
            {
                Rectangle bounds = SquareGeometry.GetBounds(hallway.Squares);
                Assert.InRange(hallway.Width, map.Rules.HallwayWidth.Min!.Value, map.Rules.HallwayWidth.Max!.Value);
                Assert.True(bounds.Width == hallway.Width || bounds.Height == hallway.Width);
            });
        });

        static (GenerationSettings, TypeRules) MakeNarrowHallways(long seed)
        {
            (GenerationSettings settings, TypeRules rules) = MakeStairsOnly(seed, null);
            rules.HallwayWidth = new IntRange { Min = 2, Max = 3 };
            return (settings, rules);
        }
    }

    /// <remarks>One floor with an open room, so only the number of rooms can make it need a way through.</remarks>
    [Theory]
    [InlineData(true, 4, false, 0, 0)]
    [InlineData(true, 5, false, 1, 0)]
    [InlineData(true, 5, true, 1, 1)]
    [InlineData(false, 4, false, 0, 0)]
    [InlineData(false, 5, false, 0, 1)]
    [InlineData(false, 5, true, 0, 1)]
    public void A_floor_with_enough_rooms_gets_the_hallway_or_hall_its_type_prefers(
        bool prefersHallways, int rooms, bool needsHall, int hallways, int halls)
    {
        Check(PlanAll(20, Make), map =>
        {
            Assert.Equal(hallways, map.Plan.Hallways.Count);
            Assert.Equal(halls, map.Plan.Rooms.Count(room => map.Rules.GetRoom(room.Purpose).IsHall));
        });

        (GenerationSettings, TypeRules) Make(long seed)
        {
            GenerationSettings settings = MakeVillage();
            (settings.NumberOfRooms, settings.BottomFloor, settings.TopFloor, settings.NumberOfSecretRooms) = (rooms, 0, 0, 0);
            TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
            (rules.PreferHallways, rules.MinRoomsForHallway) = (prefersHallways, 5);

            // A hall is never picked like any other room, so one was added on purpose. An attic would need a second floor.
            rules.Rooms.Where(rule => rule.IsHall || rule.TopFloorOnly).ToList().ForEach(rule => rule.Weight = 0);
            rules.Rooms.Single(rule => rule.IsHall).Count.Min = needsHall ? 1 : null;
            return (settings, rules);
        }
    }

    [Fact]
    public void Virtual_rooms_add_paddings_even_if_there_should_be_none()
    {
        List<Map> maps = PlanAll(300, MakeWithoutPaddings);

        Assert.Contains(maps, map => map.Plan.Paddings.Count > 0);
        Assert.Contains(maps, map => map.Plan.Paddings.Count == 0);
        Assert.Contains(maps, map => map.Floors.Any(floor => GetPaddings(map, floor).Count == 2));
        Check(maps, map =>
        {
            Assert.All(map.Floors, floor => Assert.True(GetPaddings(map, floor).Count <= 2));

            // They are not written into the settings, or a rerun would add them twice.
            Assert.Equal(0, map.Settings.NumberOfSecretPaddings);
            Assert.Equal(Describe(map.Plan), Describe(Rerun(map)));
        });

        static (GenerationSettings, TypeRules) MakeWithoutPaddings(long seed)
        {
            GenerationSettings settings = MakeVillage();
            settings.NumberOfSecretPaddings = 0;

            // A cellar has few rooms, so it has space left over if it is the largest floor.
            (settings.BottomFloor, settings.LargestFloorLevel) = (-1, -1);
            return (settings, SettingsService.Resolve(seed, settings, RulesFolder.Shipped));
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

            // Solid wall between a landing and the rest of the floor belongs to the landing.
            HashSet<Point> landings = [.. map.GetHallways(floor).Where(map.IsLadderLanding).SelectMany(hallway => hallway.Squares)];
            HashSet<Point> solid = [.. map.Plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares)];
            HashSet<Point> used = [.. GetBuilt(map, floor, hasLandings: false),
                .. solid.Except(SquareGeometry.GetBeside(solid, landings))];
            HashSet<Point> withLandings = GetBuiltAndSolid(map, floor);

            if (!map.Warnings.Exists(warning => warning.StartsWith($"A part of floor {floor} was cut off")))
            {
                // A landing can be outside the shape or fill a part of it.
                Rectangle area = SquareGeometry.GetBounds(used);
                Assert.True(ReadShape(used, area) == shape || ReadShape(withLandings, area) == shape);
                return;
            }

            // A part that was cut off can make the shape irregular. The plan does not have that part any more, so the floor
            // is placed again to see all of it.
            FloorLayout placed = PlaceLargestFloor(map);
            // A room with stairs can have become larger since then.
            Dictionary<int, Rectangle> old = placed.Rooms.ToDictionary(pair => pair.Key.Id, pair => pair.Value.Bounds);
            PlannedRoom room = map.GetRooms(floor).First(room => room.Bounds.Size + new Size(1, 1) == old[room.Id].Size);
            Point before = old[room.Id].Location;
            HashSet<Point> whole = WallSplitter.Split(
                SquareGeometry.GetSquares(placed.Move(new Size(room.Bounds.Location) - new Size(before)).Space));
            Assert.Equal(shape, ReadShape(whole, SquareGeometry.GetBounds(whole)));
            Assert.Subset(whole, used);
            Assert.NotEmpty(whole.Except(withLandings));
        });
    }

    [Fact]
    public void Neighboring_floors_have_one_link_on_the_same_squares() => CheckAll(CheckLinks);

    [Fact]
    public void Stairs_stand_in_a_hallway_a_stairwell_or_a_room_that_allows_them()
    {
        CheckAll(CheckStairs);
        Assert.Contains(Maps.Value, map => map.Plan.Rooms.Exists(room => map.GetStairs(room).Exists(stairs => stairs.Squares.Count > 1)));
        Assert.All(new[] { false, true }, isStairwell => Assert.Contains(Maps.Value, map => map.Plan.Hallways.Exists(hallway =>
            hallway.IsLanding == isStairwell && hallway.Squares.Intersect(map.GetStairs(hallway.Floor)).Count() > 1)));

        // Types without hallways have stairwells too.
        Assert.Contains(Maps.Value, map => map.Rules.HallwayWidth.Max is null && map.Plan.Hallways.Count > 0);
    }

    [Fact]
    public void Stairs_keep_the_spot_that_was_chosen_before_the_rooms() => CheckAll(map =>
    {
        (MapDraft draft, FloorStack stack) = PlaceFloors(map);

        Assert.All(draft.Stairs, stairs => Assert.All([stairs.Key, stairs.Key + 1], floor =>
        {
            // The corner is as far from the stairs as it was, wherever the floor ended up.
            FloorLayout layout = stack.Layouts[floor];
            PlacedLink link = layout.Links[stairs.Key];
            Assert.Contains(layout.Space, space => stairs.Value.Place(space).LowerEntrance.SequenceEqual(link.LowerEntrance)
                && stairs.Value.Place(space).UpperEntrance.SequenceEqual(link.UpperEntrance));
        }));
    });

    [Fact]
    public void All_kinds_of_stairs_are_used()
    {
        List<PlannedStairs> stairs = Maps.Value.SelectMany(map => map.Plan.Stairs).Where(stairs => stairs.Item == "stairs_up").ToList();

        Assert.Contains(stairs, stairs => stairs.Squares.Count == 2);
        Assert.Contains(stairs, stairs => stairs.Squares.Count == 3 && IsStraight(stairs));
        Assert.Contains(stairs, stairs => stairs.Squares.Count == 3 && !IsStraight(stairs));
        Assert.Contains(stairs, stairs => stairs.Squares.Count == 4 && stairs.Entrance.Count == 2);

        static bool IsStraight(PlannedStairs stairs) =>
            SquareGeometry.GetBounds(stairs.Squares.ToHashSet()) is var bounds && (bounds.Width == 1 || bounds.Height == 1);
    }

    /// <remarks>In these houses, the stairs at the bottom and at the top have the same spot, but do not share a floor.</remarks>
    [Theory]
    [InlineData(11)]
    [InlineData(57)]
    public void Stairs_with_the_same_spot_on_other_floors_are_not_mixed_up(long seed)
    {
        GenerationSettings settings = MakeVillage();
        (settings.NumberOfRooms, settings.BottomFloor, settings.TopFloor, settings.HiddenFloors) = (8, -1, 2, []);
        TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
        rules.FloorLinks = rules.LargestFloorLinks = [new FloorLinkEntry { Item = FloorLink.Stairs, Drawing = ["mE.", "U", "."] }];
        MapPlannerService planner = new(seed, settings, rules);
        Map map = new(seed, settings, rules, planner.Plan(), planner.Warnings);

        Assert.Equal(3, map.Plan.Stairs.Count(stairs => stairs.Item == "stairs_up"));
        CheckLinks(map);
        CheckStairs(map);
    }

    [Fact]
    public void Ladders_are_only_in_a_dead_end_with_a_warning() => CheckAll(map => Assert.All(
        map.Plan.Stairs.Where(stairs => stairs.Squares.Count == 1), ladder =>
        {
            Point square = Assert.Single(ladder.Squares);
            PlannedRoom? room = map.GetRooms(ladder.Floor).SingleOrDefault(room => room.Squares.Contains(square));
            bool isOnHiddenFloor = map.GetNormalRooms(ladder.Floor).Count == 0;

            // The end of a secret ladder can be in any normal room.
            Assert.True(room is null
                ? map.GetHallways(ladder.Floor).Exists(hallway => hallway.Squares.Contains(square))
                : isOnHiddenFloor || map.IsOpen(room) || (!room.IsSecret && (ladder.Item.StartsWith("secret_ladder") || map.HasDeadEndWarning(ladder))));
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

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_secret_exit_is_in_a_secret_room_on_a_hidden_floor_below_the_others(int? bottomFloor)
    {
        for (long seed = 1; seed <= 15; seed++)
        {
            GenerationSettings settings = MakeVillage();
            (settings.SecretExit, settings.BottomFloor, settings.NumberOfRooms) = (true, bottomFloor, 6);
            TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
            MapPlannerService planner = new(seed, settings, rules);
            Map map = new(seed, settings, rules, planner.Plan(), planner.Warnings);

            PlannedRoom room = Assert.Single(map.GetRooms(map.Plan.BottomFloor));
            PlannedConnection exit = Assert.Single(room.Connections);
            Assert.True(room.IsSecret && room.Floor == (bottomFloor ?? settings.BottomFloor) - 1);
            Assert.Equal("secret_exit", exit.Door);
            Assert.Contains(Assert.Single(exit.Squares), room.WallSquares);
            Assert.Single(map.Plan.Rooms.SelectMany(other => other.Connections), door => door.Door == "secret_exit");
            Assert.Equal(Describe(map.Plan), Describe(Rerun(map)));
        }
    }

    [Theory]
    [InlineData(null, -1)]
    [InlineData(0, -1)]
    [InlineData(null, -2)]
    public void A_secret_exit_works_if_only_some_secret_rooms_can_be_underground(int? bottomFloor, int highestFloor)
    {
        for (long seed = 1; seed <= 15; seed++)
        {
            GenerationSettings settings = MakeVillage();
            (settings.SecretExit, settings.BottomFloor, settings.NumberOfSecretRooms) = (true, bottomFloor, 1);
            TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
            RoomRules underground = rules.Rooms.Single(room => room.IsSecret);
            RoomRules above = JsonConvert.DeserializeObject<RoomRules>(JsonConvert.SerializeObject(underground))!;
            (above.Purpose, above.OnFloors) = ("SecretAttic", new IntRange { Min = 0 });
            underground.OnFloors = new IntRange { Max = highestFloor };
            rules.Rooms.Add(above);

            MapPlan plan = new MapPlannerService(seed, settings, rules).Plan();

            PlannedRoom room = Assert.Single(plan.Rooms, room => room.Floor == plan.BottomFloor);
            Assert.Equal(underground.Purpose, room.Purpose);
            Assert.Equal("secret_exit", Assert.Single(room.Connections).Door);
        }
    }

    [Fact]
    public void The_same_seed_gives_the_same_map_also_from_the_resolved_settings() => Check(Maps.Value.Take(300).ToList(), map =>
    {
        (GenerationSettings settings, TypeRules rules) = MakeVaried(map.Seed);

        Assert.Equal(Describe(map.Plan), Describe(new MapPlannerService(map.Seed, settings, rules).Plan()));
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
                new MapPlannerService(seed, settings, SettingsService.Resolve(seed, settings, RulesFolder.Shipped)).Plan());
            Assert.True(error is ArgumentException or MapPlanningException { InnerException: ArgumentException }, error.ToString());
        }
    }

    [Fact]
    public void A_floor_shape_without_an_open_room_gives_an_error()
    {
        (GenerationSettings settings, TypeRules rules) = MakeCrypt();
        rules.Rooms.ForEach(room => room.PassThrough = false);
        settings.FloorShape = FloorShape.LShape;

        Assert.Throws<ArgumentException>(new MapPlannerService(1, settings, rules).Plan);
    }

    private static GenerationSettings MakeVillage() => new() { Type = "Village", ConnectionType = ConnectionType.Adjacent };

    /// <summary>Villages, noble houses and crypts with other room counts, floor shapes and secrets for each seed.</summary>
    private static (GenerationSettings, TypeRules) MakeVaried(long seed)
    {
        // One of 7 for the rooms and one of 5 for the shape, so every pair comes up.
        (GenerationSettings settings, TypeRules rules) = seed % 4 == 0 ? MakeCrypt() : MakeHouse(seed, seed % 4 == 1 ? "NobleHouse" : "Village");

        // A noble house has more required rooms.
        settings.NumberOfRooms = new int?[] { null, 3, 4, 5, 6, 9, 12 }[seed % 7] + (settings.Type == "NobleHouse" ? 4 : 0);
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

        static (GenerationSettings, TypeRules) MakeHouse(long seed, string type)
        {
            GenerationSettings settings = MakeVillage();
            settings.Type = type;
            return (settings, SettingsService.Resolve(seed, settings, RulesFolder.Shipped));
        }
    }

    private static (GenerationSettings, TypeRules) MakeStairsOnly(long seed, Size? size)
    {
        GenerationSettings settings = MakeVillage();
        (settings.TopFloor, settings.MapHorizontalSize, settings.MapVerticalSize) = (1, size?.Width, size?.Height);
        TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
        rules.FloorLinks = rules.LargestFloorLinks = [new FloorLinkEntry { Item = FloorLink.Stairs }];

        // A dead end never has stairs, whatever it allows.
        rules.Rooms.Where(room => !room.PassThrough).ToList().ForEach(room => room.AllowStairs = true);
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

        RoomRules cell = TestFloors.MakeRoom("Cell", passThrough: false, count: null, floor: null);
        cell.MaxPerFloor = 2;

        TypeRules rules = new()
        {
            NumberOfRooms = [new RoomCountGroup { Min = 4, Max = 9 }],
            BottomFloor = new IntRange { Min = -2, Max = -1 },
            TopFloor = new IntRange { Min = 0, Max = 1 },
            LargestFloorLevel = -1,
            MinRoomsForHallway = 4,
            ConnectionTypes = [ConnectionType.Adjacent],
            UndergroundConnectionTypes = [ConnectionType.Adjacent],
            FloorLinks = [new FloorLinkEntry { Item = FloorLink.Stairs }, new FloorLinkEntry { Item = FloorLink.Ladder }],
            Doors = ["door", "double_door"],
            Rooms =
            [
                TestFloors.MakeRoom("Entry", passThrough: true, count: 1, floor: 0), tomb,
                TestFloors.MakeRoom("Chamber", passThrough: true, count: null, floor: null),
                cell, TestFloors.MakeHall(), secret
            ]
        };
        return (new GenerationSettings { Type = "Crypt", ConnectionType = ConnectionType.Adjacent }, rules);
    }

    /// <param name="canFail">Whether maps that say that their rooms do not fit are left out.</param>
    private static List<Map> PlanAll(int count, Func<long, (GenerationSettings, TypeRules)> make, bool canFail = false) =>
        Enumerable.Range(1, count).AsParallel().AsOrdered().Select(seed =>
        {
            (GenerationSettings settings, TypeRules rules) = make(seed);
            MapPlannerService planner = new(seed, settings, rules);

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
        PlannedRoom start = Assert.Single(map.Plan.Rooms, room => map.Rules.GetRoom(room.Purpose).HasEntrance
            && room.Connections.Exists(door => door.LeadsTo == ConnectionTarget.Outside));
        Assert.Equal(0, start.Floor);

        // Rooms and hallways.
        HashSet<object> reached = [start];
        Queue<object> next = new(reached);

        while (next.TryDequeue(out object? current))
        {
            PlannedRoom? room = current as PlannedRoom;

            foreach (object other in GetNeighbors(current))
            {
                // Only a secret room or a hidden floor can be behind a dead end, unless it has a ladder that fits nowhere else.
                bool canPass = room is null || map.IsOpen(room)
                    || (!room.IsSecret && (other is PlannedRoom { IsSecret: true } || map.GetStairs(room).Exists(map.HasDeadEndWarning)));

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

        // Everything with the other side of a door, and what is at the other end of the stairs.
        IEnumerable<object> GetNeighbors(object area)
        {
            (int floor, List<PlannedConnection> doors, HashSet<Point> squares) = area is PlannedRoom room
                ? (room.Floor, room.Connections, room.Squares)
                : (((PlannedCorridor)area).Floor, ((PlannedCorridor)area).Connections, ((PlannedCorridor)area).Squares);

            IEnumerable<object> behindDoors = map.GetRooms(floor).Where(other => HaveDoor(other.Connections)).Cast<object>()
                .Concat(map.GetHallways(floor).Where(other => HaveDoor(other.Connections)));
            IEnumerable<object> behindStairs = map.Plan.Stairs
                .Where(stairs => stairs.Floor == floor && stairs.Squares.All(squares.Contains))
                .Select(stairs => (object?)map.GetRooms(stairs.LeadsToFloor)
                    .SingleOrDefault(other => stairs.Squares.All(other.Squares.Contains))
                    ?? map.GetHallways(stairs.LeadsToFloor).Single(other => stairs.Squares.All(other.Squares.Contains)));
            return behindDoors.Concat(behindStairs);

            // Doors that lead outside have no other side.
            bool HaveDoor(List<PlannedConnection> others) => doors.Exists(door => others.Exists(other => AreSideBySide(door, other)));
        }
    }

    /// <summary>Whether these are the two sides of one door.</summary>
    private static bool AreSideBySide(PlannedConnection door, PlannedConnection other) =>
        door.LeadsTo != ConnectionTarget.Outside && other.LeadsTo != ConnectionTarget.Outside && door.Door == other.Door
        && door.Squares.Count == other.Squares.Count
        && SquareGeometry.Directions.Any(step => door.Squares.TrueForAll(square => other.Squares.Contains(square + step)));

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

            // Stairs are entered from different ends. A ladder has no entrance.
            Assert.Equal(up.Squares.Count > 1, up.Entrance.Count > 0);
            Assert.Equal(up.Entrance.Count, down.Entrance.Count);
            Assert.Subset(up.Squares.ToHashSet(), up.Entrance.Concat(down.Entrance).ToHashSet());
            Assert.Empty(up.Entrance.Intersect(down.Entrance));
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
            Assert.InRange(stairs.Squares.Count, 2, 6);
            Assert.Equal(stairs.Entrance.Count, stairs.InFront.Count);
            Assert.Empty(stairs.InFront.Intersect(map.GetStairs(stairs.Floor)));
            PlannedRoom? room = map.GetRooms(stairs.Floor).SingleOrDefault(room => map.GetStairs(room).Contains(stairs));

            if (room is not null)
            {
                Assert.Subset(room.Squares, stairs.InFront.ToHashSet());
                Assert.True(map.Rules.GetRoom(room.Purpose) is { PassThrough: true, AllowStairs: true });
                return;
            }

            PlannedCorridor hallway = Assert.Single(map.GetHallways(stairs.Floor), hallway => stairs.Squares.All(hallway.Squares.Contains));
            Assert.Subset(hallway.Squares, stairs.InFront.ToHashSet());
            Assert.True(hallway.Squares.Count >= 6);
        });

    private static void CheckDoors(Map map) => Assert.All(map.Floors, floor =>
    {
        IEnumerable<PlannedConnection> doors = map.GetRooms(floor).SelectMany(room => room.Connections)
            .Concat(map.GetHallways(floor).SelectMany(hallway => hallway.Connections));
        Assert.Empty(doors.SelectMany(door => door.Squares).Intersect(map.GetStairs(floor)));
    });

    /// <summary>Every square of each room and hallway on a floor.</summary>
    private static List<HashSet<Point>> GetAreas(Map map, int floor) =>
    [
        .. map.GetRooms(floor).Select(room => room.Squares),
        .. map.Plan.Hallways.Where(hallway => hallway.Floor == floor).Select(hallway => hallway.Squares)
    ];

    /// <summary>Every square of the rooms, paddings and hallways on a floor, walls included.</summary>
    private static HashSet<Point> GetBuilt(Map map, int floor, bool hasLandings = true) =>
    [
        .. map.GetRooms(floor).SelectMany(room => room.Squares),
        .. SquareGeometry.GetSquares(GetPaddings(map, floor)),
        .. map.GetHallways(floor).Where(hallway => hasLandings || !map.IsLadderLanding(hallway)).SelectMany(hallway => hallway.Squares)
    ];

    /// <summary>What a floor covers, with the solid wall between its rooms.</summary>
    private static HashSet<Point> GetBuiltAndSolid(Map map, int floor) =>
        [.. GetBuilt(map, floor), .. map.Plan.SolidWalls.Where(wall => wall.Floor == floor).SelectMany(wall => wall.Squares)];

    /// <summary>The largest floor at its final size, before anything was cut off and the walls were split.</summary>
    private static FloorLayout PlaceLargestFloor(Map map)
    {
        (MapDraft draft, FloorStack stack) = PlaceFloors(map);
        return stack.Layouts[draft.LargestFloor];
    }

    /// <summary>Every floor at its final size, before they are linked.</summary>
    private static (MapDraft, FloorStack) PlaceFloors(Map map)
    {
        (GenerationSettings settings, TypeRules rules) = (SharedWallSizes.Enlarge(map.Settings), SharedWallSizes.Enlarge(map.Rules));
        FloorGenerators generators = FloorGenerators.Choose(map.Seed, settings, rules);
        MapRooms rooms = new RoomChoiceService(map.Seed, settings, rules, generators, []).ChooseRooms();
        return new RoomPlacementService(map.Seed, settings, rules, generators, []).PlaceRooms(rooms);
    }

    private static MapPlan Rerun(Map map)
    {
        GenerationSettings resolved = JsonConvert.DeserializeObject<GenerationSettings>(JsonConvert.SerializeObject(map.Settings))!;
        return new MapPlannerService(map.Seed, resolved, map.Rules).Plan();
    }

    private static List<Rectangle> GetPaddings(Map map, int floor) =>
        map.Plan.Paddings.Where(padding => padding.Floor == floor).Select(padding => padding.Bounds).ToList();

    /// <param name="over">How many squares each side can be over the range.</param>
    private static bool IsInRange(RoomRules rule, Size size, int over = 0) =>
        Math.Min(size.Width, size.Height) is var shortSide && Math.Max(size.Width, size.Height) is var longSide
        && shortSide >= rule.ShortSide.Min && shortSide <= rule.ShortSide.Max + over
        && longSide >= rule.LongSide.Min && longSide <= rule.LongSide.Max + over;

    /// <summary>Recognizes the shape of a floor by which squares it leaves empty.</summary>
    /// <param name="area">The squares that are looked at. A landing can stick out of them.</param>
    private static FloorShape ReadShape(HashSet<Point> used, Rectangle area)
    {
        // Each row and column in short, such as "#.#" for one that has a gap between two filled parts. The wings of a UShape
        // can stand further in than its middle part, which gives ".#.#.".
        List<string> lines =
        [
            .. Enumerable.Range(area.Y, area.Height).Select(y => Shorten(Enumerable.Range(area.X, area.Width).Select(x => new Point(x, y)))),
            .. Enumerable.Range(area.X, area.Width).Select(x => Shorten(Enumerable.Range(area.Y, area.Height).Select(y => new Point(x, y))))
        ];
        return lines.Exists(line => line.Contains("#.#")) ? FloorShape.UShape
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
            foreach (Point other in SquareGeometry.Directions.Select(step => square + step).Where(left.Remove))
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
