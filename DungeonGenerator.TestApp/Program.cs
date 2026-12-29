using System.Security.Cryptography;

namespace DungeonGenerator.TestApp;

internal static class Program
{
    /// <summary>The rules that come with the library. They are copied next to the app.</summary>
    private static readonly string RulesPath = Path.Combine(AppContext.BaseDirectory, "Rules");

    /// <param name="args">
    /// The settings file next to the app, MapSettings.json if left out. Then the seed, random if left out.
    /// Or "houses" and a folder, to make the saved houses of the tests again.
    /// </param>
    private static void Main(string[] args)
    {
        if (args is ["houses", string folder])
        {
            TestHouseMaker.MakeAll(folder, RulesPath);
            return;
        }

        long seed = args.Length > 1 ? long.Parse(args[1]) : CreateSeed();
        string settingsPath = Path.Combine(AppContext.BaseDirectory, args.Length > 0 ? args[0] : "MapSettings.json");
        string settingsJson = File.ReadAllText(settingsPath);

        Console.WriteLine($"Seed: {seed}");
        Console.WriteLine($"Settings: {settingsPath}");
        Console.WriteLine(settingsJson);

        GenerationResult result = RoomGenerator.Generate(seed, settingsJson, RulesPath);
        string outputFolder = Path.Combine(AppContext.BaseDirectory, "Output", seed.ToString());
        Dictionary<string, byte[]> images = new MapExporter(RuleLoader.LoadObjects(RulesPath)).Export(result.Plan!);
        SaveFiles([.. result.Files, .. images], outputFolder);

        ShowFloors(result.Plan!);
        result.Warnings.ToList().ForEach(warning => Console.WriteLine($"Warning: {warning}"));
    }

    /// <summary>Shows the floors as text, to check them without opening the images.</summary>
    private static void ShowFloors(MapPlan plan)
    {
        for (int floor = plan.BottomFloor; floor <= plan.TopFloor; floor++)
        {
            Console.WriteLine(TextView.Draw(plan, floor));
        }
    }

    /// <summary>Creates a random seed covering the full 64-bit range.</summary>
    private static long CreateSeed() =>
        BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long)));

    /// <summary>Empties a folder, and writes the generated files (name and contents) to it.</summary>
    private static void SaveFiles(List<KeyValuePair<string, byte[]>> files, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);

        foreach (string oldFile in Directory.GetFiles(outputFolder))
        {
            File.Delete(oldFile);
        }

        foreach ((string name, byte[] contents) in files)
        {
            File.WriteAllBytes(Path.Combine(outputFolder, name), contents);
        }

        Console.WriteLine($"Saved {files.Count} files to {outputFolder}");
    }
}
