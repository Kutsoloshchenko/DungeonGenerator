using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace DungeonGenerator;

/// <summary>Public entry points of the library.</summary>
public static class RoomGenerator
{
    // A null in the JSON means "not set", so it must keep the property's default value.
    internal static readonly JsonSerializerSettings SerializerSettings = new()
    {
        NullValueHandling = NullValueHandling.Ignore,
        Converters = { new StringEnumConverter() }
    };

    /// <summary>Reads the settings from JSON and generates from them.</summary>
    /// <param name="seed">Drives all randomness. The library never creates its own seed.</param>
    /// <param name="settingsJson">A <see cref="GenerationSettings"/> object as JSON.</param>
    /// <param name="rulesPath">The rules folder. If it does not exist, nothing is generated.</param>
    public static GenerationResult Generate(long seed, string settingsJson, string rulesPath)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);

        GenerationSettings settings =
            JsonConvert.DeserializeObject<GenerationSettings>(settingsJson, SerializerSettings)
            ?? throw new ArgumentException("The settings JSON is empty.", nameof(settingsJson));

        return Generate(seed, settings, settingsJson, rulesPath);
    }

    /// <summary>Generates from a settings object.</summary>
    /// <param name="seed">Drives all randomness. The library never creates its own seed.</param>
    /// <param name="settings">What to generate. It is not changed.</param>
    /// <param name="rulesPath">The rules folder. If it does not exist, nothing is generated.</param>
    public static GenerationResult Generate(long seed, GenerationSettings settings, string rulesPath)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return Generate(seed, settings, ToJson(settings), rulesPath);
    }

    /// <param name="input">The settings as the caller passed them in, which is returned as a file.</param>
    private static GenerationResult Generate(long seed, GenerationSettings settings, string input, string rulesPath)
    {
        GenerationSettings resolved = settings.Copy();
        TypeRules rules = SettingsService.Resolve(seed, resolved, rulesPath);
        Dictionary<string, ObjectRules> objects = RuleLoader.LoadObjects(rulesPath);

        if (resolved.Scope != GenerationScope.Map)
        {
            throw new NotSupportedException($"The scope {resolved.Scope} is not built yet. Only {GenerationScope.Map} works.");
        }

        MapPlannerService planner = new(seed, resolved, rules);
        MapPlan plan = planner.Plan();
        LayerFillingService layers = new(plan, objects);
        layers.AddPlan();

        new WindowPlacingService(seed, rules, plan).PlaceWindows();
        layers.AddWindows();

        FurniturePlacingService furniture = new(seed, rules, objects, plan);
        furniture.PlaceFurniture();
        layers.AddLayer(ObjectLayer.Furniture);
        layers.AddLayer(ObjectLayer.WallItems);

        new RugPlacingService(seed, rules, objects, furniture.Rooms).PlaceRugs();
        layers.AddLayer(ObjectLayer.Rugs);

        LightPlacingService lights = new(seed, rules, furniture.Rooms);
        lights.PlaceLights();
        layers.AddLayer(ObjectLayer.Lighting);

        new ClutterPlacingService(seed, rules, objects, furniture.Rooms).PlaceClutter();
        layers.AddLayer(ObjectLayer.Clutter);

        SecretPlacingService secrets = new(seed, resolved, rules, furniture.Rooms);
        secrets.PlaceSecrets();
        layers.AddLayer(ObjectLayer.Secrets);

        return new GenerationResult(
            layers.GetMap(),
            new Dictionary<string, byte[]>
            {
                ["GenerationSettings.input.json"] = Encoding.UTF8.GetBytes(input),
                ["GenerationSettings.resolved.json"] = Encoding.UTF8.GetBytes(ToJson(resolved))
            },
            [.. planner.Warnings, .. furniture.Warnings, .. lights.Warnings, .. secrets.Warnings])
        {
            Plan = plan
        };
    }

    private static string ToJson(GenerationSettings settings) =>
        JsonConvert.SerializeObject(settings, Formatting.Indented, SerializerSettings);
}
