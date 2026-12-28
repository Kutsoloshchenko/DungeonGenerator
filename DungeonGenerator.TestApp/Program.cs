using System.Security.Cryptography;
using Newtonsoft.Json;

namespace DungeonGenerator.TestApp;

internal static class Program
{
    /// <summary>The rules that come with the library. They are copied next to the app.</summary>
    private static readonly string RulesPath = Path.Combine(AppContext.BaseDirectory, "Rules");

    /// <param name="args">
    /// The settings file next to the app, MapSettings.json if left out. Then the seed, random if left out.
    /// Then "old" to plan the map with the old workflow, which is obsolete.
    /// </param>
    private static void Main(string[] args)
    {
        long seed = args.Length > 1 ? long.Parse(args[1]) : CreateSeed();
        string settingsPath = Path.Combine(AppContext.BaseDirectory, args.Length > 0 ? args[0] : "MapSettings.json");
        string settingsJson = File.ReadAllText(settingsPath);

        Console.WriteLine($"Seed: {seed}");
        Console.WriteLine($"Settings: {settingsPath}");
        Console.WriteLine(settingsJson);

        GenerationResult result = RoomGenerator.Generate(seed, settingsJson, RulesPath);
        string outputFolder = Path.Combine(AppContext.BaseDirectory, "Output", seed.ToString());
        SaveFiles(result.Files, outputFolder);

        Console.WriteLine($"Saved {result.Files.Count} files to {outputFolder}");

        GenerationSettings settings =
            JsonConvert.DeserializeObject<GenerationSettings>(settingsJson, RoomGenerator.SerializerSettings)!;
        ShowFloors(seed, settings, args.Length > 2 && args[2] == "old");
    }

    /// <summary>Plans the floors and shows them as text.</summary>
    // This calls the planning stages directly, because the result has no images yet.
    private static void ShowFloors(long seed, GenerationSettings settings, bool isOld)
    {
        TypeRules rules = SettingsResolver.Resolve(seed, settings, RulesPath);
        SmallestFirstPlanner planner = new(seed, settings, rules);
#pragma warning disable CS0618 // The old workflow can still be compared with the new one.
        MapPlanner oldPlanner = new(seed, settings, rules);
        MapPlan plan = isOld ? oldPlanner.Plan() : planner.Plan();
#pragma warning restore CS0618

        for (int floor = plan.BottomFloor; floor <= plan.TopFloor; floor++)
        {
            Console.WriteLine(TextView.Draw(plan, floor));
        }

        planner.Warnings.Concat(oldPlanner.Warnings).ToList().ForEach(warning => Console.WriteLine($"Warning: {warning}"));
    }

    /// <summary>Creates a random seed covering the full 64-bit range.</summary>
    private static long CreateSeed() =>
        BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long)));

    /// <summary>Writes the generated files (name and contents) to a folder.</summary>
    private static void SaveFiles(IReadOnlyDictionary<string, byte[]> files, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);

        foreach ((string name, byte[] contents) in files)
        {
            File.WriteAllBytes(Path.Combine(outputFolder, name), contents);
        }
    }
}
