using Newtonsoft.Json.Linq;

namespace DungeonGenerator.Tests;

/// <summary>A temporary rules folder that is deleted after the test.</summary>
internal sealed class RulesFolder : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("DungeonGenerator");

    /// <summary>The rules that come with the library. They are copied next to the tests.</summary>
    public static string Shipped => Path.Combine(AppContext.BaseDirectory, "Rules");

    public string FullPath => _folder.FullName;

    public string Add(string type, string json)
    {
        string folder = Path.Combine(FullPath, "Types");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, $"{type}.json");
        File.WriteAllText(file, json);
        return file;
    }

    public string Add(string type, JObject json) => Add(type, json.ToString());

    public void Dispose() => _folder.Delete(recursive: true);

    /// <summary>A small made-up type that differs from Village.</summary>
    public static JObject SmallType() => JObject.Parse(
        """
        {
          "Generator": "Rooms",
          "Scopes": ["Map"],
          "NumberOfRooms": [{ "Min": 2, "Max": 4 }],
          "BottomFloor": { "Min": -2, "Max": -1 },
          "TopFloor": { "Min": 0, "Max": 0 },
          "FloorLinks": [{ "Item": "ladder" }],
          "Doors": ["gate", "open_doorway"],
          "Rooms": [
            {
              "Purpose": "Den",
              "Count": { "Min": 2 },
              "HasEntrance": true,
              "PassThrough": true,
              "ShortSide": { "Min": 3, "Max": 6 },
              "LongSide": { "Min": 6, "Max": 12 },
              "Shapes": ["Rectangle", "Round"],
              "Objects": [{ "Item": "storage", "Count": { "Min": 2 } }]
            }
          ]
        }
        """);
}
