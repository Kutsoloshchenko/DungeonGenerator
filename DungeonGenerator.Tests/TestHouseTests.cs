using System.Drawing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonGenerator.Tests;

/// <summary>The saved houses themselves.</summary>
public class TestHouseTests
{
    /// <summary>If this fails after a change of the plan classes, the houses have to be made again.</summary>
    [Fact]
    public void A_house_keeps_everything_when_it_is_loaded() => Assert.All(TestHouse.LoadAll(), house =>
    {
        JToken saved = JObject.Parse(File.ReadAllText(Path.Combine(TestHouse.Folder, $"{house.Name}.json")))["Plan"]!;
        JObject loaded = JObject.FromObject(house.Plan, JsonSerializer.Create(RoomGenerator.SerializerSettings));

        Assert.True(JToken.DeepEquals(saved, loaded), house.Name);
    });

    /// <summary>The houses are finished, so this also shows that no later step changed these squares.</summary>
    [Fact]
    public void Floor_and_wall_squares_match_the_place_of_each_room_and_hallway() => Assert.All(TestHouse.LoadAll(), house =>
    {
        Assert.All(house.Plan.Rooms, room =>
        {
            Assert.NotEmpty(room.FloorSquares);
            Assert.Equal(room.Squares.Where(IsAtWall(room.Squares)).ToHashSet(), room.WallSquares);
            Assert.Equal(room.Squares.Except(room.WallSquares).ToHashSet(), room.FloorSquares);
            Assert.Subset(room.WallSquares, GetOpenings(room.Connections, room.Windows));
        });
        Assert.All(house.Plan.Hallways, hallway =>
        {
            Assert.Equal(hallway.Squares.Where(IsAtWall(hallway.Squares)).ToHashSet(), hallway.WallSquares);
            Assert.Subset(hallway.WallSquares, GetOpenings(hallway.Connections, hallway.Windows));
        });

        static Func<Point, bool> IsAtWall(HashSet<Point> squares) =>
            square => SquareGeometry.Directions.Any(step => !squares.Contains(square + step));

        static HashSet<Point> GetOpenings(List<PlannedConnection> doors, List<PlannedWindow> windows) =>
            [.. doors.SelectMany(door => door.Squares), .. windows.SelectMany(window => window.Squares)];
    });

    /// <summary>A house can become a different one when it is made again.</summary>
    [Fact]
    public void Every_house_shows_what_its_name_says()
    {
        Dictionary<string, MapPlan> plans = TestHouse.LoadAll().ToDictionary(house => house.Name, house => house.Plan);

        Assert.Equal((0, 0), GetFloors("SmallWithOneFloor"));
        Assert.Equal((-1, 1), GetFloors("CellarAndUpperFloor"));
        Assert.Contains(plans["HiddenFloor"].Stairs, stairs => stairs.Item == "secret_ladder_down");
        Assert.Equal(1, CountEmptyCorners("LShape"));
        Assert.Contains(plans["LongHallwayOutside"].Hallways, hallway => hallway.Squares.Count >= 30);
        Assert.Contains(plans["StairsInLanding"].Hallways, hallway => hallway.IsLanding);
        Assert.Contains(plans["CorridorsWithRoundAndCave"].Rooms, room => room.Shape == RoomShape.Round);
        Assert.Contains(plans["CorridorsWithRoundAndCave"].Rooms, room => room.Shape == RoomShape.Cave);

        // The gap of a UShape is in the middle of a side.
        Assert.Equal(0, CountEmptyCorners("UShape"));
        Assert.True(IsEmpty(plans["UShape"], plans["UShape"].Width - 1, plans["UShape"].Height / 2));

        (int, int) GetFloors(string name) => (plans[name].BottomFloor, plans[name].TopFloor);

        int CountEmptyCorners(string name) =>
            (from x in new[] { 0, plans[name].Width - 1 }
             from y in new[] { 0, plans[name].Height - 1 }
             where IsEmpty(plans[name], x, y)
             select x).Count();

        static bool IsEmpty(MapPlan plan, int x, int y) =>
            !plan.Rooms.Exists(room => room.Squares.Contains(new(x, y)))
            && !plan.Paddings.Exists(padding => padding.Bounds.Contains(x, y));
    }
}
