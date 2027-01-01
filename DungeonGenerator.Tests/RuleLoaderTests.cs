using System.Drawing;

namespace DungeonGenerator.Tests;

public sealed class RuleLoaderTests : IDisposable
{
    private readonly RulesFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Village_is_read_from_the_folder_next_to_the_DLL()
    {
        (string name, TypeRules rules) = RuleLoader.Load(1, "Village", RulesFolder.Shipped);

        Assert.Equal("Village", name);
        Assert.Equal([70, 25, 5], rules.NumberOfRooms.Select(group => group.Weight));
        Assert.Equal([(FloorLink.Stairs, ".UE.", 25), (FloorLink.Stairs, ".UmE.", 5), (FloorLink.Stairs, "mE./U/.", 15), (FloorLink.Ladder, "", 55)],
            rules.FloorLinks.Select(kind => (kind.Item, string.Join('/', kind.Drawing), kind.Weight)));
        Assert.Equal([(1, 30), (1, 15), (2, 20), (1, 30), (1, 5)], rules.LargestFloorLinks.Select(kind => (kind.Width, kind.Weight)));
        Assert.Equal(9, rules.Rooms.Count);

        Assert.True(rules.PreferHallways);
        Assert.Equal(["door"], rules.Doors);
        Assert.Equal(["open_doorway"], rules.Hallway.Doors);
        Assert.Equal(["door"], rules.GetRoom("Bedroom").Doors);
        Assert.Equal(["door", "open_doorway"], rules.GetRoom("Kitchen").Doors);
        Assert.Equal((1, 3), (rules.CorridorWidth.Min, rules.CorridorWidth.Max));
        Assert.Equal((3, 2), (rules.GetRoom("LivingRoom").MinArmWidth, rules.GetRoom("Kitchen").MinArmWidth));
        Assert.Equal((3, 3), (rules.HallwayWidth.Min, rules.HallwayWidth.Max));
        Assert.Equal("Hall", Assert.Single(rules.Rooms, room => room.IsHall).Purpose);

        RoomRules bedroom = rules.Rooms.Single(room => room.Purpose == "Bedroom");
        Assert.Equal(4, bedroom.ScalesEvery);
        Assert.Equal((6, 12), (bedroom.MaxWindows, rules.Hallway.MaxWindows));
        Assert.Equal([(1, 25), (2, 60), (3, 15)], bedroom.WindowSizes.Select(size => (size.Size, size.Weight)));
        Assert.Equal((0, null), (bedroom.OnFloors.Min, bedroom.OnFloors.Max));
        Assert.Equal((25, 45), (bedroom.Fullness.Min, bedroom.Fullness.Max));
        Assert.Equal([("single_sleeping_spot", 1), ("double_sleeping_spot", 1)],
            bedroom.Objects[0].AnyOf.Select(choice => (choice.Item, choice.Weight)));
        Assert.Equal((1, 2), (bedroom.Objects[0].Count.Min, bedroom.Objects[0].Count.Max));
        Assert.All(bedroom.Objects[0].AnyOf, choice => Assert.Equal("bedside_surface", Assert.Single(choice.Children).Item));
        Assert.Equal("storage", bedroom.Objects[1].Item);
        Assert.Equal("single_sitting_spot", Assert.Single(rules.GetRoom("DiningRoom").Objects[0].Children).Item);
        Assert.Equal((0, 30), (rules.Hallway.Fullness.Min, rules.Hallway.Fullness.Max));
        Assert.Equal(6, rules.Hallway.Objects.Count);
        Assert.Equal([("surface_light", 5), ("standing_light", 4), ("wall_light", 1)],
            bedroom.Lights.Select(entry => (entry.Item, entry.Weight)));
        Assert.Equal((3, 6), (bedroom.LightCoverage.Min, bedroom.LightCoverage.Max));
        Assert.Equal((4, 10), (rules.Hallway.LightCoverage.Min, rules.Hallway.LightCoverage.Max));
    }

    [Fact]
    public void Default_is_read_from_the_folder_next_to_the_DLL()
    {
        (string name, TypeRules rules) = RuleLoader.Load(1, "Default", RulesFolder.Shipped);

        Assert.Equal("Default", name);
        Assert.Equal("Room", Assert.Single(rules.Rooms).Purpose);
    }

    [Fact]
    public void The_objects_are_read_from_the_folder_next_to_the_DLL()
    {
        Dictionary<string, ObjectRules> objects = RuleLoader.LoadObjects(RulesFolder.Shipped);

        Assert.Equal(56, objects.Count);
        Assert.Equal(objects.Count, objects.Values.Select(rule => rule.Color).Distinct().Count());
        Assert.DoesNotContain(objects.Values, rule => rule.Layer == ObjectLayer.None);
        Assert.Equal(new Size(2, 2), objects["double_sleeping_spot"].FixedSize);
        Assert.Null(objects["storage"].FixedSize);
        Assert.True(objects["storage"] is { BlocksMovement: true, HasOpenFront: true, HangsOnWall: false });
        Assert.Equal("hearth", Assert.Single(objects, item => item.Value.GivesLight).Key);
        Assert.Equal(["standing_surface", "dining_surface", "bedside_surface"], objects["surface_light"].StandsOn);
        Assert.True(objects["ceiling_light"].HangsFromCeiling);
        Assert.Equal(["secret_door", "secret_exit"], objects.Where(item => item.Value.LooksLikeWall).Select(item => item.Key));
        Assert.Equal((100, -1), (objects["storage"].Likes["wall"], objects["storage"].Likes["window"]));

        // Every item of the shipped types is one of them.
        IEnumerable<string> used = new[] { "Village", "NobleHouse", "Default" }
            .Select(type => RuleLoader.Load(1, type, RulesFolder.Shipped).Rules)
            .SelectMany(rules => rules.Rooms.SelectMany(room => room.Objects.Concat(room.Lights).Concat(room.Clutter))
                .Concat(rules.Hallway.Objects).Concat(rules.Hallway.Lights).Concat(rules.Hallway.Clutter))
            .SelectMany(entry => entry.Choices)
            .SelectMany(choice => choice.Children.SelectMany(child => child.Choices).Prepend(choice))
            .Select(choice => choice.Item);
        Assert.Empty(used.Except(objects.Keys));
    }

    [Fact]
    public void Missing_objects_are_an_error()
    {
        AddTypes("Burrow");

        Assert.Throws<FileNotFoundException>(() => RuleLoader.LoadObjects(_folder.FullPath));
    }

    [Fact]
    public void A_name_finds_its_file_for_every_seed_and_ignores_case()
    {
        AddTypes("Burrow", "Cave", "Mine");

        for (long seed = 0; seed < 50; seed++)
        {
            Assert.Equal("Cave", RuleLoader.Load(seed, "cAVE", _folder.FullPath).Name);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("None")]
    [InlineData("Forest")]
    public void Without_a_matching_file_one_is_rolled(string? type)
    {
        AddTypes("Burrow", "Cave", "Mine");

        Dictionary<string, int> rolls = Enumerable.Range(0, 3000)
            .Select(seed => RuleLoader.Load(seed, type, _folder.FullPath).Name)
            .CountBy(name => name)
            .ToDictionary();

        Assert.Equal(["Burrow", "Cave", "Mine"], rolls.Keys.Order());
        Assert.All(rolls.Values, count => Assert.InRange(count, 850, 1150));
    }

    [Fact]
    public void The_same_seed_rolls_the_same_file()
    {
        AddTypes("Burrow", "Cave", "Mine");

        for (long seed = 0; seed < 50; seed++)
        {
            Assert.Equal(
                RuleLoader.Load(seed, null, _folder.FullPath).Name,
                RuleLoader.Load(seed, null, _folder.FullPath).Name);
        }
    }

    [Fact]
    public void A_null_in_the_file_keeps_the_default()
    {
        _folder.Add("Burrow", """{ "Rooms": null, "Windows": null }""");

        TypeRules rules = RuleLoader.Load(1, "Burrow", _folder.FullPath).Rules;

        Assert.Empty(rules.Rooms);
        Assert.Empty(rules.Windows);
    }

    [Fact]
    public void A_folder_without_type_files_is_an_error()
    {
        Directory.CreateDirectory(Path.Combine(_folder.FullPath, "Types"));

        Assert.Throws<FileNotFoundException>(() => RuleLoader.Load(1, "Village", _folder.FullPath));
    }

    [Fact]
    public void A_missing_folder_is_an_error()
    {
        Assert.Throws<DirectoryNotFoundException>(() => RuleLoader.Load(1, "Village", _folder.FullPath));
    }

    private void AddTypes(params string[] types)
    {
        foreach (string type in types)
        {
            _folder.Add(type, RulesFolder.SmallType());
        }
    }
}
