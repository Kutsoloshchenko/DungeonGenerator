using System.Drawing;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>The floor above and the floor below the normal ones, and the order of the normal floors.</summary>
public class ExtraFloorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(2)]
    public void An_attic_is_on_the_floor_above_the_top_floor(int? topFloor) => Assert.All(Enumerable.Range(1, 15), seed =>
    {
        (MapPlan plan, GenerationSettings settings, _) = Plan(seed, rules => Get(rules, "Attic").Count.Min = 1, topFloor);

        PlannedRoom attic = Assert.Single(plan.Rooms, room => room.Purpose == "Attic");
        Assert.Equal((topFloor ?? settings.TopFloor) + 1, attic.Floor);
        Assert.Equal(attic.Floor, plan.TopFloor);
        Assert.Single(plan.Rooms, room => room.Floor == attic.Floor && !room.IsSecret);
        Assert.DoesNotContain(attic.Floor, settings.HiddenFloors!);
        Assert.Equal(settings.NumberOfRooms, plan.Rooms.Count(room => !room.IsSecret));
    });

    [Fact]
    public void Rooms_that_are_always_at_the_top_share_one_floor() => Assert.All(Enumerable.Range(1, 15), seed =>
    {
        (MapPlan plan, GenerationSettings settings, _) = Plan(seed, rules =>
        {
            Get(rules, "Attic").Count.Min = 1;
            AddLike(rules, "Attic", "Observatory");
        });

        Assert.Equal(["Attic", "Observatory"], plan.Rooms
            .Where(room => room.Floor == settings.TopFloor + 1 && !room.IsSecret).Select(room => room.Purpose).Order());
    });

    [Fact]
    public void A_room_that_is_always_at_the_bottom_is_below_the_bottom_floor() => Assert.All(Enumerable.Range(1, 15), seed =>
    {
        (MapPlan plan, GenerationSettings settings, _) = Plan(seed, rules =>
        {
            RoomRules well = AddLike(rules, "Cellar", "Well");
            (well.Count, well.BottomFloorOnly) = (new IntRange { Min = 1, Max = 1 }, true);
        });

        PlannedRoom room = Assert.Single(plan.Rooms, room => room.Purpose == "Well");
        Assert.Equal(settings.BottomFloor - 1, room.Floor);
        Assert.Single(plan.Rooms, other => other.Floor == room.Floor && !other.IsSecret);
    });

    [Fact]
    public void An_optional_room_that_does_not_fit_is_left_out_with_a_warning()
    {
        (MapPlan plan, GenerationSettings settings, List<string> warnings) = Plan(1, MakeTooLarge, MakeSettings());

        Assert.DoesNotContain(plan.Rooms, room => room.Purpose == "Attic");
        Assert.Equal(1, plan.TopFloor);
        Assert.Contains("Attic did not fit on floor 2 and was left out.", warnings);
        Assert.Equal(JsonConvert.SerializeObject(plan), JsonConvert.SerializeObject(Plan(1, MakeTooLarge, settings).Plan));

        Assert.Throws<ArgumentException>(() => Plan(1, rules =>
        {
            MakeTooLarge(rules);
            Get(rules, "Attic").Count.Min = 1;
        }, MakeSettings()));

        static GenerationSettings MakeSettings() =>
            new() { Type = "Village", TopFloor = 1, NumberOfRooms = 7, MapHorizontalSize = 30, MapVerticalSize = 30 };

        static void MakeTooLarge(TypeRules rules)
        {
            RoomRules attic = Get(rules, "Attic");
            attic.Weight = 100000;
            attic.ShortSide = attic.LongSide = new IntRange { Min = 60, Max = 60 };
        }
    }

    [Fact]
    public void The_resolved_settings_give_the_same_map_with_an_attic_and_a_secret_room()
    {
        int shared = 0;

        for (long seed = 1; seed <= 40; seed++)
        {
            (MapPlan plan, GenerationSettings settings, _) = Plan(seed, MakeAttic);
            shared += plan.Rooms.Count(room => room.Purpose == "Attic"
                && plan.Rooms.Exists(other => other.IsSecret && other.Floor == room.Floor));

            Assert.Equal(JsonConvert.SerializeObject(plan), JsonConvert.SerializeObject(Plan(seed, MakeAttic, settings).Plan));
        }

        Assert.NotEqual(0, shared);

        static void MakeAttic(TypeRules rules) => Get(rules, "Attic").Count.Min = 1;
    }

    [Fact]
    public void A_floor_that_has_to_be_hidden_gets_no_attic() => Assert.All(Enumerable.Range(1, 15), seed =>
    {
        GenerationSettings settings = new() { Type = "Village", TopFloor = 1, HiddenFloors = [2] };
        (MapPlan plan, _, _) = Plan(seed, rules => Get(rules, "Attic").Weight = 1000, settings);

        Assert.True(Assert.Single(plan.Rooms, room => room.Floor == 2).IsSecret);
    });

    [Fact]
    public void A_required_room_on_a_floor_that_has_to_be_hidden_is_an_error()
    {
        GenerationSettings settings = new() { Type = "Village", TopFloor = 1, HiddenFloors = [2] };
        ArgumentException error = Assert.Throws<ArgumentException>(
            () => Plan(1, rules => Get(rules, "Attic").Count.Min = 1, settings));
        Assert.Contains("Attic is required", error.Message);
    }

    [Fact]
    public void A_house_can_have_an_attic_and_a_secret_exit() => Assert.All(Enumerable.Range(1, 15), seed =>
    {
        GenerationSettings settings = new() { Type = "Village", SecretExit = true };
        (MapPlan plan, _, _) = Plan(seed, rules => Get(rules, "Attic").Count.Min = 1, settings);

        Assert.Equal(plan.TopFloor, Assert.Single(plan.Rooms, room => room.Purpose == "Attic").Floor);
        PlannedRoom exit = Assert.Single(plan.Rooms, room => room.Connections.Exists(door => door.Door == "secret_exit"));
        Assert.True(exit.IsSecret);
        Assert.Equal(plan.BottomFloor, exit.Floor);
    });

    [Fact]
    public void Floors_need_less_space_further_from_the_largest_one() => Assert.All(Enumerable.Range(1, 20), seed =>
    {
        TypeRules rules = TestFloors.MadeUpRules();
        (Get(rules, "Cell").ShortSide, Get(rules, "Cell").LongSide) = (new IntRange { Min = 8, Max = 9 }, new IntRange { Min = 9, Max = 9 });
        GenerationSettings settings = new()
        {
            NumberOfRooms = 12, BottomFloor = -2, TopFloor = 3, LargestFloorLevel = 0, NumberOfSecretRooms = 0, HiddenFloors = []
        };
        FloorGenerators generators = FloorGenerators.Choose(seed, settings, rules);
        MapRooms rooms = new RoomChoiceService(seed, settings, rules, generators, []).ChooseRooms();

        Assert.True(GetSpace(1) >= GetSpace(2) && GetSpace(2) >= GetSpace(3) && GetSpace(-1) >= GetSpace(-2));

        int GetSpace(int floor) => rooms.GetRooms(floor).Sum(room => RoomPiece.GetArea(RoomPiece.GetSmallest(rooms.GetRule(room))));
    });

    [Theory]
    [InlineData(50, null, 0)]
    [InlineData(null, 50, 0)]
    [InlineData(80, 80, 1)]
    [InlineData(100, 100, 0)]
    public void Upper_floors_need_as_much_space_as_their_type_says(int? min, int? max, int largest) => Assert.All(Enumerable.Range(1, 20), seed =>
    {
        TypeRules rules = TestFloors.MadeUpRules();
        (Get(rules, "Cell").ShortSide, Get(rules, "Cell").LongSide) = (new IntRange { Min = 7, Max = 9 }, new IntRange { Min = 7, Max = 9 });
        rules.UpperFloorSize = new IntRange { Min = min, Max = max };
        int percent = (min ?? max)!.Value;
        GenerationSettings settings = new()
        {
            NumberOfRooms = 40, BottomFloor = 0, TopFloor = largest + 2, LargestFloorLevel = largest, NumberOfSecretRooms = 0,
            HiddenFloors = []
        };
        MapRooms rooms = new RoomChoiceService(seed, settings, rules, FloorGenerators.Choose(seed, settings, rules), []).ChooseRooms();

        // Rooms are never split, so it is not exact. But no upper floor needs more than the one below it.
        Assert.InRange(GetPercent(largest + 1), percent - 15, Math.Min(100, percent + 15));
        Assert.InRange(GetPercent(largest + 2), percent - 15, Math.Min(100, percent + 15));

        int GetPercent(int floor) => 100 * rooms.GetSpace(rooms.GetRooms(floor)) / rooms.GetSpace(rooms.GetRooms(floor - 1));
    });

    [Fact]
    public void An_upper_floor_only_sticks_out_if_it_is_too_large() => Assert.All(Enumerable.Range(1, 40), seed =>
    {
        (MapPlan plan, _, _) = Plan(seed, rules => Get(rules, "Attic").Count.Min = 1, topFloor: 2);

        for (int floor = 2; floor <= plan.TopFloor; floor++)
        {
            (Rectangle below, Rectangle upper) = (GetBounds(floor - 1), GetBounds(floor));
            Size turned = new(upper.Height, upper.Width);

            // Stairs can keep a floor from being turned. An attic has a ladder, so it always can.
            Assert.True(below.Contains(upper) || !(Fits(upper.Size, below.Size) || (floor == plan.TopFloor && Fits(turned, below.Size))));
        }

        Rectangle GetBounds(int floor) => SquareGeometry.GetBounds(plan.GetUsedSquares(floor));

        static bool Fits(Size upper, Size below) => upper.Width <= below.Width && upper.Height <= below.Height;
    });

    private static RoomRules Get(TypeRules rules, string purpose) => rules.Rooms.Single(room => room.Purpose == purpose);

    /// <summary>Adds a room with the rules of another one.</summary>
    private static RoomRules AddLike(TypeRules rules, string like, string purpose)
    {
        RoomRules room = JsonConvert.DeserializeObject<RoomRules>(JsonConvert.SerializeObject(Get(rules, like)))!;
        room.Purpose = purpose;
        rules.Rooms.Add(room);
        return room;
    }

    private static (MapPlan Plan, GenerationSettings Settings, List<string> Warnings) Plan(
        long seed, Action<TypeRules> change, int? topFloor = null) =>
        Plan(seed, change, new GenerationSettings { Type = "Village", TopFloor = topFloor });

    /// <summary>Plans a village with other rules. The settings are the resolved ones afterwards.</summary>
    private static (MapPlan Plan, GenerationSettings Settings, List<string> Warnings) Plan(
        long seed, Action<TypeRules> change, GenerationSettings settings)
    {
        TypeRules rules = SettingsService.Resolve(seed, settings, RulesFolder.Shipped);
        change(rules);
        MapPlannerService planner = new(seed, settings, rules);
        return (planner.Plan(), settings, planner.Warnings);
    }
}
