using Newtonsoft.Json;

namespace DungeonGenerator;

/// <summary>Finds and reads the rule files.</summary>
internal static class RuleLoader
{
    /// <summary>
    /// Loads the type with the given name. If there is no such file, or no name, one of the files is rolled.
    /// </summary>
    /// <param name="rulesPath">The rules folder.</param>
    /// <returns>The rules, and the name of the type that was used.</returns>
    public static (string Name, TypeRules Rules) Load(long seed, string? type, string rulesPath)
    {
        ArgumentNullException.ThrowIfNull(rulesPath);

        if (!Directory.Exists(rulesPath))
        {
            throw new ArgumentException($"The rules folder '{rulesPath}' does not exist.", nameof(rulesPath));
        }

        string folder = Path.Combine(rulesPath, "Types");

        // Sorted, because the order of files on disk depends on the operating system.
        string[] files = Directory.GetFiles(folder, "*.json")
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length == 0)
        {
            throw new FileNotFoundException($"There are no type files in '{folder}'.");
        }

        string? file = Array.Find(files, path =>
            Path.GetFileNameWithoutExtension(path).Equals(type, StringComparison.OrdinalIgnoreCase));

        file ??= files[SeededRandom.ForStage(seed, GenerationStage.TypePick).NextInt(0, files.Length - 1)];

        return (Path.GetFileNameWithoutExtension(file), Read<TypeRules>(file));
    }

    /// <summary>Loads Objects.json, which all types share. The key of each item is its ID.</summary>
    /// <param name="rulesPath">The rules folder.</param>
    public static Dictionary<string, ObjectRules> LoadObjects(string rulesPath) =>
        Read<Dictionary<string, ObjectRules>>(Path.Combine(rulesPath, "Objects.json"));

    private static T Read<T>(string file) =>
        JsonConvert.DeserializeObject<T>(File.ReadAllText(file), RoomGenerator.SerializerSettings)
        ?? throw new InvalidDataException($"The rule file '{file}' is empty.");
}
