using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>Windows on the saved houses, and the sharing of the maximum on a made-up room.</summary>
public class WindowPlacingServiceTests
{
    private const int Seeds = 4;

    /// <summary>
    /// Every room and hallway of the houses with its windows, for a few seeds. Once with the shipped rules, and once
    /// without limits, so that rooms such as a storage get windows too.
    /// </summary>
    private static readonly Lazy<List<Place>> Places = new(() =>
        (from seed in Enumerable.Range(1, Seeds)
         from hasLimits in new[] { true, false }
         from house in TestHouse.LoadAll()
         from place in PlaceWindows(house, seed, hasLimits)
         select place).ToList());

    /// <summary>A room or hallway of a house.</summary>
    /// <param name="Squares">Every square of it.</param>
    private sealed record Place(
        string Name, MapPlan Plan, TypeRules Rules, int Floor, bool IsSecret, HashSet<Point> Squares, List<Point> OutsideWalls,
        List<PlannedObject> Windows, int? Max, List<WindowSize> Sizes)
    {
        public List<int> AllowedSizes => Sizes.Count > 0 ? Sizes.Select(size => size.Size).ToList() : [1, 2, 3, 4];

        /// <summary>The free squares in line without a gap, together with the wall they are in.</summary>
        public List<(object Wall, List<Point> Squares)> GetRows()
        {
            List<Point> stairs = Plan.Stairs.Where(end => end.Floor == Floor).SelectMany(end => end.Squares).ToList();
            List<Point> doors = Plan.Rooms.Where(room => room.Floor == Floor).SelectMany(room => room.Connections)
                .Concat(Plan.Hallways.Where(hallway => hallway.Floor == Floor).SelectMany(hallway => hallway.Connections))
                .SelectMany(door => door.Squares).ToList();

            // No room in the houses with windows has two walls in one line that face the same way.
            return (from square in OutsideWalls.Except(doors).Except(stairs)
                    let steps = SquareGeometry.Directions.Where(step => !Squares.Contains(square + step)).ToList()
                    where steps.Count == 1 // Two walls meet in a corner.
                    let step = steps[0]
                    group square by (step, step.Width != 0 ? square.X : square.Y) into wall
                    from row in SquareGeometry.GetPieces([.. wall])
                    select ((object)wall.Key, row.OrderBy(square => square.X).ThenBy(square => square.Y).ToList())).ToList();
        }
    }

    private static List<Place> PlaceWindows(TestHouse house, long seed, bool hasLimits)
    {
        (string name, TypeRules rules, MapPlan plan) = house;

        if (!hasLimits)
        {
            rules.Hallway.MaxWindows = null;
            rules.Hallway.WindowSizes = [];
            rules.Rooms.ForEach(room => (room.MaxWindows, room.WindowSizes) = (null, []));
        }

        // The saved houses have windows. Without this, a room that is skipped would keep them.
        plan.Rooms.ForEach(room => room.Windows = []);
        plan.Hallways.ForEach(hallway => hallway.Windows = []);
        new WindowPlacingService(seed, rules, plan).PlaceWindows();
        return
        [
            .. from room in plan.Rooms
               let rule = rules.GetRoom(room.Purpose)
               select new Place($"{name}, seed {seed}, {room.Purpose} {room.Id}", plan, rules, room.Floor, room.IsSecret,
                   room.Squares, room.OutsideWalls, room.Windows, rule.MaxWindows, rule.WindowSizes),
            .. from hallway in plan.Hallways
               select new Place($"{name}, seed {seed}, hallway on floor {hallway.Floor}", plan, rules, hallway.Floor, false,
                   hallway.Squares, hallway.OutsideWalls, hallway.Windows, rules.Hallway.MaxWindows, rules.Hallway.WindowSizes)
        ];
    }

    [Fact]
    public void Windows_are_only_on_free_squares_of_floor_0_and_up() => Assert.All(Places.Value, place =>
    {
        if (place.Windows.Count == 0)
        {
            return;
        }

        Assert.True(place.Floor >= 0 && !place.IsSecret, place.Name);
        List<Point> squares = place.Windows.SelectMany(window => window.Squares).ToList();
        Assert.Empty(squares.Except(place.GetRows().SelectMany(row => row.Squares)));
        Assert.Equal(squares.Count, squares.Distinct().Count());
        Assert.All(place.Windows, window => Assert.Contains(window.Item, place.Rules.Windows));
    });

    [Fact]
    public void The_maximum_is_never_exceeded() => Assert.All(Places.Value, place =>
        Assert.True(place.Windows.Sum(window => window.Squares.Count) <= (place.Max ?? int.MaxValue), place.Name));

    [Fact]
    public void Windows_of_a_wall_have_one_size_and_are_spread_evenly() => Assert.All(Places.Value, place =>
    {
        foreach (var wall in place.GetRows().GroupBy(row => row.Wall, row => row.Squares))
        {
            List<int> sizes = place.Windows.Where(window => wall.Any(row => row.Contains(window.Squares[0])))
                .Select(window => window.Squares.Count).Distinct().ToList();
            Assert.True(sizes.Count <= 1 && sizes.TrueForAll(place.AllowedSizes.Contains), place.Name);

            foreach (List<Point> row in wall)
            {
                // Where the windows of this row start and end. A window with a gap in it would not match its size.
                List<(int Start, int End)> windows = place.Windows.Where(window => row.Contains(window.Squares[0]))
                    .Select(window => (window.Squares.Min(row.IndexOf), window.Squares.Max(row.IndexOf))).Order().ToList();

                if (windows.Count == 0)
                {
                    continue;
                }

                Assert.All(windows, window => Assert.Equal(sizes[0], window.End - window.Start + 1));
                List<int> gaps = windows.Zip(windows.Skip(1), (first, second) => second.Start - first.End - 1).Distinct().ToList();
                (int before, int after) = (windows[0].Start, row.Count - 1 - windows[^1].End);
                Assert.True(gaps.Count <= 1 && gaps.TrueForAll(gap => gap >= 1), place.Name);
                Assert.True(Math.Abs(before - after) <= 1, place.Name);
                Assert.True(gaps.TrueForAll(gap => gap == 1 || Math.Min(before, after) >= gap), place.Name);
            }
        }
    });

    [Fact]
    public void Every_place_with_space_for_a_window_gets_one() => Assert.All(Places.Value, place =>
    {
        int smallest = place.AllowedSizes.Min();
        bool hasSpace = place.Floor >= 0 && !place.IsSecret && place.Rules.Windows.Count > 0
            && (place.Max ?? int.MaxValue) >= smallest && place.GetRows().Exists(row => row.Squares.Count >= smallest);

        Assert.True(hasSpace == place.Windows.Count > 0, place.Name);
    });

    [Fact]
    public void The_same_seed_gives_the_same_windows()
    {
        Assert.Equal(GetWindows(1), GetWindows(1));
        Assert.NotEqual(GetWindows(1), GetWindows(2));

        static string GetWindows(long seed) => JsonConvert.SerializeObject(TestHouse.LoadAll()
            .SelectMany(house => PlaceWindows(house, seed, hasLimits: true)).Select(place => place.Windows));
    }

    [Fact]
    public void The_maximum_is_shared_by_the_free_squares_of_each_wall()
    {
        // Both walls have space for more than their share.
        List<(int Top, int Left)> placed = CountInRoom(max: 6, size: 2, top: Enumerable.Range(1, 8), left: Enumerable.Range(1, 16));
        Assert.Equal((2, 4), (placed.Max(windows => windows.Top), placed.Max(windows => windows.Left)));

        // 7 is shared as 3.5 and 3.5, and none of it is lost.
        placed = CountInRoom(max: 7, size: 1, top: Enumerable.Range(1, 16), left: Enumerable.Range(1, 16));
        Assert.Equal(7, placed.Max(windows => windows.Top + windows.Left));
    }

    [Fact]
    public void One_wall_gets_the_whole_maximum_if_every_share_is_too_small()
    {
        Assert.All(CountInRoom(max: 3, size: 3, top: Enumerable.Range(1, 5), left: Enumerable.Range(1, 6)),
            windows => Assert.Equal((0, 3), windows));

        // The left wall has more free squares, but no two of them are next to each other.
        Assert.All(CountInRoom(max: 2, size: 2, top: [1, 2], left: [1, 3, 5, 7]),
            windows => Assert.Equal((2, 0), windows));

        Assert.All(CountInRoom(max: 2, size: 3, top: Enumerable.Range(1, 5), left: []),
            windows => Assert.Equal((0, 0), windows));
    }

    [Fact]
    public void Equal_walls_do_not_always_win_or_lose()
    {
        IEnumerable<int> wall = Enumerable.Range(1, 5);

        // First by rounding, then because no share is large enough.
        Assert.Equal([(0, 1), (1, 0)], CountInRoom(max: 1, size: 1, top: wall, left: wall).Distinct().Order());
        Assert.Equal([(0, 2), (2, 0)], CountInRoom(max: 2, size: 2, top: wall, left: wall).Distinct().Order());
    }

    [Theory]
    [InlineData(6, 4, 1)]
    [InlineData(8, 4, 4)] // A second window does not fit in the first row.
    public void Two_windows_go_to_two_rows(int first, int second, int size)
    {
        WindowWall wall = new([MakeRow(0, first), MakeRow(first + 2, second)]);

        List<List<Point>> windows = wall.Place(new SeededRandom(1), size, 2);

        Assert.Single(windows, window => window[0].X < first);
    }

    [Fact]
    public void Equal_rows_do_not_always_win_or_lose()
    {
        WindowWall wall = new([MakeRow(0, 4), MakeRow(5, 4)]);

        IEnumerable<bool> isFirst = Enumerable.Range(1, 50)
            .Select(seed => wall.Place(new SeededRandom(seed), size: 1, count: 1).Single()[0].X < 4);

        Assert.Equal([false, true], isFirst.Distinct().Order());
    }

    private static List<Point> MakeRow(int start, int length) =>
        Enumerable.Range(start, length).Select(x => new Point(x, 0)).ToList();

    [Fact]
    public void A_size_with_more_weight_is_rolled_more_often()
    {
        List<WindowSize> sizes = [new() { Size = 1, Weight = 1 }, new() { Size = 2, Weight = 9 }];

        List<List<PlannedObject>> placed = PlaceInRoom(max: 4, sizes, top: Enumerable.Range(1, 4), left: []);

        // About 45 of the 50. Without the weights it would be about 25.
        Assert.InRange(placed.Count(windows => windows[0].Squares.Count == 2), 38, 49);
    }

    [Fact]
    public void A_size_with_weight_0_is_never_used() => Assert.All(
        PlaceInRoom(max: 4, [new() { Size = 1, Weight = 0 }], top: Enumerable.Range(1, 4), left: []), Assert.Empty);

    [Fact]
    public void The_number_of_windows_is_rolled_up_to_one_for_every_4_free_squares()
    {
        // 9 squares have space for 5 windows. One for every 4 is 3, rounded up.
        List<(int Top, int Left)> placed = CountInRoom(max: 9, size: 1, top: Enumerable.Range(1, 9), left: []);

        Assert.Equal([1, 2, 3], placed.Select(windows => windows.Top).Distinct().Order());
    }

    [Fact]
    public void Rooms_with_the_same_walls_get_different_windows()
    {
        Assert.NotEqual(GetWindows(id: 1), GetWindows(id: 2));

        static string GetWindows(int id) => JsonConvert.SerializeObject(
            PlaceInRoom(max: 9, [new() { Size = 1 }], top: Enumerable.Range(1, 9), left: [], id));
    }

    [Fact]
    public void Every_kind_of_window_is_used() => Assert.Equal(["battlement", "window"],
        PlaceInRoom(max: 9, [new() { Size = 1 }], top: Enumerable.Range(1, 9), left: [])
            .SelectMany(windows => windows).Select(window => window.Item).Distinct().Order());

    /// <summary>Places windows of one size in the top and left wall of a room, with 50 seeds.</summary>
    /// <returns>How many squares of each wall are windows.</returns>
    private static List<(int Top, int Left)> CountInRoom(int max, int size, IEnumerable<int> top, IEnumerable<int> left) =>
        PlaceInRoom(max, [new() { Size = size }], top, left).Select(windows =>
        {
            List<Point> squares = windows.SelectMany(window => window.Squares).ToList();
            return (squares.Count(square => square.Y == 0), squares.Count(square => square.X == 0));
        }).ToList();

    /// <summary>Places windows in the top and left wall of a room, with 50 seeds.</summary>
    /// <param name="top">The free squares, counted from the corner.</param>
    /// <returns>The windows for each seed.</returns>
    private static List<List<PlannedObject>> PlaceInRoom(
        int max, List<WindowSize> sizes, IEnumerable<int> top, IEnumerable<int> left, int id = 1)
    {
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 20, 20));
        room.Id = id;
        room.OutsideWalls = [.. top.Select(x => new Point(x, 0)), .. left.Select(y => new Point(0, y))];
        TypeRules rules = new()
        {
            Windows = ["window", "battlement"],
            Rooms = [new RoomRules { Purpose = "Den", MaxWindows = max, WindowSizes = sizes }]
        };

        return Enumerable.Range(1, 50).Select(seed =>
        {
            new WindowPlacingService(seed, rules, new MapPlan { Rooms = [room] }).PlaceWindows();
            return room.Windows;
        }).ToList();
    }
}
