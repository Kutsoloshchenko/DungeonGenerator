using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonGenerator.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly RulesFolder _folder = new();

    public SettingsServiceTests() => _folder.Add("Burrow", RulesFolder.SmallType());

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(GenerationScope.None, null, GenerationScope.Map)]
    [InlineData(GenerationScope.None, "", GenerationScope.Map)]
    [InlineData(GenerationScope.None, "None", GenerationScope.Map)]
    [InlineData(GenerationScope.None, "Kitchen", GenerationScope.Room)]
    [InlineData(GenerationScope.Map, "Kitchen", GenerationScope.Map)]
    [InlineData(GenerationScope.Room, null, GenerationScope.Room)]
    public void The_scope_is_decided_first(GenerationScope scope, string? purpose, GenerationScope expected)
    {
        GenerationSettings settings = new() { Type = "Village", Scope = scope, RoomPurpose = purpose };

        SettingsService.Resolve(1, settings, RulesFolder.Shipped);

        Assert.Equal(expected, settings.Scope);
    }

    [Fact]
    public void Values_that_are_not_set_become_null_or_their_fixed_default()
    {
        GenerationSettings settings = new()
        {
            RoomPurpose = "None",
            HorizontalSize = -1,
            VerticalSize = -1,
            NumberOfRooms = -1,
            NumberOfSecretRooms = -1,
            NumberOfSecretPaddings = -1,
            NumberOfFloorSecrets = -1,
            NumberOfWallSecrets = -1,
            MapHorizontalSize = -1,
            MapVerticalSize = -1,
            MaxCorridorWidth = -1,
            PixelSize = -1
        };

        GenerationSettings expected = new() { Scope = GenerationScope.Map, Type = "Burrow" };

        Resolve(settings);

        Assert.Equal(ToJson(expected), ToJson(settings));
        Assert.Null(settings.MaxCorridorWidth);
        Assert.Equal(70, settings.PixelSize);
    }

    [Fact]
    public void Values_that_are_set_are_kept()
    {
        GenerationSettings settings = new()
        {
            Scope = GenerationScope.Map,
            Type = "Burrow",
            RoomPurpose = "Den",
            Shape = RoomShape.Round,
            HorizontalSize = 7,
            VerticalSize = 9,
            NumberOfRooms = 5,
            NumberOfSecretRooms = 0,
            NumberOfSecretPaddings = 0,
            MapHorizontalSize = 30,
            MapVerticalSize = 40,
            ConnectionType = ConnectionType.Corridor,
            MaxCorridorWidth = 2,
            FloorShape = FloorShape.UShape,
            BottomFloor = -3,
            TopFloor = 4,
            LargestFloorLevel = -2,
            PixelSize = 32
        };
        string before = ToJson(settings);

        Resolve(settings);

        Assert.Equal(before, ToJson(settings));
    }

    [Fact]
    public void Resolved_settings_keep_the_rolled_type()
    {
        _folder.Add("Cave", RulesFolder.SmallType());
        _folder.Add("Mine", RulesFolder.SmallType());

        for (long seed = 0; seed < 50; seed++)
        {
            GenerationSettings settings = new();
            Resolve(settings, seed);
            string first = ToJson(settings);
            Resolve(settings, seed);

            Assert.NotNull(settings.Type);
            Assert.Equal(first, ToJson(settings));
        }
    }

    [Fact]
    public void A_type_that_does_not_support_the_scope_is_an_error()
    {
        AssertError(new() { Scope = GenerationScope.Room }, "Burrow", "Room");
    }

    [Theory]
    [InlineData("MapHorizontalSize", 0)]
    [InlineData("MapVerticalSize", 0)]
    [InlineData("MaxCorridorWidth", 0)]
    [InlineData("PixelSize", 0)]
    [InlineData("NumberOfRooms", 0)]
    [InlineData("NumberOfRooms", 1)]
    [InlineData("BottomFloor", 1)]
    [InlineData("TopFloor", -1)]
    public void Map_values_that_cannot_work_are_an_error(string field, int value)
    {
        AssertError(new JObject { [field] = value }.ToObject<GenerationSettings>()!, field, value.ToString());
    }

    [Theory]
    [InlineData(-2, -1, null)]
    [InlineData(3, null, 2)]
    [InlineData(3, 0, 0)]
    public void A_largest_floor_outside_the_floors_of_the_caller_is_an_error(int level, int? bottom, int? top)
    {
        AssertError(new() { LargestFloorLevel = level, BottomFloor = bottom, TopFloor = top }, "LargestFloorLevel");
    }

    [Fact]
    public void A_secret_exit_without_a_place_for_it_is_an_error()
    {
        AssertError(new() { SecretExit = true, NumberOfSecretRooms = 0 }, "NumberOfSecretRooms");
        AssertError(new() { SecretExit = true, HiddenFloors = [] }, "HiddenFloors");
    }

    [Fact]
    public void The_required_rooms_come_from_the_type_without_secret_rooms()
    {
        JObject json = RulesFolder.SmallType();
        JArray rooms = (JArray)json["Rooms"]!;
        JObject secret = (JObject)rooms[0].DeepClone();
        secret["Purpose"] = "Stash";
        secret["IsSecret"] = true;
        rooms.Add(secret);
        _folder.Add("Burrow", json);

        Resolve(new() { NumberOfRooms = 2 });
        SettingsService.Resolve(1, new() { Type = "Village", NumberOfRooms = 3 }, RulesFolder.Shipped);
        Assert.Throws<ArgumentException>(
            () => SettingsService.Resolve(1, new() { Type = "Village", NumberOfRooms = 2 }, RulesFolder.Shipped));
    }

    [Fact]
    public void Map_values_are_ignored_for_a_room()
    {
        GenerationSettings settings = new()
        {
            Type = "Village", Scope = GenerationScope.Room, NumberOfRooms = 0, BottomFloor = 1
        };

        SettingsService.Resolve(1, settings, RulesFolder.Shipped);

        Assert.Equal(GenerationScope.Room, settings.Scope);
    }

    private void Resolve(GenerationSettings settings, long seed = 1) =>
        SettingsService.Resolve(seed, settings, _folder.FullPath);

    private void AssertError(GenerationSettings settings, params string[] mentioned)
    {
        string message = Assert.Throws<ArgumentException>(() => Resolve(settings)).Message;
        Assert.All(mentioned, text => Assert.Contains(text, message));
    }

    private static string ToJson(GenerationSettings settings) => JsonConvert.SerializeObject(settings);
}
