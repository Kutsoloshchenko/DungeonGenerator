using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonGenerator.Tests;

/// <summary>
/// A finished map from the TestHouses folder, for the steps that come after the map plan. Nothing is generated.
/// </summary>
/// <param name="Name">The file name, which says what the house shows.</param>
/// <param name="Rules">The shipped rules of its type.</param>
internal sealed record TestHouse(string Name, TypeRules Rules, MapPlan Plan)
{
    // To make the houses again after a change of the plan classes, run this in the folder of the solution:
    // dotnet run --project DungeonGenerator.TestApp -- houses DungeonGenerator.Tests/TestHouses

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "TestHouses");

    /// <summary>The map as the generator returns it, made from the saved plan.</summary>
    public GeneratedMap GetMap()
    {
        LayerFillingService layers = new(Plan, RuleLoader.LoadObjects(RulesFolder.Shipped));
        layers.AddPlan();
        layers.AddWindows();
        layers.AddLayer(ObjectLayer.Furniture);
        layers.AddLayer(ObjectLayer.WallItems);
        layers.AddLayer(ObjectLayer.Rugs);
        layers.AddLayer(ObjectLayer.Lighting);
        layers.AddLayer(ObjectLayer.Clutter);
        return layers.GetMap();
    }

    /// <summary>Loads every house. Each call gives new objects, so a test can change them.</summary>
    public static List<TestHouse> LoadAll() => Directory.GetFiles(Folder, "*.json").Order().Select(file =>
    {
        JObject house = JObject.Parse(File.ReadAllText(file));
        TypeRules rules = RuleLoader.Load(0, (string?)house["Settings"]!["Type"], RulesFolder.Shipped).Rules;
        MapPlan plan = house["Plan"]!.ToObject<MapPlan>(JsonSerializer.Create(RoomGenerator.SerializerSettings))!;
        return new TestHouse(Path.GetFileNameWithoutExtension(file), rules, plan);
    }).ToList();
}
