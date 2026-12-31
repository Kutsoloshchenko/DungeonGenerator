using System.Text;
using Newtonsoft.Json;

namespace DungeonGenerator.Tests;

/// <summary>The public entry points of the library.</summary>
public class RoomGeneratorTests
{
    [Fact]
    public void Both_settings_files_are_returned()
    {
        const string json = """{ "Type": "Village",   "NumberOfRooms": 5 }""";

        GenerationResult result = RoomGenerator.Generate(21, json, RulesFolder.Shipped);

        Assert.Equal(["GenerationSettings.input.json", "GenerationSettings.resolved.json"], result.Files.Keys.Order());
        Assert.Equal(json, Read("GenerationSettings.input.json"));

        // Everything that was rolled is filled in, so the same files come out of a rerun.
        string resolved = Read("GenerationSettings.resolved.json");
        GenerationSettings settings = JsonConvert.DeserializeObject<GenerationSettings>(resolved)!;
        Assert.Equal((GenerationScope.Map, 5), (settings.Scope, settings.NumberOfRooms));
        Assert.NotNull(settings.TopFloor);
        Assert.Equal(resolved, Encoding.UTF8.GetString(
            RoomGenerator.Generate(21, resolved, RulesFolder.Shipped).Files["GenerationSettings.resolved.json"]));

        string Read(string file) => Encoding.UTF8.GetString(result.Files[file]);
    }

    [Fact]
    public void The_plan_has_windows_furniture_lights_and_clutter()
    {
        MapPlan plan = RoomGenerator.Generate(21, new GenerationSettings { Type = "Village" }, RulesFolder.Shipped).Plan!;

        Assert.Contains(plan.Rooms, room => room.Windows.Count > 0);
        Assert.Contains(plan.Rooms, room => room.Objects[ObjectLayer.Furniture].Count > 0);
        Assert.Contains(plan.Rooms, room => room.Objects[ObjectLayer.Lighting].Count > 0);
        Assert.Contains(plan.Rooms, room => room.Objects[ObjectLayer.Clutter].Count > 0);
    }

    [Fact]
    public void Every_room_and_hallway_has_its_own_name()
    {
        MapPlan plan = RoomGenerator.Generate(21, new GenerationSettings { Type = "Village" }, RulesFolder.Shipped).Plan!;
        List<string> names = [.. plan.Rooms.Select(room => room.Name), .. plan.Hallways.Select(hallway => hallway.Name)];

        Assert.DoesNotContain("", names);
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void The_settings_of_the_caller_are_not_changed()
    {
        GenerationSettings settings = new() { Type = "Village", NumberOfRooms = 5 };
        string before = JsonConvert.SerializeObject(settings);

        RoomGenerator.Generate(21, settings, RulesFolder.Shipped);

        Assert.Equal(before, JsonConvert.SerializeObject(settings));
    }

    [Fact]
    public void A_missing_rules_folder_is_an_error()
    {
        string missing = Path.Combine(RulesFolder.Shipped, "Missing");

        ArgumentException error = Assert.Throws<ArgumentException>(
            () => RoomGenerator.Generate(21, new GenerationSettings { Type = "Village" }, missing));

        Assert.Contains(missing, error.Message);
    }
}
