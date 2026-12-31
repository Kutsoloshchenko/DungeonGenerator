using System.Drawing;
using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

public class SecretPlacingServiceTests
{
    [Fact]
    public void Secrets_are_in_the_floor_and_walls_of_rooms_and_hallways()
    {
        for (long seed = 1; seed <= 10; seed++)
        {
            MapPlan plan = Generate(seed, 4, 4).Plan!;
            List<PlannedSpace> spaces = plan.GetRoomsAndHallways();

            Assert.Equal(4, spaces.Sum(space => GetSecrets(space, "floor_secret").Count));
            Assert.Equal(4, spaces.Sum(space => GetSecrets(space, "wall_secret").Count));
            Assert.All(spaces, space =>
            {
                List<Point> inFloor = GetSecrets(space, "floor_secret");
                List<Point> inWall = GetSecrets(space, "wall_secret");
                HashSet<Point> decorated = [.. space.Objects[ObjectLayer.WallItems].SelectMany(item => item.Squares)];

                Assert.Equal(inFloor.Count + inWall.Count, inFloor.Concat(inWall).Distinct().Count());
                Assert.All(inFloor, square => Assert.Contains(square, space.Squares.Except(space.WallSquares)));
                Assert.All(inWall, square => Assert.Contains(square, space.WallSquares));
                Assert.DoesNotContain(inWall, square => SquareGeometry.IsCorner(space.Squares, square));
                Assert.Empty(inFloor.Concat(inWall).Intersect(plan.GetStairsSquares(space.Floor)));
                Assert.Empty(inWall.Intersect(space.Windows.SelectMany(window => window.Squares)));
                Assert.Empty(inWall.Intersect(space.Connections.SelectMany(door => door.Squares)));

                // Another place is only used once every decoration hides one. A decoration on a secret door cannot.
                decorated.ExceptWith(space.Connections.SelectMany(door => door.Squares));
                Assert.True(inWall.TrueForAll(decorated.Contains) || decorated.IsSubsetOf(inWall));
            });
        }
    }

    [Fact]
    public void Secrets_change_nothing_else_and_are_the_same_in_a_rerun()
    {
        List<string> rolled = [];

        for (long seed = 1; seed <= 10; seed++)
        {
            GenerationResult result = Generate(seed, null, null);
            GenerationSettings resolved = JsonConvert.DeserializeObject<GenerationSettings>(
                Encoding.UTF8.GetString(result.Files["GenerationSettings.resolved.json"]))!;
            rolled.Add(DescribeSecrets(result));
            Assert.Equal(rolled[^1], DescribeSecrets(RoomGenerator.Generate(seed, resolved, RulesFolder.Shipped)));

            result.Plan!.GetRoomsAndHallways().ForEach(space => space.Objects[ObjectLayer.Secrets].Clear());
            Assert.Equal(JsonConvert.SerializeObject(Generate(seed, 0, 0).Plan), JsonConvert.SerializeObject(result.Plan));
        }

        Assert.True(rolled.Distinct().Count() > 3);

        static string DescribeSecrets(GenerationResult result) => JsonConvert.SerializeObject(
            result.Plan!.GetRoomsAndHallways().Select(space => (space.Name, space.Objects[ObjectLayer.Secrets])));
    }

    [Fact]
    public void Too_many_secrets_give_a_warning() =>
        Assert.Contains(Generate(1, 0, 1000).Warnings, warning => warning.Contains("instead of 1000 of wall_secret"));

    private static GenerationResult Generate(long seed, int? floorSecrets, int? wallSecrets) => RoomGenerator.Generate(
        seed,
        new GenerationSettings { Type = "Village", NumberOfFloorSecrets = floorSecrets, NumberOfWallSecrets = wallSecrets },
        RulesFolder.Shipped);

    private static List<Point> GetSecrets(PlannedSpace space, string item) => space.Objects[ObjectLayer.Secrets]
        .Where(secret => secret.Item == item).Select(secret => Assert.Single(secret.Squares)).ToList();
}
