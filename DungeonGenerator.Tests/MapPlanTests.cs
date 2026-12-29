using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

public class MapPlanTests
{
    /// <summary>Later tests compare plans as JSON, so everything in a plan has to show up there.</summary>
    [Fact]
    public void A_plan_keeps_every_value_as_JSON()
    {
        MapPlan plan = new()
        {
            Width = 12,
            Height = 8,
            BottomFloor = -1,
            TopFloor = 2,
            Rooms =
            {
                new PlannedRoom
                {
                    Id = 1,
                    Name = "Den1",
                    Purpose = "Den",
                    Floor = 1,
                    IsSecret = true,
                    Bounds = new Rectangle(1, 2, 3, 4),
                    Shape = RoomShape.LShape,
                    Squares = { new Point(1, 2), new Point(2, 2) },
                    FloorSquares = { new Point(2, 2) },
                    WallSquares = { new Point(1, 2) },
                    OutsideWalls = { new Point(1, 3) },
                    Connections =
                    {
                        new PlannedConnection
                        {
                            Door = "double_door",
                            Squares = { new Point(3, 3), new Point(3, 4) },
                            LeadsTo = ConnectionTarget.Room,
                            RoomId = 2
                        }
                    }
                }
            },
            Paddings = { new PlannedPadding { Floor = 1, Bounds = new Rectangle(5, 6, 4, 5) } },
            Corridors = { new PlannedCorridor { Floor = -1, Width = 2, IsHorizontal = true, Squares = { new Point(7, 7) } } },
            Hallways =
            {
                new PlannedCorridor
                {
                    Name = "Hallway1", Floor = 1, Width = 1, Squares = { new Point(4, 4) }, WallSquares = { new Point(4, 5) }
                }
            },
            Stairs =
            {
                new PlannedStairs
                {
                    Item = "ladder_up", Floor = -1, LeadsToFloor = 1, Squares = { new Point(9, 9) }
                }
            }
        };

        MapPlan copy = JsonConvert.DeserializeObject<MapPlan>(JsonConvert.SerializeObject(plan))!;

        Assert.Equivalent(plan, copy, strict: true);
    }

    [Fact]
    public void Each_kind_of_room_is_counted_on_its_own()
    {
        MapPlan plan = new()
        {
            Rooms =
            {
                new PlannedRoom { Id = 4, Purpose = "Den", Floor = -1 },
                new PlannedRoom { Id = 1, Purpose = "Den" },
                new PlannedRoom { Id = 2, Purpose = "Attic", Floor = 1 }
            },
            Hallways = { new PlannedCorridor { Floor = 1 }, new PlannedCorridor { IsLanding = true } }
        };

        plan.SetNames();

        // By their ID, whatever their floor and order.
        Assert.Equal(["Den2", "Den1", "Attic1"], plan.Rooms.Select(room => room.Name));
        Assert.Equal(["Hallway1", "Hallway2"], plan.Hallways.Select(hallway => hallway.Name));
    }
}
