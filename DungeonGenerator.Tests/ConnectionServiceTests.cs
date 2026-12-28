using System.Drawing;

namespace DungeonGenerator.Tests;

public class ConnectionServiceTests
{
    [Theory]
    [InlineData(1, "ladder_up")]
    [InlineData(2, "stairs_up")]
    public void A_ladder_is_used_where_stairs_do_not_fit(int sharedSquares, string item)
    {
        // The upper room only overlaps the lower one in part.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [FloorLink.Stairs];
        MapPlan plan = MakePlan((0, new Rectangle(0, 0, 6, 6)), (1, new Rectangle(4 - sharedSquares, 3, 6, 6)));
        plan.Rooms[1].Squares.RemoveWhere(square => square.Y > 5);

        Connect(rules, plan, largest: 0);

        Assert.Equal(item, plan.Stairs[0].Item);
    }

    [Fact]
    public void Stairs_leave_a_place_for_the_next_ones()
    {
        // The middle floor shares its only two squares with both of the others.
        TypeRules rules = TestFloors.MadeUpRules();
        rules.FloorLinks = [FloorLink.Stairs];

        for (long seed = 0; seed < 50; seed++)
        {
            Rectangle small = new(0, 0, 4, 3);
            MapPlan plan = MakePlan((0, small), (1, small), (2, small));
            Connect(rules, plan, largest: 0, seed);

            Assert.Equal(4, plan.Stairs.Count);
            Assert.Equal(2, plan.Stairs.Where(end => end.Floor == 1).SelectMany(end => end.Squares).Distinct().Count());
        }
    }

    private static MapPlan MakePlan(params (int Floor, Rectangle Bounds)[] rooms) => new()
    {
        BottomFloor = 0,
        TopFloor = rooms.Max(room => room.Floor),
        Rooms = rooms.Select((room, index) => new PlannedRoom
        {
            Id = index + 1, Purpose = "Chamber", Floor = room.Floor, Bounds = room.Bounds,
            Squares = SquareGeometry.GetSquares([room.Bounds])
        }).ToList()
    };

    private static void Connect(TypeRules rules, MapPlan plan, int largest, long seed = 1)
    {
        GenerationSettings settings = new() { ConnectionType = ConnectionType.Adjacent };
        ConnectionService connections = new(seed, largest, rules, FloorGenerators.Choose(seed, settings, rules), plan);
        connections.AddStairs();
        connections.AddDoors();
        connections.ShortenCorridors();
        connections.FinishOutside();
    }
}
