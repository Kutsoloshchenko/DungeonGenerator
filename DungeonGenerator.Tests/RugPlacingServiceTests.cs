using System.Drawing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonGenerator.Tests;

public class RugPlacingServiceTests
{
    private static readonly Dictionary<string, ObjectRules> Shipped = RuleLoader.LoadObjects(RulesFolder.Shipped);

    [Fact]
    public void Rugs_are_rectangles_away_from_doors_stairs_each_other_and_a_hearth()
    {
        int count = 0;

        for (long seed = 1; seed <= 10; seed++)
        {
            MapPlan plan = Generate(seed, RulesFolder.Shipped);

            Assert.All(plan.GetRoomsAndHallways(), space =>
            {
                List<List<Point>> rugs = space.Objects[ObjectLayer.Rugs].Select(rug => rug.Squares).ToList();
                List<Point> tooClose = space.Objects[ObjectLayer.Furniture].Where(item => item.Item == "hearth")
                    .SelectMany(hearth => SquareGeometry.GetSquaresAround(hearth.Squares, 1)).ToList();
                count += rugs.Count;

                Assert.All(rugs, rug =>
                {
                    Assert.True(SquareGeometry.GetSquaresAround(rug, 0).SetEquals(rug));
                    Assert.Subset(space.Squares.Except(space.Connections.SelectMany(door => door.Squares)).ToHashSet(), rug.ToHashSet());
                    Assert.Empty(rug.Intersect(plan.GetStairsSquares(space.Floor)));
                    Assert.Empty(rug.Intersect(tooClose));
                    Assert.All(rugs.Where(other => other != rug),
                        other => Assert.Empty(SquareGeometry.GetSquaresAround(other, 1).Intersect(rug)));
                });
            });
        }

        Assert.True(count > 10);
    }

    [Fact]
    public void Rugs_change_nothing_else()
    {
        using RulesFolder folder = new();
        JObject type = JObject.Parse(File.ReadAllText(Path.Combine(RulesFolder.Shipped, "Types", "Village.json")));
        type.Descendants().OfType<JProperty>().Where(field => field.Name == "Rugs").ToList().ForEach(field => field.Remove());
        folder.Add("Village", type);
        File.Copy(Path.Combine(RulesFolder.Shipped, "Objects.json"), Path.Combine(folder.FullPath, "Objects.json"));

        for (long seed = 1; seed <= 10; seed++)
        {
            MapPlan with = Generate(seed, RulesFolder.Shipped);
            MapPlan without = Generate(seed, folder.FullPath);

            Assert.All(without.GetRoomsAndHallways(), space => Assert.Empty(space.Objects[ObjectLayer.Rugs]));
            with.GetRoomsAndHallways().ForEach(space => space.Objects[ObjectLayer.Rugs].Clear());
            Assert.Equal(JsonConvert.SerializeObject(without), JsonConvert.SerializeObject(with));
        }
    }

    /// <summary>The head of each bed is at the upper wall of a room of 8 x 8.</summary>
    [Theory]
    [InlineData("single_sleeping_spot", 3, 1, 2, 3, 3)]
    [InlineData("double_sleeping_spot", 3, 2, 2, 4, 3)]
    [InlineData("single_sleeping_spot", 0, 1, 0, 2, 3)]
    public void A_rug_is_one_square_larger_than_the_bed_on_it(string bed, int x, int width, int rugX, int rugWidth, int rugHeight)
    {
        List<PlannedObject> rugs = Place(
            TestRooms.MakeRoom(new(0, 0, 8, 8)), new() { At = RugSpot.Under, Item = bed }, (bed, new(x, 0, width, 2)));

        Assert.Equal(new Rectangle(rugX, 0, rugWidth, rugHeight), GetBounds(Assert.Single(rugs)));
    }

    /// <summary>The table is one square away from a wall with a door in it.</summary>
    [Fact]
    public void A_rug_under_a_table_stops_before_a_door()
    {
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 8, 8));
        room.Connections = [new() { Door = "door", Squares = [new(3, 0)], LeadsTo = ConnectionTarget.Room }];

        Assert.Equal(new Rectangle(2, 1, 4, 3), GetBounds(Assert.Single(Place(
            room, new() { At = RugSpot.Under, Item = "standing_surface" }, ("standing_surface", new(3, 1, 2, 2))))));
    }

    /// <summary>A larger rectangle fits below the doors, but it would leave out the upper half of the table.</summary>
    [Fact]
    public void A_rug_is_smaller_if_only_that_covers_the_whole_table()
    {
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 8, 8));
        room.Connections = [new() { Door = "open_doorway", Squares = [new(2, 0), new(4, 0)], LeadsTo = ConnectionTarget.Room }];

        Assert.Equal(new Rectangle(3, 0, 1, 3), GetBounds(Assert.Single(Place(
            room, new() { At = RugSpot.Under, Item = "standing_surface" }, ("standing_surface", new(3, 0, 1, 2))))));
    }

    [Fact]
    public void A_rug_with_weight_0_is_never_placed() => Assert.Empty(Place(
        TestRooms.MakeRoom(new(0, 0, 8, 8)), new() { At = RugSpot.Middle, Weight = 0 }));

    /// <summary>The hearth is 3 wide, and one row stays free in front of it. A rug of 5 cannot be 2 wide.</summary>
    [Theory]
    [InlineData(9, 2, 3, 3)]
    [InlineData(5, 2, 2, 2)]
    public void A_rug_in_front_of_a_hearth_keeps_its_gap(int size, int y, int width, int height)
    {
        RugEntry entry = new() { At = RugSpot.InFrontOf, Item = "hearth", Size = new() { Min = 4, Max = size } };
        List<Rectangle> rugs = Enumerable.Range(1, 30)
            .Select(seed => GetBounds(Assert.Single(Place(TestRooms.MakeRoom(new(0, 0, 9, 8)), entry, seed, ("hearth", new(3, 0, 3, 1))))))
            .ToList();

        Assert.Contains(rugs, rug => rug.Size == new Size(width, height));
        Assert.All(rugs, rug => Assert.Equal(y, rug.Y));
        Assert.All(rugs, rug => Assert.InRange(rug.Left + rug.Right, 8, 10));
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(2, 0)]
    public void A_runner_is_as_long_as_the_hallway(int width, int count)
    {
        HashSet<Point> squares = SquareGeometry.GetSquares([new(0, 0, 10, width)]);
        PlannedCorridor hallway = new() { Squares = squares, WallSquares = SquareGeometry.GetWallSquares(squares) };
        List<PlannedObject> rugs = Place(hallway, new() { At = RugSpot.Middle });

        Assert.Equal(count, rugs.Count);
        Assert.All(rugs, rug => Assert.Equal(new Rectangle(1, 1, 8, 1), GetBounds(rug)));
    }

    [Fact]
    public void A_rug_in_the_middle_keeps_its_gap_to_the_walls() => Assert.Equal(
        new Rectangle(2, 2, 6, 4),
        GetBounds(Assert.Single(Place(TestRooms.MakeRoom(new(0, 0, 10, 8)), new() { At = RugSpot.Middle, Gap = 1 }))));

    [Fact]
    public void An_entrance_rug_is_only_at_an_outside_door()
    {
        PlannedRoom room = TestRooms.MakeRoom(new(0, 0, 8, 8));
        room.Connections =
        [
            new() { Door = "door", Squares = [new(3, 0)], LeadsTo = ConnectionTarget.Outside },
            new() { Door = "secret_exit", Squares = [new(0, 4)], LeadsTo = ConnectionTarget.Outside },
            new() { Door = "door", Squares = [new(7, 4)], LeadsTo = ConnectionTarget.Room }
        ];

        // Two are wanted, but there is only one place.
        Assert.Equal(new Rectangle(3, 1, 1, 1), GetBounds(Assert.Single(Place(room, new() { At = RugSpot.Entrance }))));
    }

    private static MapPlan Generate(long seed, string rulesPath) =>
        RoomGenerator.Generate(seed, new GenerationSettings { Type = "Village" }, rulesPath).Plan!;

    private static Rectangle GetBounds(PlannedObject rug) => SquareGeometry.GetBounds([.. rug.Squares]);

    private static List<PlannedObject> Place(PlannedSpace space, RugEntry entry, params (string Item, Rectangle Place)[] furniture) =>
        Place(space, entry, 1, furniture);

    /// <summary>Puts two rugs of one kind in a room with this furniture, if there is place for two.</summary>
    private static List<PlannedObject> Place(
        PlannedSpace space, RugEntry entry, long seed, params (string Item, Rectangle Place)[] furniture)
    {
        FurnishedRoom room = new(Shipped, space, []) { Id = 1 };
        furniture.ToList().ForEach(item =>
            room.Add(new FurniturePlace(item.Item, [.. SquareGeometry.GetSquares([item.Place])], [])));
        RoomRules rule = new() { Purpose = "Den", NumberOfRugs = [new() { Min = 2, Max = 2 }], Rugs = [entry] };
        new RugPlacingService(seed, new TypeRules { Rooms = [rule], Hallway = rule }, Shipped, [room]).PlaceRugs();
        return room.Objects[ObjectLayer.Rugs];
    }
}
