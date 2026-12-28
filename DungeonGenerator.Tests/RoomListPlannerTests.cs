using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

public class RoomListPlannerTests
{
    private const int Seeds = 5000;

    [Fact]
    public void Village_follows_its_type_file()
    {
        for (long seed = 0; seed < Seeds; seed++)
        {
            GenerationSettings settings = new() { Type = "Village" };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);
            List<PlannedRoom> rooms = PlanRooms(seed, settings, rules);

            Assert.InRange(settings.NumberOfRooms!.Value, 3, 15);
            Assert.Equal(settings.NumberOfRooms, rooms.Count(room => !room.IsSecret));
            Assert.Equal(settings.NumberOfSecretRooms, rooms.Count(room => room.IsSecret));
            Assert.Equal(Enumerable.Range(1, rooms.Count), rooms.Select(room => room.Id));

            foreach (RoomRules rule in rules.Rooms.Where(rule => !rule.IsSecret))
            {
                int count = rooms.Count(room => room.Purpose == rule.Purpose);
                Assert.InRange(count, rule.Count.Min ?? 0, rule.Count.Max ?? int.MaxValue);
            }

            Assert.All(rooms, room => Assert.Equal(room.Purpose == "SecretRoom", room.IsSecret));
        }
    }

    [Fact]
    public void Group_rates_match_their_weights()
    {
        List<GenerationSettings> maps = [];

        for (long seed = 0; seed < Seeds; seed++)
        {
            GenerationSettings settings = new() { Type = "Village" };
            PlanRooms(seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));
            maps.Add(settings);
        }

        AssertRate(70, maps, map => map.NumberOfRooms is >= 3 and <= 5);
        AssertRate(25, maps, map => map.NumberOfRooms is >= 6 and <= 9);
        AssertRate(5, maps, map => map.NumberOfRooms is >= 10 and <= 15);
        AssertRate(70, maps, map => map.NumberOfSecretRooms == 0);
        AssertRate(25, maps, map => map.NumberOfSecretRooms == 1);
        AssertRate(5, maps, map => map.NumberOfSecretRooms == 2);
        AssertRate(50, maps, map => map.NumberOfSecretPaddings == 0);
        AssertRate(35, maps, map => map.NumberOfSecretPaddings == 1);
        AssertRate(15, maps, map => map.NumberOfSecretPaddings == 2);
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(12, 3)]
    [InlineData(15, 4)]
    [InlineData(40, 4)]
    public void Bedrooms_scale_with_the_number_of_rooms(int numberOfRooms, int bedrooms)
    {
        GenerationSettings settings = new() { Type = "Village", NumberOfRooms = numberOfRooms };
        TypeRules rules = SettingsResolver.Resolve(1, settings, RulesFolder.Shipped);

        List<PlannedRoom> rooms = PlanRooms(1, settings, rules);

        Assert.Equal(numberOfRooms, rooms.Count(room => !room.IsSecret));
        Assert.Equal(bedrooms, rooms.Count(room => room.Purpose == "Bedroom"));
    }

    [Fact]
    public void Free_places_are_filled_by_weight()
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Often", Weight = 3 },
            new RoomRules { Purpose = "Rarely", Weight = 1 },
            new RoomRules { Purpose = "Never", Weight = 0 },
            new RoomRules { Purpose = "Lounge", Weight = 4, IsHall = true });

        List<PlannedRoom> rooms = PlanRooms(1, new() { NumberOfRooms = 4000 }, rules);

        AssertRate(37.5, rooms, room => room.Purpose == "Often");
        AssertRate(12.5, rooms, room => room.Purpose == "Rarely");

        // A hall is picked like any other room.
        AssertRate(50, rooms, room => room.Purpose == "Lounge");
    }

    [Fact]
    public void Limits_per_map_and_per_floor_are_kept()
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Chapel", Weight = 100, MaxPerFloor = 1 },
            new RoomRules { Purpose = "Tower", Weight = 100, MaxPerFloor = 2, TopFloorOnly = true },
            new RoomRules { Purpose = "Forge", Weight = 100, Count = new IntRange { Min = 1, Max = 2 } },
            new RoomRules { Purpose = "Cell" });

        List<PlannedRoom> rooms = PlanRooms(1, new() { NumberOfRooms = 30 }, rules);

        // The made-up type has four possible floors.
        Assert.Equal(4, rooms.Count(room => room.Purpose == "Chapel"));
        Assert.Equal(2, rooms.Count(room => room.Purpose == "Tower"));
        Assert.Equal(2, rooms.Count(room => room.Purpose == "Forge"));
        Assert.Equal(22, rooms.Count(room => room.Purpose == "Cell"));
    }

    [Fact]
    public void Scaling_rooms_stop_when_there_are_no_places_left()
    {
        TypeRules rules = MadeUpRules(
            new RoomRules { Purpose = "Den", Count = new IntRange { Min = 2 } },
            new RoomRules { Purpose = "Nest", ScalesEvery = 1 });

        List<PlannedRoom> rooms = PlanRooms(1, new() { NumberOfRooms = 3 }, rules);

        Assert.Equal(["Den", "Den", "Nest"], rooms.Select(room => room.Purpose));
    }

    [Fact]
    public void Purposes_without_a_place_on_the_callers_floors_are_not_picked()
    {
        for (long seed = 0; seed < 500; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = "Village", NumberOfRooms = 12, BottomFloor = 0, TopFloor = 0
            };

            List<PlannedRoom> rooms =
                PlanRooms(seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));

            Assert.DoesNotContain(rooms, room => room.Purpose is "Cellar" or "Attic");
        }
    }

    [Fact]
    public void Counts_set_by_the_caller_win()
    {
        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new()
            {
                Type = "Village", NumberOfRooms = 20, NumberOfSecretRooms = 3, NumberOfSecretPaddings = 0
            };

            List<PlannedRoom> rooms =
                PlanRooms(seed, settings, SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped));

            Assert.Equal((20, 3), (rooms.Count(room => !room.IsSecret), rooms.Count(room => room.IsSecret)));
            Assert.Equal(0, settings.NumberOfSecretPaddings);
        }
    }

    [Fact]
    public void The_filled_in_settings_give_the_same_rooms_again()
    {
        for (long seed = 0; seed < 200; seed++)
        {
            GenerationSettings settings = new() { Type = "Village" };
            TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesFolder.Shipped);

            string first = JsonConvert.SerializeObject(PlanRooms(seed, settings, rules));
            string again = JsonConvert.SerializeObject(PlanRooms(seed, settings, rules));

            Assert.Equal(first, again);
        }
    }

    [Fact]
    public void More_rooms_than_the_type_allows_is_an_error()
    {
        TypeRules rules = MadeUpRules(new RoomRules { Purpose = "Den", Count = new IntRange { Max = 4 } });

        Assert.Equal(4, PlanRooms(1, new() { NumberOfRooms = 4 }, rules).Count);
        Assert.Throws<ArgumentException>(() => PlanRooms(1, new() { NumberOfRooms = 5 }, rules));
    }

    [Fact]
    public void Secrets_in_a_type_without_secret_rooms_are_an_error()
    {
        TypeRules rules = MadeUpRules(new RoomRules { Purpose = "Den" });

        Assert.Throws<ArgumentException>(
            () => PlanRooms(1, new() { NumberOfRooms = 2, NumberOfSecretRooms = 1 }, rules));
        Assert.Throws<ArgumentException>(
            () => PlanRooms(1, new() { NumberOfRooms = 2, NumberOfSecretPaddings = 1 }, rules));
    }

    /// <summary>A type with the floors -2 to 1.</summary>
    private static TypeRules MadeUpRules(params RoomRules[] rooms) => new()
    {
        BottomFloor = new IntRange { Min = -2, Max = 0 },
        TopFloor = new IntRange { Min = 0, Max = 1 },
        Rooms = [.. rooms]
    };

    private static void AssertRate<T>(double percent, List<T> items, Func<T, bool> matches) =>
        Assert.InRange(100.0 * items.Count(matches) / items.Count, percent - 2.5, percent + 2.5);

    private static List<PlannedRoom> PlanRooms(long seed, GenerationSettings settings, TypeRules rules) =>
        RoomListPlanner.Plan(seed, settings, rules, FloorWorkflows.Choose(seed, settings, rules));
}
