using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonGenerator.TestApp;

/// <summary>Makes the saved houses of the tests again. Only needed when the plan classes or the generator change.</summary>
internal static class TestHouseMaker
{
    /// <summary>
    /// Plans every house in a folder again from the seed and settings in its file, and saves the plan there. A house
    /// without a seed is made by hand, and keeps its plan. It only gets names, floor and
    /// wall squares, and the default value of new properties.
    /// </summary>
    public static void MakeAll(string folder, string rulesPath)
    {
        JsonSerializer serializer = JsonSerializer.Create(RoomGenerator.SerializerSettings);

        foreach (string file in Directory.GetFiles(folder, "*.json"))
        {
            JObject house = JObject.Parse(File.ReadAllText(file));
            MapPlan plan = house["Seed"] is { } seed
                ? RoomGenerator.Generate((long)seed, house["Settings"]!.ToString(), rulesPath).Plan!
                : LoadHandMade(house["Plan"]!, serializer);

            plan.SetNames();
            house["Plan"] = JObject.FromObject(plan, serializer);
            File.WriteAllText(file, house.ToString());
            Console.WriteLine($"Saved {file}");
        }
    }

    private static MapPlan LoadHandMade(JToken saved, JsonSerializer serializer)
    {
        MapPlan plan = saved.ToObject<MapPlan>(serializer)!;

        foreach (PlannedRoom room in plan.Rooms)
        {
            room.WallSquares = SquareGeometry.GetWallSquares(room.Squares);
            room.FloorSquares = [.. room.Squares.Except(room.WallSquares)];
        }

        plan.Hallways.ForEach(hallway => hallway.WallSquares = SquareGeometry.GetWallSquares(hallway.Squares));
        return plan;
    }
}
